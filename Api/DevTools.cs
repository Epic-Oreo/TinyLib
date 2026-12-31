using System;
using System.Linq;
using System.Text;
using TinyLib.Internal;

namespace TinyLib
{
  /// <summary>
  /// Tools for making content: reload textures while the game runs, and a report of what TinyLib
  /// loaded and what went wrong. The menu's Settings window and the /reload and /report commands
  /// call these.
  /// </summary>
  public static class DevTools
  {
    /// <summary>
    /// Re-reads every custom texture and updates the game, including plants and items already on
    /// screen. Returns how many sprites changed. Textures come from disk only if they were loaded
    /// from disk: TextureSources.FromPng, pack.json packs, or EmbeddedTexture with a SourceFolder.
    /// </summary>
    public static int ReloadTextures()
    {
      if (!ContentRegistry.IsBuilt)
      {
        Diag.Msg("Nothing to reload yet: the content is built when a farm loads.");
        return 0;
      }
      int changed = ContentRegistry.ReloadTextures();
      Diag.Msg(changed == 0 ? "Reloaded textures: nothing changed." : $"Reloaded textures: {changed} sprite(s) updated.");
      return changed;
    }

    /// <summary>
    /// When true, TinyLib checks once a second whether a PNG it read from disk was saved, and
    /// reloads the textures if so. Off by default.
    /// </summary>
    public static bool AutoReloadTextures { get; set; }

    /// <summary>How many PNG files on disk are being watched for changes.</summary>
    public static int WatchedFileCount => TextureSources.WatchedFileCount;

    /// <summary>Number of warnings and errors logged since the game started (sprite lint included).</summary>
    public static int ProblemCount => Diag.Entries.Count(e => e.Level != Diag.Level.Info);

    /// <summary>Packs, their content, warnings/errors and the sprite lint, as plain text.</summary>
    public static string Report()
    {
      var sb = new StringBuilder();
      sb.AppendLine($"TinyLib: content {(ContentRegistry.IsBuilt ? "built" : "not built yet (loads with the farm)")}");
      sb.AppendLine($"Watched PNG files: {TextureSources.WatchedFileCount}, auto reload {(AutoReloadTextures ? "on" : "off")}");
      sb.AppendLine();

      sb.AppendLine("== Packs ==");
      foreach (var pack in ContentRegistry.AllPacks)
      {
        var c = ContentRegistry.CountsFor(pack);
        sb.AppendLine($"{pack.Id}  ({pack.Source})");
        sb.AppendLine($"   {c.Items} items, {c.Plants} plants, {c.Recipes} recipes, {ContentRegistry.MachineCount(pack)} machines, {ContentRegistry.ModificationCount(pack)} modifications, {ContentRegistry.ShopUnlockCount(pack)} shop unlocks" +
                      (pack.SourceFolder != null ? $", textures from {pack.SourceFolder}" : ""));
      }
      if (!ContentRegistry.AllPacks.Any()) sb.AppendLine("(none)");
      sb.AppendLine();

      // For UnlockAtGoal: the ids (and numbers) of the loaded farm's goals.
      sb.AppendLine("== Goals ==");
      sb.AppendLine(ContentRegistry.DescribeGoals(Manager.instance));
      sb.AppendLine();

      if (ContentRegistry.IsBuilt)
      {
        sb.AppendLine("== Built content ==");
        foreach (var item in ContentRegistry.BuiltItems.Where(i => i != null))
        {
          int value = item.setValueViaItem ? item.itemSetValue : item.value;
          sb.AppendLine($"item  {item.itemName}  [{item.Id}]  value {value}" +
                        (item.recipes != null && item.recipes.Count > 0 ? $", {item.recipes.Count} recipe(s)" : "") +
                        (item.usableForVinegar ? ", vinegar" : ""));
        }
        foreach (var plant in ContentRegistry.BuiltPlants.Where(p => p != null))
          sb.AppendLine($"plant {plant.name}  {plant.growthSprites?.Length} stages, grows in {plant.growthTimeInSeconds}s" +
                        (plant.producer ? $", producer every {plant.produceTimeInSeconds}s" : ""));
        foreach (var machine in ContentRegistry.BuiltMachines.Where(m => m != null))
          sb.AppendLine($"machine {machine.name}  ({machine.specialBuildingType}), costs {machine.cost}");
        sb.AppendLine();
      }

      sb.AppendLine("== Sprite lint ==");
      if (!ContentRegistry.IsBuilt) sb.AppendLine("(runs when the content is built)");
      else if (SpriteSlots.LintResults.Count == 0 && SpriteSlots.LintNotes.Count == 0) sb.AppendLine("All custom sprites look like game sprites.");
      foreach (var line in SpriteSlots.LintResults) sb.AppendLine("! " + line);
      foreach (var line in SpriteSlots.LintNotes) sb.AppendLine("? " + line);
      sb.AppendLine();

      sb.AppendLine("== Warnings and errors ==");
      var problems = Diag.Entries.Where(e => e.Level != Diag.Level.Info && !e.Message.StartsWith("Sprite lint: ")).ToList();
      if (problems.Count == 0) sb.AppendLine("None.");
      foreach (var e in problems)
        sb.AppendLine($"[{e.Time:HH:mm:ss}] {(e.Level == Diag.Level.Error ? "ERROR" : "warn")}: {e.Message}");

      return sb.ToString();
    }
  }
}
