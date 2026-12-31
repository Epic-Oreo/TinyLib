using System.Linq;
using UnityEngine;

namespace TinyLib.UI
{
  /// <summary>
  /// Settings, opened with the cog at the top left of the main menu: the console, texture reload,
  /// the menu style, then any sections mods add with <see cref="TinyUI.AddSettingsSection"/>.
  /// </summary>
  internal sealed class SettingsWindow : TinyWindow
  {
    public SettingsWindow() : base("Settings", new Rect(320, 10, 380, 0))
    {
      FitHeight = true;
      ShowInMainMenu = false;
    }

    protected override void DrawContent()
    {
      if (GUILayout.Button(TinyUI.Mods.Open ? "Close Mods" : TinyUI.Mods.MenuButtonLabel))
        TinyUI.Mods.Toggle();

      var console = TinyUI.Console;
      if (GUILayout.Button(console.Open ? "Close Console" : console.MenuButtonLabel))
        console.Toggle();

      if (GUILayout.Button("Menu Style: " + TinyUI.Style))
        TinyUI.Style = (MenuStyle)(((int)TinyUI.Style + 1) % 3);

      GUILayout.Space(4);
      GUILayout.Label("Textures", TinyUI.HeaderLabel);
      GUILayout.BeginHorizontal();
      if (GUILayout.Button("Reload Textures"))
        DevTools.ReloadTextures();
      DevTools.AutoReloadTextures = GUILayout.Toggle(DevTools.AutoReloadTextures, " Auto", GUILayout.ExpandWidth(false));
      GUILayout.EndHorizontal();
      if (DevTools.WatchedFileCount > 0)
        GUILayout.Label($"{DevTools.WatchedFileCount} PNG file(s) on disk watched", TinyUI.SmallLabel);
      int problems = DevTools.ProblemCount;
      if (problems > 0)
        GUILayout.Label($"TinyLib has {problems} warning(s)/error(s): /report in the console.", TinyUI.SmallLabel);

      GUILayout.Space(4);
      GUILayout.Label("Machines", TinyUI.HeaderLabel);
      bool one = Internal.ContentRegistry.OneMenuAtATime;
      if (GUILayout.Toggle(one, " One building menu at a time") != one)
        Internal.ContentRegistry.OneMenuAtATime = !one;

      GUILayout.Space(4);
      GUILayout.Label("Controls", TinyUI.HeaderLabel);
      ControlsSection.Draw();

      foreach (var section in TinyUI.SettingsSections.ToList())
      {
        if (!string.IsNullOrEmpty(section.Title))
        {
          GUILayout.Space(4);
          GUILayout.Label(section.Title, TinyUI.HeaderLabel);
        }
        section.Draw();
      }
    }
  }
}
