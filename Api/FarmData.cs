using System;
using System.Collections.Generic;
using System.IO;
using HarmonyLib;

namespace TinyLib
{
  /// <summary>
  /// A mod's own values for the whole farm (not tied to a machine), saved beside the game's save
  /// slot in UserData/TinyLib/Saves/&lt;id&gt;_slot&lt;N&gt;.json whenever the game saves the farm.
  /// <c>load</c> runs once per farm, before it starts: with the saved values, or empty ones for a new
  /// farm (or a file from another farm), so reset everything there.
  /// </summary>
  public static class FarmData
  {
    private sealed class Entry
    {
      public string Id;
      public Action<MachineSave> Save, Load;
    }

    private static readonly List<Entry> Entries = new List<Entry>();
    private static bool _patched;
    private static Manager _loadedFor;

    public static void Register(string id, Action<MachineSave> save, Action<MachineSave> load)
    {
      Ids.ValidateLocalId(id, "FarmData");
      if (Entries.Exists(e => e.Id == id)) throw new ArgumentException($"FarmData '{id}' was already registered.");
      Entries.Add(new Entry { Id = id, Save = save, Load = load });
      if (_patched) return;
      _patched = true;
      var harmony = new HarmonyLib.Harmony("TinyLib.FarmData");
      try
      {
        harmony.Patch(AccessTools.Method(typeof(SaveManager), "NewSave"), postfix: new HarmonyMethod(typeof(FarmData), nameof(NewSavePostfix)));
        harmony.Patch(AccessTools.Method(typeof(Manager), nameof(Manager.PostStartStuff)), prefix: new HarmonyMethod(typeof(FarmData), nameof(PostStartPrefix)));
        Internal.SaveFiles.Patch(harmony);
      }
      catch (Exception ex)
      {
        Internal.Diag.Error($"FarmData: couldn't patch saving, so mod farm data won't save: {ex.GetType().Name}: {ex.Message}");
      }
    }

    private static string PathOf(string id, int slot) =>
      Path.Combine(MelonLoader.Utils.MelonEnvironment.UserDataDirectory, "TinyLib", "Saves", $"{id}_slot{slot}.json");

    private static void NewSavePostfix(SaveManager __instance, SaveManager.SaveObject[] __result)
    {
      if (__result == null || __result[0] == null) return; // saving is off, or only the menu is saved
      foreach (Entry e in Entries)
      {
        try
        {
          var save = new MachineSave();
          e.Save(save);
          save.Set("tinylib.seed", SaveManager.loadedSeed ?? "");
          Internal.SaveFiles.Capture(__result[0], PathOf(e.Id, __instance.CurrentSaveSlot), save.ToJson());
        }
        catch (Exception ex) { Internal.Diag.Error($"FarmData '{e.Id}': couldn't save: {ex.GetType().Name}: {ex.Message}"); }
      }
    }

    private static void PostStartPrefix(Manager __instance)
    {
      if (_loadedFor == __instance) return;
      _loadedFor = __instance;
      SaveManager sm = SaveManager.instance;
      bool newFarm = sm == null || Traverse.Create(sm).Field("didntHaveLoadFileAtStart").GetValue<bool>();
      foreach (Entry e in Entries)
      {
        var save = new MachineSave();
        try
        {
          string path = newFarm ? null : PathOf(e.Id, sm.CurrentSaveSlot);
          if (path != null && File.Exists(path))
          {
            MachineSave read = MachineSave.FromJson(File.ReadAllText(path));
            if (read.GetString("tinylib.seed") == (SaveManager.loadedSeed ?? "")) save = read;
            else Internal.Diag.Warning($"{Path.GetFileName(path)} belongs to another farm; starting '{e.Id}' fresh.");
          }
        }
        catch (Exception ex) { Internal.Diag.Error($"FarmData '{e.Id}': couldn't read its save, starting fresh: {ex.GetType().Name}: {ex.Message}"); }
        try { e.Load(save); }
        catch (Exception ex) { Internal.Diag.Error($"FarmData '{e.Id}': load failed: {ex.GetType().Name}: {ex.Message}"); }
      }
    }
  }
}
