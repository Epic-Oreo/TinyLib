using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace TinyLib.Internal
{
  /// <summary>
  /// Recipes that make more than one item (CustomRecipeDefinition.OutputCount / ExtraOutputs), and
  /// prices of items with more than one recipe.
  ///
  /// A crafting building's Harvest drops exactly one item (manager.SpawnItemWithBounce). A prefix
  /// notes the recipe that finished (lockedRecipe, before Harvest starts the next craft), and a
  /// postfix drops the extras the same way. Nothing is saved: extras only exist at harvest time.
  /// </summary>
  internal static partial class ContentRegistry
  {
    private sealed class Extra
    {
      public Item Item;
      public int Count;
      public float Chance;
    }

    private sealed class Harvested
    {
      public List<Extra> Extras;
    }

    private static readonly Dictionary<Item.CraftingRecipe, List<Extra>> RecipeExtras = new Dictionary<Item.CraftingRecipe, List<Extra>>();
    // OutputCount and ExtraOutputs as defined, for MachineRecipe (RecipeExtras mixes them for dropping).
    private static readonly Dictionary<Item.CraftingRecipe, (int Count, List<Extra> Extras)> RecipeYields = new Dictionary<Item.CraftingRecipe, (int, List<Extra>)>();
    private static readonly Dictionary<Item, float> _baseMultipliers = new Dictionary<Item, float>();
    private static bool _harvestPatched;

    private static void AddRecipeExtras(ContentPack pack, CustomRecipeDefinition def, Item.CraftingRecipe recipe, Item output)
    {
      var listed = new List<Extra>();
      foreach (RecipeOutput o in def.ExtraOutputs ?? new List<RecipeOutput>())
      {
        Item item = ResolveItem(pack, o.ItemId, $"extra output of {def}");
        if (item != null) listed.Add(new Extra { Item = item, Count = o.Count, Chance = o.Chance });
      }
      var extras = new List<Extra>(listed);
      if (def.OutputCount > 1) extras.Insert(0, new Extra { Item = output, Count = def.OutputCount - 1, Chance = 1f });
      if (extras.Count == 0) return;
      RecipeYields[recipe] = (def.OutputCount, listed);
      RecipeExtras[recipe] = extras;
      Diag.Msg($"Recipe {def} also drops: " + string.Join(", ", extras.Select(e => $"{e.Count} {e.Item.itemName}" + (e.Chance < 1f ? $" ({e.Chance:P0})" : ""))));
    }

    /// <summary>What a recipe takes and makes, TinyLib's extra outputs included.</summary>
    internal static MachineRecipe Describe(StoredRecipe stored)
    {
      if (stored?.recipeRef == null) return null;
      var view = new MachineRecipe { Recipe = stored.recipeRef, Output = stored.itemHoldingRecipe };
      if (RecipeYields.TryGetValue(stored.recipeRef, out var yield))
      {
        view.OutputCount = yield.Count;
        view.Extras = yield.Extras.Select(e => new MachineRecipe.Drop { Item = e.Item, Count = e.Count, Chance = e.Chance }).ToList();
      }
      return view;
    }

    private static void PatchHarvest()
    {
      if (_harvestPatched) return;
      _harvestPatched = true;
      foreach (Type t in new[] { typeof(CookingPot), typeof(Oven), typeof(JuiceBarrel), typeof(Windmill), typeof(FermentationRock) })
      {
        try
        {
          _harmony.Patch(AccessTools.Method(t, "Harvest"),
                         prefix: new HarmonyMethod(typeof(ContentRegistry), nameof(HarvestPrefix)),
                         postfix: new HarmonyMethod(typeof(ContentRegistry), nameof(HarvestPostfix)));
        }
        catch (Exception ex)
        {
          Diag.Error($"Couldn't patch {t.Name}.Harvest, so its recipes drop only one item: {ex.GetType().Name}: {ex.Message}");
        }
      }
    }

    private static void HarvestPrefix(Component __instance, out Harvested __state)
    {
      __state = null;
      try
      {
        var t = Traverse.Create(__instance);
        // The item the game is about to drop (same rule as Harvest).
        Item internalProduce = t.Field("internalProduce").GetValue<Item>();
        Item item = internalProduce ?? t.Field("producedItemRef").GetValue<Item>();
        StoredRecipe locked = t.Field("lockedRecipe").GetValue<StoredRecipe>();
        if (item == null || locked?.recipeRef == null || locked.itemHoldingRecipe != item) return;
        if (RecipeExtras.TryGetValue(locked.recipeRef, out List<Extra> extras))
          __state = new Harvested { Extras = extras };
      }
      catch (Exception ex)
      {
        Diag.Error($"Extra outputs: reading the finished recipe failed: {ex.GetType().Name}: {ex.Message}");
      }
    }

    private static void HarvestPostfix(Component __instance, Harvested __state)
    {
      if (__state == null) return;
      try
      {
        Manager manager = Manager.instance;
        if (manager == null) return;
        // Where the game drops the main item: the windmill drops it beside its sails.
        bool windmill = __instance is Windmill;
        Vector3 pos = __instance.transform.position + (windmill ? new Vector3(-1.4f, 0.24f, 0f) : new Vector3(0f, -0.35f, 0f));
        foreach (Extra extra in __state.Extras)
        {
          if (extra.Chance < 1f && UnityEngine.Random.value >= extra.Chance) continue;
          for (int i = 0; i < extra.Count; i++)
            manager.SpawnItemWithBounce(0f, pos, windmill ? UnityEngine.Random.Range(0.24f, 0.3f) : UnityEngine.Random.Range(0.15f, 0.25f), null, extra.Item);
        }
      }
      catch (Exception ex)
      {
        Diag.Error($"Extra outputs: dropping them failed: {ex.GetType().Name}: {ex.Message}");
      }
    }

    /// <summary>
    /// The game prices a crafted item from the ingredients of all its recipes added together
    /// (Item.ResolveItemValue), so a second recipe (e.g. a machine's cheaper one) would raise its
    /// price. Scale itemValueMultiplier so the price stays what its first recipe alone gives,
    /// computed with the game's own formula.
    /// </summary>
    private static void PriceFromFirstRecipe()
    {
      foreach (var pair in _baseMultipliers)
        if (pair.Key != null) pair.Key.itemValueMultiplier = pair.Value; // a rebuild starts from the original
      _baseMultipliers.Clear();

      foreach (Item item in _addedRecipes.Select(p => p.Key).Distinct())
      {
        if (item == null || !item.setValueViaItem || item.recipes == null || item.recipes.Count < 2) continue;
        List<Item.CraftingRecipe> all = item.recipes;
        float multiplier = item.itemValueMultiplier;
        try
        {
          item.recipes = new List<Item.CraftingRecipe> { all[0] };
          item.UpdateSetValue();
          int fromFirst = item.itemSetValue;
          item.recipes = all;
          item.UpdateSetValue();
          int fromAll = item.itemSetValue;
          if (fromAll <= 0 || fromFirst == fromAll) continue;
          _baseMultipliers[item] = multiplier;
          item.itemValueMultiplier = multiplier * fromFirst / fromAll;
          item.UpdateSetValue();
          Diag.Msg($"'{item.itemName}' has {all.Count} recipes; priced from its first: {item.itemSetValue} (all of them would give {fromAll}).");
        }
        finally
        {
          item.recipes = all;
        }
      }
    }
  }
}
