using System;
using System.Collections.Generic;
using System.Linq;

namespace TinyLib.Internal
{
  /// <summary>
  /// Shop unlocks from ContentPack.AddToShop / UnlockAtGoal and a pack.json's "shop"/"goalUnlocks".
  ///
  /// Applied in a prefix on Manager.PostStartStuff, which runs for new and loaded farms after the
  /// save is read and before GenerateShopItemsAsync builds the shop. The game then does the rest:
  /// the shop lists availableItemsForShop plus the itemsToUnlock of every finished goal, and
  /// finishing a goal adds its itemsToUnlock on the spot. Nothing extra is written to the save.
  /// </summary>
  internal static partial class ContentRegistry
  {
    private sealed class ShopEntry
    {
      public ContentPack Pack;
      public string ItemId;
      public string Goal; // null = in the shop from the start
    }

    private static readonly List<ShopEntry> ShopEntries = new List<ShopEntry>();

    public static void AddShopUnlock(ContentPack pack, string goal, string[] itemIds)
    {
      if (goal != null && goal.Trim().Length == 0)
        throw new ArgumentException("UnlockAtGoal needs a goal: a progressId or a goal number (1 = the first goal).");
      if (itemIds == null || itemIds.Length == 0 || itemIds.Any(string.IsNullOrEmpty))
        throw new ArgumentException((goal == null ? "AddToShop" : "UnlockAtGoal") + " needs at least one item id, and no empty ids.");
      foreach (string id in itemIds)
        ShopEntries.Add(new ShopEntry { Pack = pack, ItemId = id, Goal = goal?.Trim() });
    }

    internal static int ShopUnlockCount(ContentPack pack) => ShopEntries.Count(e => e.Pack == pack);

    private static void PostStartStuffPrefix(Manager __instance)
    {
      try
      {
        ApplyShopUnlocks(__instance);
      }
      catch (Exception ex)
      {
        Diag.Error($"Error adding shop unlocks: {ex.GetType().Name}: {ex.Message}");
      }
      try
      {
        ApplyAnimals(__instance);
      }
      catch (Exception ex)
      {
        Diag.Error($"Error adding custom animals to the farm: {ex.GetType().Name}: {ex.Message}");
      }
    }

    private static void ApplyShopUnlocks(Manager manager)
    {
      if (ShopEntries.Count == 0 || manager == null) return;
      if (!_built)
      {
        Diag.Error("Shop unlocks skipped: the custom content isn't built yet.");
        return;
      }

      foreach (var e in ShopEntries)
      {
        string what = e.Goal == null ? "AddToShop" : $"UnlockAtGoal {e.Goal}";
        BuildingData machine = FindMachine(e.Pack, e.ItemId);
        if (machine != null)
        {
          AddMachineToShop(manager, machine, e, what);
          continue;
        }
        Item item = ResolveItem(e.Pack, e.ItemId, $"{what} ({e.Pack.Id})");
        if (item == null) continue;

        // AddBuildingToShop silently skips items that aren't purchasable.
        if (!item.purchasable)
        {
          item.purchasable = true;
          Diag.Warning($"{what}: '{item.itemName}' wasn't purchasable; made it purchasable ({e.Pack.Id}).");
        }
        if (item.cost <= 0)
          Diag.Warning($"{what}: '{item.itemName}' costs {item.cost}, so it's free in the shop ({e.Pack.Id}).");

        if (e.Goal == null)
        {
          if (!manager.availableItemsForShop.Contains(item))
            manager.availableItemsForShop.Add(item);
          continue;
        }

        ProgressLevelData goal = FindGoal(manager.allProgressDatasNew, e.Goal);
        if (goal == null)
        {
          Diag.Error($"{what}: no goal '{e.Goal}' ({e.Pack.Id}). Goals: {DescribeGoals(manager)}");
          continue;
        }
        // The goal asset outlives the farm, so this runs again on the next load: keep it to one copy.
        if (goal.itemsToUnlock == null) goal.itemsToUnlock = new List<Item>();
        if (!goal.itemsToUnlock.Contains(item))
          goal.itemsToUnlock.Add(item);
      }
    }

    private static void AddMachineToShop(Manager manager, BuildingData machine, ShopEntry e, string what)
    {
      if (e.Goal == null)
      {
        // Not saved by the game: rebuilt from this list on every load, so add it every time.
        if (!manager.availableBuildingsForShop.Contains(machine))
          manager.availableBuildingsForShop.Add(machine);
        return;
      }
      ProgressLevelData goal = FindGoal(manager.allProgressDatasNew, e.Goal);
      if (goal == null)
      {
        Diag.Error($"{what}: no goal '{e.Goal}' ({e.Pack.Id}). Goals: {DescribeGoals(manager)}");
        return;
      }
      if (goal.buildingsToUnlock == null) goal.buildingsToUnlock = new List<BuildingData>();
      if (!goal.buildingsToUnlock.Contains(machine))
        goal.buildingsToUnlock.Add(machine);
    }

    /// <summary>A goal by progressId, or by its number as the game shows it ("Goal 3 Completed!").</summary>
    private static ProgressLevelData FindGoal(List<ProgressLevelData> goals, string key)
    {
      if (goals == null) return null;
      if (int.TryParse(key, out int number))
        return number >= 1 && number <= goals.Count ? goals[number - 1] : null;
      return goals.FirstOrDefault(g => g != null && string.Equals(g.progressId, key, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>"1 = id, 2 = id, ..." for the loaded farm's goals, or a hint when no farm is loaded.</summary>
    internal static string DescribeGoals(Manager manager)
    {
      var goals = manager?.allProgressDatasNew;
      if (goals == null || goals.Count == 0) return "(load a farm to see them)";
      return string.Join(", ", goals.Select((g, i) => $"{i + 1} = {g?.progressId ?? "?"}"));
    }
  }
}
