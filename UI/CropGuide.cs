using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace TinyLib.UI
{
  /// <summary>
  /// The Guide Book's crop list, made from the game's own data each time it is opened, so it includes
  /// crops from mods and any changes they make. The rules behind the numbers are in Manager
  /// (HarvestPlant, IsNotFinalHarvest, SetGrowthSprite).
  /// </summary>
  internal static class CropGuide
  {
    internal sealed class Crop
    {
      public string Name, Group, Facts;
      public Item Icon, Seed;
    }

    private static readonly string[] Groups = { "Crops", "Water crops", "Flowers", "Trees" };

    /// <summary>Every plant with a seed, by group and then name. Empty until the game has loaded its items.</summary>
    public static List<Crop> Build()
    {
      IEnumerable<Item> items = SaveManager.allLoadedItemsFromResources;
      if (items == null) return new List<Crop>();
      return items.Where(i => i != null && i.forPlanting && i.linkedPlant != null && i.linkedPlant.Length > 0 && i.linkedPlant[0] != null)
                  .Where(i => !i.linkedPlant[0].name.StartsWith("mush_", StringComparison.Ordinal)) // the game's unfinished underground mushrooms
                  .Distinct()
                  .Select(Describe)
                  .OrderBy(c => Array.IndexOf(Groups, c.Group)).ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
                  .ToList();
    }

    private static Crop Describe(Item seed)
    {
      PlantData p = seed.linkedPlant[0]; // the others only look different
      bool tree = p.pollenType == Manager.PollenType.Tree;
      Item main = Drop(p.output_Main), produce = p.producer ? Drop(p.output_Produce) ?? main : null;
      var facts = new List<string>();

      facts.Add(seed.purchasable ? $"{seed.itemName}: {seed.cost} gold" : $"{seed.itemName}: not sold in the shop");
      facts.Add($"Grows in {Time(p.growthTimeInSeconds)}" +
                (p.isWaterPlant ? ", planted in water" : $", watered {Times(Waterings(p.waterAmount))}"));

      if (produce != null)
        facts.Add($"Then gives 1 {Priced(produce)} every {Time(p.produceTimeInSeconds)}, " +
                  (p.infiniteRegrow ? "for as long as it stands" : Times(p.produceAmount)));

      string each = tree ? " from each piece of trunk" : "";
      if (main != null && p.yield_Main_Max > 0)
        facts.Add($"{(tree ? "Chopped down" : produce != null ? "Last harvest" : "Harvest")}: {Range(p.yield_Main_Min, p.yield_Main_Max)} {Priced(main)}{each}");
      Item extra = Drop(p.output_Extra);
      if (extra != null && p.yield_Extra_Max > 0)
        facts.Add($"Also {Range(p.yield_Extra_Min, p.yield_Extra_Max)} {Priced(extra)}{each}");

      if (!tree)
      {
        int harvests = Harvests(p.producer, p.produceAmount, p.regrowthStages);
        facts.Add(p.infiniteRegrow ? "Grows back forever" : harvests == 1 ? "Doesn't grow back" : $"Grows back {Times(harvests - 1)}");
      }

      Item back = Drop(p.output_Secondary);
      if (back != null && p.yield_Secondary_Max > 0)
        facts.Add($"When it's gone: {Range(p.yield_Secondary_Min, p.yield_Secondary_Max)} {back.itemName}{each}");
      Item sap = Drop(p.output_Sap);
      if (sap != null) facts.Add($"Tree tap: {Priced(sap)}");

      return new Crop
      {
        Name = CropName(seed.itemName, tree),
        Group = tree ? "Trees" : p.isWaterPlant ? "Water crops" : p.pollenType == Manager.PollenType.Wildflower ? "Flowers" : "Crops",
        Icon = produce ?? (tree || main == null ? seed : main),
        Seed = seed,
        Facts = string.Join("\n", facts),
      };
    }

    private static Item Drop(UnityEngine.GameObject template)
    {
      ItemRef drop = template != null ? template.GetComponent<ItemRef>() : null;
      return drop != null && drop.itemRef != null ? drop.itemRef : null;
    }

    private static string Priced(Item item) => $"{item.itemName} ({(item.setValueViaItem ? item.itemSetValue : item.value)} gold)";

    // ---- Plain numbers and text, covered by the self-test ----

    /// <summary>"Apple Sapling" -> "Apple Tree", "Wheat Seed" -> "Wheat".</summary>
    internal static string CropName(string seedName, bool tree)
    {
      foreach (string end in new[] { " Seeds", " Seed", " Spores", " Sapling" })
        if (seedName.EndsWith(end, StringComparison.OrdinalIgnoreCase))
        {
          seedName = seedName.Substring(0, seedName.Length - end.Length);
          break;
        }
      return tree && !seedName.EndsWith(" Tree", StringComparison.OrdinalIgnoreCase) ? seedName + " Tree" : seedName;
    }

    /// <summary>
    /// Growth stops for water at each (waterAmount + 1)th of the way that the tile's count has reached.
    /// Drying out and watering each add 1 to that count, so only every other stop happens.
    /// </summary>
    internal static int Waterings(int waterAmount) => 1 + (waterAmount + 1) / 2;

    /// <summary>Harvests before it's gone. The game only lets a producer regrow after 3 pickings, the last harvest included.</summary>
    internal static int Harvests(bool producer, int produceAmount, int regrowths) =>
      producer && produceAmount < 2 ? 1 : 1 + regrowths;

    internal static string Range(int min, int max) => min >= max ? min.ToString() : $"{min} to {max}";

    internal static string Times(int n) => n == 1 ? "once" : n == 2 ? "twice" : n + " times";

    internal static string Time(float seconds)
    {
      if (seconds < 60f) return seconds.ToString("0.#", CultureInfo.InvariantCulture) + "s";
      int s = (int)Math.Round(seconds);
      return s % 60 == 0 ? $"{s / 60}m" : $"{s / 60}m {s % 60}s";
    }
  }
}
