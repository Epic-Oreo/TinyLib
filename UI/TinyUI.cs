using System;
using System.Collections.Generic;
using System.Linq;
using MelonLoader;
using UnityEngine;

namespace TinyLib.UI
{
  public enum MenuStyle
  {
    /// <summary>Built from the game's own UI sprites (GameSkin). Falls back to Unity's look until they're loaded.</summary>
    Game,
    /// <summary>A dark Catppuccin theme (DarkSkin).</summary>
    Dark,
    /// <summary>Unity's default IMGUI look.</summary>
    Unity,
  }

  /// <summary>
  /// TinyLib's in-game menu. Other mods extend it with windows (<see cref="RegisterWindow"/>),
  /// main-menu sections (<see cref="AddMenuSection"/>) and console commands (TinyLib.Commands).
  ///
  /// Keys (rebindable, see TinyLib.Controls): '-' shows/hides the menu, '`' toggles the console, '/' opens the console with "/" typed.
  /// None of them (and none of the game's) fire while typing in a menu text box; check
  /// <see cref="IsTyping"/> before your own hotkeys too.
  /// </summary>
  public static class TinyUI
  {
    private sealed class Section
    {
      public string Title;
      public Action Draw;
      public int Order;
      public int Index;
    }

    private const int FirstWindowId = 0x71A0; // away from 0.., in case another mod uses GUI.Window too

    private static readonly List<TinyWindow> _windows = new List<TinyWindow>();
    private static readonly List<Section> _sections = new List<Section>();
    private static readonly List<Section> _settingsSections = new List<Section>();
    private static MainMenuWindow _mainMenu;
    private static MenuStyle _style = MenuStyle.Game;
    private static bool _weDisabledGameInput;
    private static bool _installed;
    private static Control _menuKey, _consoleKey, _commandKey;
    internal static Control ConsoleKey => _consoleKey;
    internal static Control CommandKey => _commandKey;

    /// <summary>The console window (log + commands).</summary>
    public static ConsoleWindow Console { get; private set; }

    /// <summary>The list of loaded mods (also on the title screen's "Mods" button).</summary>
    public static TinyWindow Mods { get; private set; }

    /// <summary>The Settings window (the cog on the main menu).</summary>
    public static TinyWindow Settings { get; private set; }

    /// <summary>Whether the menu is shown ('-'). Windows with StaysWhenMenuHidden (the console) ignore it.</summary>
    public static bool MenuVisible { get; set; } = true;

    public static MenuStyle Style
    {
      get => _style;
      set
      {
        if (_style == value) return;
        _style = value;
        foreach (var w in _windows.Where(w => w.FitHeight))
          w.Rect.height = 0; // GUILayout.Window re-fits it to the new style
      }
    }

    /// <summary>
    /// True while a menu text box has the keyboard (console, searches). Skip your hotkeys then.
    /// TinyLib also pauses the game's own keys meanwhile (its Manager.disableFromSearch flag).
    /// </summary>
    public static bool IsTyping => GUIUtility.keyboardControl != 0;

    /// <summary>True when the active style has a dark background (choose light text colours then).</summary>
    public static bool IsDarkStyle => CurrentSkin == null || CurrentSkin.name != GameSkin.SkinName;

    /// <summary>The skin windows are drawn with this frame, or null for Unity's default.</summary>
    public static GUISkin CurrentSkin { get; private set; }

    public static IReadOnlyList<TinyWindow> Windows => _windows;

    /// <summary>Adds a window. It gets an "Open ..." button in the main menu unless ShowInMainMenu is off.</summary>
    public static T RegisterWindow<T>(T window) where T : TinyWindow
    {
      if (window == null) throw new ArgumentNullException(nameof(window));
      if (_windows.Contains(window)) return window;
      window.WindowId = FirstWindowId + _windows.Count;
      _windows.Add(window);
      return window;
    }

    /// <summary>
    /// Adds a block of controls to the main menu, drawn with GUILayout. Sections are sorted by
    /// <paramref name="order"/>; below 1000 they come before the window buttons, 1000 and up after.
    /// <paramref name="title"/> is a small header (null for none). Options belong in
    /// <see cref="AddSettingsSection"/> instead.
    /// <code>TinyUI.AddMenuSection("My Mod", () => { if (GUILayout.Button("Do it")) DoIt(); });</code>
    /// </summary>
    public static void AddMenuSection(string title, Action draw, int order = 0)
    {
      if (draw == null) throw new ArgumentNullException(nameof(draw));
      _sections.Add(new Section { Title = title, Draw = draw, Order = order, Index = _sections.Count });
      _sections.Sort(BySection); // here, not on every OnGUI event
    }

