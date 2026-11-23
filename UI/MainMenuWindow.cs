using System.Linq;
using UnityEngine;

namespace TinyLib.UI
{
  /// <summary>
  /// The main menu: the sections mods add (TinyUI.AddMenuSection; order below 1000), a button for
  /// every window that wants one, then sections with order 1000 and up. The cog at the top left
  /// opens Settings (console, textures, menu style); the "x" hides the whole menu.
  /// </summary>
  internal sealed class MainMenuWindow : TinyWindow
  {
    private const int LateSections = 1000;

    public MainMenuWindow() : base("TinyT", new Rect(10, 10, 300, 0))
    {
      FitHeight = true;
      ShowInMainMenu = false;
    }

    protected override bool HasCogButton => true;

    protected override void OnCogClicked() => TinyUI.Settings.Toggle();

    protected override void OnCloseClicked()
    {
      TinyUI.MenuVisible = false;
      ConsoleWindow.Add("Menu hidden. Press - to show it again.", Commands.LogKind.Command);
    }

    protected override void DrawContent()
    {
      var sections = TinyUI.Sections.ToList();
      foreach (var s in sections.Where(s => s.Order < LateSections)) DrawSection(s.Title, s.Draw);

      foreach (var w in TinyUI.Windows.Where(w => w.ShowInMainMenu).OrderBy(w => w.MenuOrder))
      {
        if (GUILayout.Button(w.Open ? "Close " + w.Title : w.MenuButtonLabel))
          w.Toggle();
      }

      foreach (var s in sections.Where(s => s.Order >= LateSections)) DrawSection(s.Title, s.Draw);
    }

    private static void DrawSection(string title, System.Action draw)
    {
      if (!string.IsNullOrEmpty(title))
      {
        GUILayout.Space(4);
        GUILayout.Label(title, TinyUI.HeaderLabel);
      }
      draw();
    }
  }
}
