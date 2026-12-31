using MelonLoader;
using TinyLib.Internal;
using TinyLib.UI;
using UnityEngine;

namespace TinyLib
{
  /// <summary>
  /// The library's own mod entry point: hooks the game's content loading, loads the pack.json packs
  /// in UserData/TinyLib/Packs, runs the texture auto reload, and runs the in-game menu and console
  /// (TinyLib.UI). Content mods add items and plants through <see cref="Content"/>; other mods add
  /// windows, menu sections and commands through TinyUI and Commands.
  /// </summary>
  public class TinyLibMod : MelonMod
  {
    private float _nextWatchCheck;
    private float _reloadAt = -1f;

    public override void OnInitializeMelon()
    {
      TinyUI.Install(); // first, so the console catches every log line from here on
      VersionDisplay.Add("TinyLib", Info.Version);
      ContentRegistry.ApplyPatches(HarmonyInstance); // pack.json packs load on the game's first content load
    }

    public override void OnUpdate()
    {
      TinyUI.Update();
      VersionDisplay.Update();
      GameTab.Update();
      Internal.HoverGuard.Update();
      if (!DevTools.AutoReloadTextures || !ContentRegistry.IsBuilt) return;
      float now = Time.unscaledTime;

      // Wait a moment after noticing a change, so a half-written PNG isn't read mid-save.
      if (_reloadAt >= 0f)
      {
        if (now < _reloadAt) return;
        _reloadAt = -1f;
        DevTools.ReloadTextures();
        return;
      }

      if (now < _nextWatchCheck) return;
      _nextWatchCheck = now + 1f;
      if (TextureSources.AnyWatchedFileChanged())
        _reloadAt = now + 0.4f;
    }
  }
}
