using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace TinyLib.UI
{
  /// <summary>
  /// The guide book: a crop list made from the game's data, and the pages mods add with
  /// <see cref="TinyUI.AddGuidePage(string,string,string,string)"/>, listed by mod. Click a page to
  /// read it, "Back" returns to the list.
  /// </summary>
  internal sealed class GuideBookWindow : TinyWindow
  {
    private const float SmallIcon = 32f, BigIcon = 48f; // whole multiples of the 16 px art

    private readonly ScrollList _contents = new ScrollList();
    private ScrollList _pageScroll;
    private GuidePage _page;
    private List<(bool Heading, string Text)> _parts;
    private List<CropGuide.Crop> _crops; // set while the crop list is open
    private string _search = "";
    private GUIStyle _entry, _title;
    private GUISkin _stylesFor;

    public GuideBookWindow() : base("Guide Book", new Rect(320, 10, 520, 540))
    {
      StaysWhenMenuHidden = true; // the title screen and pause menu buttons open it on its own
    }

    protected override void DrawContent()
    {
      EnsureStyles();
      if (_crops != null) DrawCrops();
      else if (_page != null) DrawPage();
      else DrawContents();
      if (Event.current.type == EventType.Repaint) ItemIcons.ReleaseSheets();
    }

    private void EnsureStyles()
    {
      if (_entry != null && _stylesFor == GUI.skin) return;
      _stylesFor = GUI.skin;
      _entry = new GUIStyle(GUI.skin.button) { alignment = TextAnchor.MiddleLeft };
      _entry.padding = new RectOffset((int)SmallIcon + 24, _entry.padding.right, _entry.padding.top, _entry.padding.bottom);
      _title = new GUIStyle(TinyUI.HeaderLabel) { fontSize = TinyUI.HeaderLabel.fontSize + 5, alignment = TextAnchor.MiddleLeft };
    }

    private void DrawContents()
    {
      _contents.Begin();
      GUILayout.Label("The farm", TinyUI.HeaderLabel);
      if (Entry("All crops", ItemIcons.Find("Strawberry")))
      {
        _crops = CropGuide.Build();
        _pageScroll = new ScrollList();
      }
      foreach (var mod in TinyUI.GuidePages.GroupBy(p => p.Mod).OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
      {
        GUILayout.Space(8);
        GUILayout.Label(mod.Key, TinyUI.HeaderLabel);
        foreach (GuidePage page in mod)
        {
          if (!Entry(page.Title, page.FindIcon())) continue;
          _page = page;
          _parts = GuidePage.SplitHeadings(page.Text);
          _pageScroll = new ScrollList(); // each page starts at the top
        }
      }
      _contents.End();
    }

    /// <summary>A wide button with a picture at its left.</summary>
    private bool Entry(string text, Item icon)
    {
      bool clicked = GUILayout.Button(text, _entry, GUILayout.Height(SmallIcon + 14));
      Rect r = GUILayoutUtility.GetLastRect();
      ItemIcons.Draw(new Rect(r.x + 12, r.y + 4, SmallIcon, SmallIcon), icon);
      return clicked;
    }

    private void DrawPage()
    {
      GuidePage page = _page;
      if (GUILayout.Button("Back")) _page = null;
      Header(page.Title, page.Mod, page.FindIcon());
      _pageScroll.Begin();
      foreach (var part in _parts)
      {
        if (part.Heading) GUILayout.Space(8);
        GUILayout.Label(part.Text, part.Heading ? TinyUI.HeaderLabel : GUI.skin.label);
      }
      _pageScroll.End();
    }

    private void Header(string title, string under, Item icon)
    {
      GUILayout.BeginHorizontal();
      if (icon != null) ItemIcons.Layout(icon, BigIcon);
      GUILayout.BeginVertical();
      GUILayout.Label(title, _title);
      GUILayout.Label(under, TinyUI.SmallLabel);
      GUILayout.EndVertical();
      GUILayout.EndHorizontal();
    }

    private void DrawCrops()
    {
      List<CropGuide.Crop> crops = _crops;
      if (GUILayout.Button("Back")) _crops = null;
      Header("All crops", $"{crops.Count} crops. Prices in brackets are what one sells for.", ItemIcons.Find("Strawberry"));
      GUILayout.BeginHorizontal();
      GUILayout.Label("Search", GUILayout.Width(70));
      _search = GUILayout.TextField(_search);
      GUILayout.EndHorizontal();

      _pageScroll.Begin();
      string group = null;
      foreach (CropGuide.Crop crop in crops)
      {
        if (crop.Name.IndexOf(_search.Trim(), StringComparison.OrdinalIgnoreCase) < 0) continue;
        if (crop.Group != group) GUILayout.Label(group = crop.Group, _title);
        GUILayout.BeginHorizontal(GUI.skin.box);
        GUILayout.BeginVertical(GUILayout.Width(BigIcon + 8));
        ItemIcons.Layout(crop.Icon, BigIcon);
        if (crop.Seed != crop.Icon) ItemIcons.Layout(crop.Seed, SmallIcon);
        GUILayout.EndVertical();
        GUILayout.BeginVertical();
        GUILayout.Label(crop.Name, TinyUI.HeaderLabel);
        GUILayout.Label(crop.Facts);
        GUILayout.EndVertical();
        GUILayout.EndHorizontal();
        GUILayout.Space(4);
      }
      if (group == null) GUILayout.Label(crops.Count == 0 ? "The game hasn't loaded its crops yet." : "No crop has that name.");
      _pageScroll.End();
    }
  }

  /// <summary>One page of the guide book.</summary>
  internal sealed class GuidePage
  {
    public string Mod, Title, Text, Icon;

    private Item _icon;

    /// <summary>The item whose picture the page shows, or null.</summary>
    public Item FindIcon() => _icon != null || Icon == null ? _icon : _icon = ItemIcons.Find(Icon);

    /// <summary>Splits page text at its headings: lines in capitals, which may end in a note in brackets.</summary>
    internal static List<(bool Heading, string Text)> SplitHeadings(string text)
    {
      var parts = new List<(bool Heading, string Text)>();
      var body = new List<string>();
      void EndBody()
      {
        string joined = string.Join("\n", body).Trim('\n');
        if (joined.Length > 0) parts.Add((false, joined));
        body.Clear();
      }
      foreach (string line in text.Replace("\r", "").Split('\n'))
      {
        string start = line.Split('(')[0].Trim();
        bool heading = start.Count(char.IsLetter) >= 3 && char.IsLetter(start[0]) && start == start.ToUpperInvariant();
        if (!heading)
        {
          body.Add(line.StartsWith("- ", StringComparison.Ordinal) ? "\u2022 " + line.Substring(2) : line);
          continue;
        }
        EndBody();
        parts.Add((true, line));
      }
      EndBody();
      return parts;
    }
  }
}
