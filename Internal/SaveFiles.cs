using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using HarmonyLib;

namespace TinyLib.Internal
{
  /// <summary>
  /// TinyLib's own files beside the game's save, kept in step with it. SaveManager.NewSave also runs when
  /// the farm isn't written (closing the settings, a friend joining), so files made there are only
  /// captured, and written once SaveCoroutine has written that same save object as the main save.
  /// </summary>
  internal static class SaveFiles
  {
    private static readonly Dictionary<string, string> Captured = new Dictionary<string, string>(); // path -> text
    private static SaveManager.SaveObject _capturedFor;
    private static bool _patched;

    public static void Patch(HarmonyLib.Harmony harmony)
    {
      if (_patched) return;
      harmony.Patch(AccessTools.Method(typeof(SaveManager), "SaveCoroutine"),
                    postfix: new HarmonyMethod(typeof(SaveFiles), nameof(SaveCoroutinePostfix)));
      _patched = true;
    }

    /// <summary>From a NewSave postfix: write <paramref name="text"/> when <paramref name="save"/> (NewSave's [0]) reaches the disk.</summary>
    public static void Capture(SaveManager.SaveObject save, string path, string text)
    {
      if (_capturedFor != save) Captured.Clear(); // from a NewSave that was never written
      _capturedFor = save;
      Captured[path] = text;
    }

    // DoSave calls SaveCoroutine right after NewSave; the returned coroutine then runs over some frames, or at once on quit.
    private static void SaveCoroutinePostfix(SaveManager.SaveObject saveData, string savePath, ref IEnumerator __result)
    {
      if (saveData == null || saveData != _capturedFor) return; // the menu save has its own object
      __result = WriteAfter(__result, savePath, new Dictionary<string, string>(Captured));
      Captured.Clear();
      _capturedFor = null;
    }

    private static IEnumerator WriteAfter(IEnumerator gameSave, string savePath, Dictionary<string, string> files)
    {
      DateTime before = File.GetLastWriteTimeUtc(savePath);
      while (gameSave.MoveNext()) yield return gameSave.Current;
      // The game only logs a failed write, so look at the file: ours must not get ahead of it.
      if (!File.Exists(savePath) || File.GetLastWriteTimeUtc(savePath) == before)
      {
        Diag.Error("The game's save wasn't written, so the mods' farm data wasn't either.");
        yield break;
      }
      foreach (var file in files)
      {
        try { Write(file.Key, file.Value); }
        catch (Exception ex) { Diag.Error($"Couldn't save {Path.GetFileName(file.Key)}: {Commands.Describe(ex)}"); }
      }
    }

    /// <summary>Writes a whole file or leaves the old one: a crash halfway can't cut it short.</summary>
    internal static void Write(string path, string text)
    {
      Directory.CreateDirectory(Path.GetDirectoryName(path));
      string temp = path + ".tmp";
      File.WriteAllText(temp, text);
      if (File.Exists(path)) File.Replace(temp, path, null);
      else File.Move(temp, path);
    }
  }
}
