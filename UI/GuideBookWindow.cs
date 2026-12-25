using System;
using System.Linq;
using UnityEngine;

namespace TinyLib.UI
{
  /// <summary>
  /// The guide book: the pages mods add with <see cref="TinyUI.AddGuidePage"/>, listed by mod. Click
  /// a page to read it, "Back" returns to the list.
  /// </summary>
  internal sealed class GuideBookWindow : TinyWindow
  {
    private readonly ScrollList _contents = new ScrollList();
    private ScrollList _pageScroll;
    private (string Mod, string Title, string Text)? _page;

    public GuideBookWindow() : base("Guide Book", new Rect(320, 10, 380, 420))
    {
      StaysWhenMenuHidden = true; // the title screen and pause menu buttons open it on its own
    }

    protected override void DrawContent()
    {
      if (_page == null) DrawContents();
      else DrawPage(_page.Value);
    }

    private void DrawContents()
    {
      _contents.Begin();
      foreach (var mod in TinyUI.GuidePages.GroupBy(p => p.Mod).OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
      {
        GUILayout.Label(mod.Key, TinyUI.HeaderLabel);
        foreach (var page in mod)
        {
          if (!GUILayout.Button(page.Title)) continue;
          _page = page;
          _pageScroll = new ScrollList(); // each page starts at the top
        }
        GUILayout.Space(4);
      }
      _contents.End();
    }

    private void DrawPage((string Mod, string Title, string Text) page)
    {
      if (GUILayout.Button("Back")) _page = null;
      GUILayout.Label(page.Title, TinyUI.HeaderLabel);
      GUILayout.Label(page.Mod, TinyUI.SmallLabel);
      _pageScroll.Begin();
      GUILayout.Label(page.Text);
      _pageScroll.End();
    }
  }
}