    /// <summary>
    /// Adds a block of controls to the Settings window (the cog on the main menu), after TinyLib's
    /// own settings. Sorted by <paramref name="order"/>. For options rather than actions.
    /// </summary>
    public static void AddSettingsSection(string title, Action draw, int order = 0)
    {
      if (draw == null) throw new ArgumentNullException(nameof(draw));
      _settingsSections.Add(new Section { Title = title, Draw = draw, Order = order, Index = _settingsSections.Count });
      _settingsSections.Sort(BySection);
    }

    private static int BySection(Section a, Section b) => a.Order != b.Order ? a.Order.CompareTo(b.Order) : a.Index.CompareTo(b.Index);

    internal static TinyWindow Guide { get; private set; }

    internal static readonly List<GuidePage> GuidePages = new List<GuidePage>();

    /// <summary>
    /// Adds a page to the Guide Book (buttons on the title screen, the Esc pause menu and TinyLib's menu), where players read how your mod
    /// works. Pages are listed under <paramref name="mod"/>, in the order you add them. Long text
    /// wraps and scrolls; use "\n" for line breaks. A line in capitals becomes a heading.
    /// <code>TinyUI.AddGuidePage("My Mod", "Growing maples", "Plant a sapling, then...");</code>
    /// </summary>
    public static void AddGuidePage(string mod, string title, string text) => AddGuidePage(mod, title, text, null);

    /// <summary>
    /// Same, with a picture: <paramref name="iconItem"/> is the id or English name of any item, the game's or a mod's.
    /// <code>TinyUI.AddGuidePage("My Mod", "Growing maples", "Plant a sapling, then...", "Maple Syrup");</code>
    /// </summary>
    public static void AddGuidePage(string mod, string title, string text, string iconItem)
    {
      if (string.IsNullOrEmpty(mod)) throw new ArgumentException("A guide page needs a mod name.", nameof(mod));
      if (string.IsNullOrEmpty(title)) throw new ArgumentException("A guide page needs a title.", nameof(title));
      if (string.IsNullOrEmpty(text)) throw new ArgumentException($"Guide page '{title}' needs text.", nameof(text));
      GuidePages.Add(new GuidePage { Mod = mod, Title = title, Text = text, Icon = iconItem });
    }

    internal static IEnumerable<(string Title, Action Draw, int Order)> SettingsSections =>
      _settingsSections.Select(s => (s.Title, s.Draw, s.Order));

    internal static IEnumerable<(string Title, Action Draw, int Order)> Sections =>
      _sections.Select(s => (s.Title, s.Draw, s.Order));

    // ============================================================================================
    // Shared label styles (rebuilt per skin)
    // ============================================================================================

    private static GUISkin _stylesFor;
    private static GUIStyle _small, _centered, _header;

    /// <summary>A smaller label for hints. Works in every style, unlike a rich-text size tag.</summary>
    public static GUIStyle SmallLabel { get { EnsureStyles(); return _small; } }

    /// <summary>A label centred in its space (e.g. between "&lt;" and "&gt;" buttons).</summary>
    public static GUIStyle CenteredLabel { get { EnsureStyles(); return _centered; } }

    /// <summary>A section header.</summary>
    public static GUIStyle HeaderLabel { get { EnsureStyles(); return _header; } }

