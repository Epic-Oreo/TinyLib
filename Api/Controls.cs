using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using MelonLoader;
using MelonLoader.Utils;
using TinyLib.Internal;
using TinyLib.UI;
using UnityEngine;

namespace TinyLib
{
  /// <summary>
  /// One rebindable key (with an optional second key), registered by a mod with <see cref="Controls.Register"/>.
  /// <see cref="Held"/>, <see cref="Pressed"/> and <see cref="Released"/> are false while the player types in a
  /// menu text box or is choosing a new key in Settings, so mods don't need their own TinyUI.IsTyping check.
  /// </summary>
  public sealed class Control
  {
    internal MelonPreferences_Entry<string> Entry;
    private string _parsedFrom;
    private KeyCode _key, _alt;

    public string Mod { get; internal set; }
    public string Id { get; internal set; }
    /// <summary>What the player sees in Settings, e.g. "Water".</summary>
    public string Name { get; internal set; }
    public string Description { get; internal set; }
    public KeyCode DefaultKey { get; internal set; }
    public KeyCode DefaultAlt { get; internal set; }
    public KeyCode Key { get { Refresh(); return _key; } }
    /// <summary>A second key that does the same (KeyCode.None for none).</summary>
    public KeyCode Alt { get { Refresh(); return _alt; } }

    /// <summary>
    /// Re-reads the keys when the saved text changed: set in Settings, /controls, or Controls.cfg reloaded
    /// (MelonLoader watches its files). A bad key name falls back to the defaults, warned once per text.
    /// </summary>
    private void Refresh()
    {
      string text = Entry.Value;
      if (ReferenceEquals(text, _parsedFrom)) return;
      _parsedFrom = text;
      if (!Controls.TryParse(text, out _key, out _alt))
      {
        Diag.Warning($"Controls.cfg: '{text}' for {Mod} {Name} isn't a key name (Unity KeyCode, e.g. E, LeftShift, F7, Mouse2). Using {Controls.Format(DefaultKey, DefaultAlt)}.");
        _key = DefaultKey;
        _alt = DefaultAlt;
      }
    }

    /// <summary>The saved text parses (false: the defaults are in use).</summary>
    internal bool Valid => Controls.TryParse(Entry.Value, out _, out _);

    public bool Held => !Controls.Blocked && (Down(Key) || Down(Alt));
    /// <summary>Went down this frame.</summary>
    public bool Pressed => !Controls.Blocked && (Hit(Key) || Hit(Alt));
    /// <summary>Came up this frame.</summary>
    public bool Released => !Controls.Blocked && (Up(Key) || Up(Alt));

    /// <summary>"E", "W / Up Arrow", or "(none)".</summary>
    public string KeysText => Key == KeyCode.None && Alt == KeyCode.None ? "(none)"
      : Alt == KeyCode.None ? Controls.KeyName(Key) : Key == KeyCode.None ? Controls.KeyName(Alt)
      : Controls.KeyName(Key) + " / " + Controls.KeyName(Alt);

    private static bool Down(KeyCode k) => k != KeyCode.None && Input.GetKey(k);
    private static bool Hit(KeyCode k) => k != KeyCode.None && Input.GetKeyDown(k);
    private static bool Up(KeyCode k) => k != KeyCode.None && Input.GetKeyUp(k);
  }

  /// <summary>
  /// Rebindable controls for every TinyLib mod. Saved in UserData/TinyLib/Controls.cfg (one line per control,
  /// e.g. <c>TinyWander_Water = "E"</c> or <c>TinyWander_WalkUp = "W, UpArrow"</c>, using Unity KeyCode names),
  /// and changed in game under Settings → Controls, or with /controls.
  /// <code>static Control Water = Controls.Register("TinyWander", "Water", "Water", KeyCode.E);
  /// ... if (Water.Pressed) ...</code>
  /// </summary>
  public static class Controls
  {
    /// <summary>Where the controls are saved, as players see it.</summary>
    public const string FilePath = "UserData/TinyLib/Controls.cfg";

    private static readonly List<Control> All = new List<Control>();
    private static MelonPreferences_Category _category;

    /// <summary>Every registered control, in registration order.</summary>
    public static IReadOnlyList<Control> List => All;

    /// <summary>Choosing a new key in Settings: which control and which slot (0 key, 1 alt).</summary>
    internal static Control Capturing { get; private set; }
    internal static int CapturingSlot { get; private set; }

    internal static bool Blocked => Capturing != null || TinyUI.IsTyping;

    /// <summary>
    /// Registers a control (or returns the one already registered under that mod and id). Call once, e.g. in
    /// OnInitializeMelon, and keep the result. Keys come from Controls.cfg if the player set them there.
    /// </summary>
    public static Control Register(string mod, string id, string name, KeyCode key, KeyCode alt = KeyCode.None, string description = null)
    {
      if (string.IsNullOrEmpty(mod) || string.IsNullOrEmpty(id)) throw new ArgumentException("A control needs a mod name and an id.");
      Control existing = Find(mod, id);
      if (existing != null) return existing;

      var c = new Control { Mod = mod, Id = id, Name = name ?? id, Description = description, DefaultKey = key, DefaultAlt = alt };
      string identifier = Sanitize(mod) + "_" + Sanitize(id);
      c.Entry = Category.CreateEntry(identifier, Format(key, alt), mod + ": " + c.Name, description);
      Category.LoadFromFile(false); // values already in the file win over the default just given
      All.Add(c);
      Category.SaveToFile(false); // so the file lists every control, ready to edit
      return c;
    }

    public static Control Find(string mod, string id) => All.FirstOrDefault(c => c.Mod == mod && c.Id == id);

