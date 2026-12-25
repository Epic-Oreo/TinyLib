using System;
using System.Collections.Generic;
using System.Linq;

namespace TinyLib.Internal
{
  /// <summary>
  /// Changes to existing items and plants (the game's own, or another pack's), from
  /// ContentPack.ModifyItem / ModifyPlant and the "modifyItems"/"modifyPlants" lists of a pack.json.
  /// </summary>
  internal static partial class ContentRegistry
  {
    private sealed class ModEntry
    {
      public ContentPack Pack;
      public string Target;
      public bool IsPlant;
      public Action<Item> OnItem;
      public Action<PlantData> OnPlant;
      public string What;
      // Instance ids already changed, so a rebuild doesn't apply "value += 5" twice to a game item.
      // Rebuilt custom objects are new instances and get the change again, which is what we want.
      public readonly HashSet<int> AppliedTo = new HashSet<int>();
    }

    private static readonly List<ModEntry> ModEntries = new List<ModEntry>();
    private static readonly HashSet<Item> _modifiedItems = new HashSet<Item>();

    public static void AddItemModification(ContentPack pack, string target, Action<Item> change, string what)
    {
      if (string.IsNullOrEmpty(target)) throw new ArgumentException("ModifyItem needs an item id or name.");
      if (change == null) throw new ArgumentNullException(nameof(change));
      WarnIfLate("modification of " + target);
      ModEntries.Add(new ModEntry { Pack = pack, Target = target, OnItem = change, What = what ?? "code" });
    }

    public static void AddPlantModification(ContentPack pack, string target, Action<PlantData> change, string what)
    {
      if (string.IsNullOrEmpty(target)) throw new ArgumentException("ModifyPlant needs a plant name.");
      if (change == null) throw new ArgumentNullException(nameof(change));
      WarnIfLate("modification of " + target);
      ModEntries.Add(new ModEntry { Pack = pack, Target = target, IsPlant = true, OnPlant = change, What = what ?? "code" });
    }

    internal static int ModificationCount(ContentPack pack) => ModEntries.Count(m => m.Pack == pack);

    private static void ApplyModifications()
    {
      _modifiedItems.Clear();
      foreach (var mod in ModEntries)
      {
        try
        {
          if (mod.IsPlant)
          {
            List<PlantData> plants = ResolvePlants(mod.Pack, mod.Target);
            if (plants.Count == 0)
            {
              Diag.Error($"ModifyPlant: no plant '{mod.Target}' (pack {mod.Pack.Id}). Use a PlantData name like " +
                         "\"p_Carrot\" (see plants.csv from the menu's export), a custom plant id, or a seed item.");
              continue;
            }
            foreach (var plant in plants)
            {
              if (!mod.AppliedTo.Add(plant.GetInstanceID())) continue;
              mod.OnPlant(plant);
              Diag.Msg($"Modified plant '{plant.name}' ({mod.Pack.Id}: {mod.What})");
            }
          }
          else
          {
            Item item = ResolveItem(mod.Pack, mod.Target, "ModifyItem");
            if (item == null) continue;
            _modifiedItems.Add(item);
            if (!mod.AppliedTo.Add(item.GetInstanceID())) continue;
            mod.OnItem(item);
            Diag.Msg($"Modified item '{item.itemName}' [{item.Id}] ({mod.Pack.Id}: {mod.What})");
          }
        }
        catch (Exception ex)
        {
          Diag.Error($"Modification of '{mod.Target}' ({mod.Pack.Id}: {mod.What}) failed: {Commands.Describe(ex)}");
        }
      }
    }

    /// <summary>
    /// A PlantData name ("p_Carrot"), a custom plant's id ("Maple" or "TinyTExample_Maple"),
    /// "Carrot" (tried as "p_Carrot"), or any item that plants something (all of its plants).
    /// </summary>
    internal static List<PlantData> ResolvePlants(ContentPack pack, string key)
    {
      var all = _gamePlants.Concat(_builtPlants).Where(p => p != null).Distinct().ToList();
      string[] names =
      {
        key,
        pack != null ? pack.Id + "_" + key : null,
        "p_" + key.Replace(" ", ""),
      };
      foreach (string name in names.Where(n => n != null))
      {
        var exact = all.Where(p => p.name.Equals(name, StringComparison.OrdinalIgnoreCase)).ToList();
        if (exact.Count > 0) return exact;
      }

      Item seed = FindItem(key) ?? (pack != null ? FindItem(pack.ItemId(key) + ".seed") : null);
      if (seed == null)
      {
        var byName = ItemsById.Values.Where(i => i != null && i.linkedPlant != null && i.linkedPlant.Length > 0
                                                 && i.itemName.Equals(key, StringComparison.OrdinalIgnoreCase)).Distinct().ToList();
        if (byName.Count == 1) seed = byName[0];
      }
      return seed?.linkedPlant?.Where(p => p != null).Distinct().ToList() ?? new List<PlantData>();
    }

    /// <summary>
    /// The game only works out jam/juice prices (Item.itemSetValue) in the editor, so after a price
    /// change or a new recipe, recompute the crafted items that depend on what changed.
    /// </summary>
    private static void RefreshDependentValues()
    {
      var roots = new HashSet<Item>(_modifiedItems);
      foreach (var pair in _addedRecipes) roots.Add(pair.Key);
      if (roots.Count == 0) return;

      foreach (Item item in ItemsById.Values.Distinct())
      {
        if (item == null || !item.setValueViaItem) continue;
        if (!DependsOn(item, roots, new HashSet<Item>())) continue;
        int before = item.itemSetValue;
        item.UpdateSetValue();
        if (item.itemSetValue != before)
          Diag.Msg($"'{item.itemName}' value {before} -> {item.itemSetValue} (its ingredients changed)");
      }
    }

    /// <summary>CustomItemDefinition.ValueFromItem: another item's sell value x a multiplier, through the game's own itemToSetValueFrom.</summary>
    private static void PriceFromItems()
    {
      foreach (var entry in ItemEntries)
      {
        var def = entry.Def;
        if (string.IsNullOrEmpty(def.ValueFromItem)) continue;
        Item item = FindItem(entry.FullId);
        Item from = ResolveItem(entry.Pack, def.ValueFromItem, $"the price of '{entry.FullId}'");
        if (item == null || from == null) continue;
        int baseValue = from.setValueViaItem ? from.itemSetValue : from.value; // what Manager.SellItem pays
        item.setValueViaItem = true;
        item.itemToSetValueFrom = from;
        item.itemValueMultiplier = def.ValueMultiplier;
        item.itemSetValue = (int)Math.Round(baseValue * def.ValueMultiplier, MidpointRounding.AwayFromZero);
        Diag.Msg($"'{item.itemName}' value {item.itemSetValue} ({from.itemName} {baseValue} x {def.ValueMultiplier})");
      }
    }

    private static bool DependsOn(Item item, HashSet<Item> roots, HashSet<Item> visited)
    {
      if (item == null || !visited.Add(item)) return false;
      if (roots.Contains(item)) return true;
      if (item.setValueViaItem && item.itemToSetValueFrom != null && DependsOn(item.itemToSetValueFrom, roots, visited))
        return true;
      if (item.recipes == null) return false;
      foreach (var r in item.recipes)
      {
        if (r == null) continue;
        if (DependsOn(r.requiredItem, roots, visited)) return true;
        if (r.requiredItems_Additional != null && r.requiredItems_Additional.Any(a => DependsOn(a, roots, visited)))
          return true;
      }
      return false;
    }
  }
}