    private static void EnsureStyles()
    {
      if (_small != null && _stylesFor == GUI.skin) return;
      _stylesFor = GUI.skin;
      int size = GUI.skin.label.fontSize > 0 ? GUI.skin.label.fontSize : 13;
      _small = new GUIStyle(GUI.skin.label) { fontSize = Math.Max(10, size - 3) };
      _centered = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, wordWrap = false };
      _header = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, fontSize = size + 1 };
    }

    // ============================================================================================
    // Running it
    // ============================================================================================

    internal static void Install()
    {
      if (_installed) return;
      _installed = true;
      ConsoleWindow.InstallLogCapture();
      _mainMenu = RegisterWindow(new MainMenuWindow());
      Console = RegisterWindow(new ConsoleWindow());
      Settings = RegisterWindow(new SettingsWindow());
      Mods = RegisterWindow(new ModsWindow());
      _menuKey = Controls.Register("TinyLib", "ToggleMenu", "Show/hide menu", KeyCode.Minus);
      _consoleKey = Controls.Register("TinyLib", "ToggleConsole", "Console", KeyCode.BackQuote);
      _commandKey = Controls.Register("TinyLib", "OpenCommand", "Type a command", KeyCode.Slash, KeyCode.KeypadDivide);
      Guide = RegisterWindow(new GuideBookWindow());
      AddGuidePage("TinyLib", "Menu and console",
        "The menu has a button for each window your mods add, and this guide book.\n\n" +
        "By default, - shows or hides the menu, ` opens the console and / starts a command. " +
        "Type /help in the console to list every command.\n\n" +
        "The C button at the top left of the menu opens Settings, where you can change the menu style and any mod's keys.", "Gears");
      AddGuidePage("TinyLib", "Mods and content packs",
        "The Mods button, on the title screen and in Settings, lists every mod you have and what it adds.\n\n" +
        "Some mods are just a folder with a pack.json and pictures. Put that folder in UserData/TinyLib/Packs, inside the game's folder, and restart the game.\n\n" +
        "If something is missing, type /report in the console to see any problems.\n\n" +
        "Take care when removing a mod: items and plants it added can disappear from your farm. Copy your save first.", "Compost Great");
      MelonEvents.OnGUI.Subscribe(Draw, 100); // the higher the value, the later (on top)
    }

    /// <summary>Menu hotkeys. Called from TinyLibMod.OnUpdate.</summary>
    internal static void Update()
    {
      if (!_installed) return;
      GuideBookButtons.Update();
      Controls.Update(); // choosing a key in Settings
      if (_menuKey.Pressed) // false while typing or choosing a key
        MenuVisible = !MenuVisible;
      else if (_consoleKey.Pressed)
        Console.Toggle();
      else if (_commandKey.Pressed)
        Console.OpenForCommand();
    }

    private static bool IsShown(TinyWindow w) =>
      w == _mainMenu ? MenuVisible : w.Open && (MenuVisible || w.StaysWhenMenuHidden);

    private static void Draw()
    {
      // Escape leaves any of our text boxes (the console's own handler sees it first), so hotkeys work again.
      Event ev = Event.current;
      if (ev != null && ev.type == EventType.KeyDown && ev.keyCode == KeyCode.Escape && IsTyping)
      {
        GUI.FocusControl(null);
        GUIUtility.keyboardControl = 0;
        ev.Use();
      }
      bool any = false;
      foreach (var w in _windows)
        if (IsShown(w)) { any = true; break; }
      if (!any)
      {
        SyncGameInput();
        MenuCursor.Update(false);
        return;
      }

      GUISkin previousSkin = GUI.skin;
      try
      {
        CurrentSkin = _style == MenuStyle.Game ? GameSkin.Get()
                    : _style == MenuStyle.Dark ? DarkSkin.Get()
                    : null;
        if (CurrentSkin != null) GUI.skin = CurrentSkin;

        for (int i = 0; i < _windows.Count; i++) // by index: a window may register another while drawing
          if (IsShown(_windows[i])) _windows[i].Draw(); // errors are caught inside TinyWindow.Draw's window function
      }
      finally
      {
        GUI.skin = previousSkin;
        BlockClicksOverWindows();
        SyncGameInput();
        if (Event.current != null && Event.current.type == EventType.Repaint)
          MenuCursor.Update(IsOverWindow(Event.current.mousePosition));
      }
    }

    private static bool IsOverWindow(Vector2 mouse)
    {
      foreach (var w in _windows)
        if (IsShown(w) && w.Rect.Contains(mouse)) return true;
      return false;
    }

    /// <summary>Stops clicks on our windows from also reaching the game.</summary>
    private static void BlockClicksOverWindows()
    {
      Event e = Event.current;
      if (e == null || (e.type != EventType.MouseDown && e.type != EventType.MouseUp)) return;

      if (IsOverWindow(e.mousePosition))
      {
        e.Use();
      }
      else if (e.type == EventType.MouseDown && GUIUtility.keyboardControl != 0)
      {
        // Clicking the game leaves our text boxes, so the game gets its keys back.
        GUI.FocusControl(null);
        GUIUtility.keyboardControl = 0;
      }
    }

    /// <summary>
    /// While typing in our text boxes, set the game's own "typing in the search bar" flag so its
    /// hotkeys and camera keys don't react; clear it again afterwards (only if we set it).
    /// </summary>
    private static void SyncGameInput()
    {
      Manager manager = Manager.instance;
      if (manager == null) { _weDisabledGameInput = false; return; }
      if (IsTyping)
      {
        if (!manager.disableFromSearch)
        {
          manager.disableFromSearch = true;
          _weDisabledGameInput = true;
        }
      }
      else if (_weDisabledGameInput)
      {
        manager.disableFromSearch = false;
        _weDisabledGameInput = false;
      }
    }
  }
}