    /// <summary>Sets a control's keys and saves Controls.cfg.</summary>
    public static void Set(Control c, KeyCode key, KeyCode alt)
    {
      c.Entry.Value = Format(key, alt);
      Category.SaveToFile(false);
    }

    public static void ResetToDefault(Control c) => Set(c, c.DefaultKey, c.DefaultAlt);

    /// <summary>Re-reads Controls.cfg (after editing it with the game running). Returns how many entries had a bad key name.</summary>
    public static int Reload()
    {
      Category.LoadFromFile(false);
      return All.Count(c => !c.Valid);
    }

    /// <summary>Other controls that use one of this control's keys.</summary>
    public static IEnumerable<Control> ClashesWith(Control c) =>
      All.Where(o => o != c && Shares(o, c));

    private static bool Shares(Control a, Control b)
    {
      bool Has(Control x, KeyCode k) => k != KeyCode.None && (x.Key == k || x.Alt == k);
      return Has(b, a.Key) || Has(b, a.Alt);
    }

    private static MelonPreferences_Category Category
    {
      get
      {
        if (_category != null) return _category;
        _category = MelonPreferences.CreateCategory("TinyLib_Controls", "TinyLib controls");
        string folder = Path.Combine(MelonEnvironment.UserDataDirectory, "TinyLib");
        Directory.CreateDirectory(folder);
        _category.SetFilePath(Path.Combine(folder, "Controls.cfg"));
        return _category;
      }
    }

    internal static string Format(KeyCode key, KeyCode alt) => alt == KeyCode.None ? key.ToString() : key + ", " + alt;

    /// <summary>"E", "W, UpArrow", "None" or "" (no key). Case-insensitive Unity KeyCode names.</summary>
    internal static bool TryParse(string text, out KeyCode key, out KeyCode alt)
    {
      key = alt = KeyCode.None;
      string[] parts = (text ?? "").Split(',').Select(p => p.Trim()).Where(p => p.Length > 0).ToArray();
      if (parts.Length > 2) return false;
      if (parts.Length > 0 && !TryKey(parts[0], out key)) return false;
      if (parts.Length > 1 && !TryKey(parts[1], out alt)) return false;
      return true;
    }

    private static bool TryKey(string name, out KeyCode key)
    {
      key = KeyCode.None;
      foreach (KeyCode k in KeyCodes)
        if (string.Equals(k.ToString(), name, StringComparison.OrdinalIgnoreCase)) { key = k; return true; }
      return false;
    }

    private static KeyCode[] _keyCodes;
    private static KeyCode[] KeyCodes => _keyCodes ?? (_keyCodes = (KeyCode[])Enum.GetValues(typeof(KeyCode)));

    /// <summary>A readable name: "Left Shift", "Up Arrow", "`", "F7".</summary>
    public static string KeyName(KeyCode k)
    {
      switch (k)
      {
        case KeyCode.None: return "(none)";
        case KeyCode.BackQuote: return "`";
        case KeyCode.Minus: return "-";
        case KeyCode.Equals: return "=";
        case KeyCode.Slash: return "/";
        case KeyCode.Backslash: return "\\";
        case KeyCode.LeftBracket: return "[";
        case KeyCode.RightBracket: return "]";
        case KeyCode.Semicolon: return ";";
        case KeyCode.Quote: return "'";
        case KeyCode.Comma: return ",";
        case KeyCode.Period: return ".";
      }
      string s = k.ToString();
      if (s.StartsWith("Alpha") && s.Length == 6) return s.Substring(5);
      if (s.StartsWith("Keypad")) // short, so it fits a button: "Num /", "Num 5", "Num Enter"
      {
        switch (k)
        {
          case KeyCode.KeypadDivide: return "Num /";
          case KeyCode.KeypadMultiply: return "Num *";
          case KeyCode.KeypadMinus: return "Num -";
          case KeyCode.KeypadPlus: return "Num +";
          case KeyCode.KeypadPeriod: return "Num .";
          case KeyCode.KeypadEquals: return "Num =";
        }
        return "Num " + s.Substring(6); // Keypad5 -> "Num 5", KeypadEnter -> "Num Enter"
      }
      // "LeftShift" -> "Left Shift"
      var sb = new System.Text.StringBuilder(s.Length + 4);
      for (int i = 0; i < s.Length; i++)
      {
        if (i > 0 && char.IsUpper(s[i]) && !char.IsUpper(s[i - 1])) sb.Append(' ');
        sb.Append(s[i]);
      }
      return sb.ToString();
    }

    private static string Sanitize(string s) => new string(s.Select(ch => char.IsLetterOrDigit(ch) ? ch : '_').ToArray());

    // ---- choosing a key in Settings ----

    internal static void StartCapture(Control c, int slot)
    {
      Capturing = c;
      CapturingSlot = slot;
    }

    internal static void CancelCapture() => Capturing = null;

    /// <summary>
    /// While choosing: the next key down becomes the binding. Escape cancels, Backspace/Delete clears the slot.
    /// The left and right mouse buttons are left out (they click the menu and work the farm). From TinyLib's OnUpdate.
    /// </summary>
    internal static void Update()
    {
      if (Capturing == null) return;
      foreach (KeyCode k in KeyCodes)
      {
        if (k == KeyCode.None || k == KeyCode.Mouse0 || k == KeyCode.Mouse1 || !Input.GetKeyDown(k)) continue;
        Control c = Capturing;
        Capturing = null;
        if (k == KeyCode.Escape) return;
        KeyCode chosen = k == KeyCode.Backspace || k == KeyCode.Delete ? KeyCode.None : k;
        if (CapturingSlot == 0) Set(c, chosen, c.Alt == chosen ? KeyCode.None : c.Alt);
        else Set(c, c.Key == chosen ? KeyCode.None : c.Key, chosen);
        return;
      }
    }
  }
}
