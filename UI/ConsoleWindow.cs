using System;
using System.Collections.Generic;
using System.Linq;
using MelonLoader;
using UnityEngine;

namespace TinyLib.UI
{
  /// <summary>
  /// A chat-style console: the log (every mod's MelonLoader messages, plus Unity errors) with a
  /// command line under it. Lines starting with "/" run <see cref="Commands"/>; other lines go to <see cref="Commands.PlainTextHandler"/>. Get it from
  /// <see cref="TinyUI.Console"/>; <see cref="Add"/> writes a line from any thread.
  ///
  /// Keys: ` toggles it, / opens it with "/" typed. In the box: Enter runs, Up/Down go through
  /// history or, once something is typed, the popup (Tab or Enter then takes the picked one), Tab completes commands and their arguments, Esc leaves the box.
  /// While a command is typed, a popup shows its usage and what fits, and faded text what Tab fills in.
  /// </summary>
  public sealed class ConsoleWindow : TinyWindow
  {
    public const string InputControlName = "TinyLibConsoleInput";
    private const int MaxLines = 400;

    private struct Line
    {
      public string Text;
      public Commands.LogKind Kind;
      public int Repeat;
    }

    // Log lines can arrive from any thread (MelonLogger callbacks), so they're locked.
    private static readonly object LinesLock = new object();
    private static readonly List<Line> _lines = new List<Line>();
    private static int _version;
    private static bool _installed;

    internal ConsoleWindow() : base("Console", new Rect(10, 380, 620, 360))
    {
      StaysWhenMenuHidden = true;
      ShowInMainMenu = false; // opened from Settings, or with ` and /
    }

    public override string MenuButtonLabel => TinyUI.ConsoleKey == null ? "Console"
      : $"Console  ( {Controls.KeyName(TinyUI.ConsoleKey.Key)} or {Controls.KeyName(TinyUI.CommandKey.Key)} )";

    private readonly ScrollList _list = new ScrollList { FollowEnd = true };
    private readonly List<string> _history = new List<string>();
    private int _historyIndex = -1;
    private string _input = "";
    private bool _focusNext;
    private bool _cursorToEnd;
    private int _slashFixFrames;
    private bool _showLogs = true;

    // What the popup shows for _hintFor; worked out only when the input changes.
    private const int MaxHints = 10;
    private string _hintFor, _structure, _filled = "";
    private List<string> _hints = new List<string>(), _hintLines = new List<string>();
    private int _picked = -1, _topHint; // the row picked with Up/Down (-1 none), and the first one in view
    private bool _typed; // the player typed what's in the box: Up/Down pick from the popup instead of history
    private GUIStyle _ghostStyle;

    // The lines as drawn, rebuilt on a Layout event when the log, the filter or the skin changes. Only the
    // lines in view are laid out: 400 word-wrapped labels measured twice a frame were the console's whole cost.
    private sealed class Shown
    {
      public string Text;
      public GUIStyle Style;
      public float Height = -1f; // measured at _measuredWidth; -1 not yet
    }

    private const float Overscan = 40f;
    private readonly List<Shown> _shown = new List<Shown>();
    private readonly GUIContent _measure = new GUIContent();
    private int _shownVersion = -1;
    private bool _shownLogs;
    private GUISkin _shownSkin;
    private float _lineWidth, _measuredWidth;
    private int _from, _to; // the lines laid out this frame (fixed at Layout so every event draws the same)
    private float _gapAbove, _gapBelow;

    // Line styles, rebuilt when the skin changes.
    private GUISkin _stylesFor;
    private readonly Dictionary<Commands.LogKind, GUIStyle> _styles = new Dictionary<Commands.LogKind, GUIStyle>();

    // ============================================================================================
    // Log capture
    // ============================================================================================

    /// <summary>Starts collecting log lines. Called once by TinyLib at start-up.</summary>
    internal static void InstallLogCapture()
    {
      if (_installed) return;
      _installed = true;

      MelonLogger.MsgDrawingCallbackHandler += (melonColor, textColor, section, msg) => Add(Prefix(section) + msg, Commands.LogKind.Info);
      MelonLogger.WarningCallbackHandler += (section, msg) => Add(Prefix(section) + msg, Commands.LogKind.Warning);
      MelonLogger.ErrorCallbackHandler += (section, msg) => Add(Prefix(section) + msg, Commands.LogKind.Error);

      // Unity's own errors only go to Player.log otherwise (e.g. the IMGUI scrollbar exception).
      Application.logMessageReceivedThreaded += (condition, stackTrace, type) =>
      {
        if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
          Add("[Unity] " + condition, Commands.LogKind.Error);
      };

      Commands.Register(new Commands.Command { Name = "clear", Description = "Clears the console.", Run = ctx => ClearLines() });
      Add($"Console. Commands start with /, try /help. {(TinyUI.ConsoleKey != null ? TinyUI.ConsoleKey.KeysText : "`")} toggles this window.", Commands.LogKind.Command);
    }

    private static string Prefix(string section) => string.IsNullOrEmpty(section) ? "" : $"[{section}] ";

    /// <summary>Adds a line. The same line again right after is counted instead of repeated.</summary>
    public static void Add(string text, Commands.LogKind kind)
    {
      if (string.IsNullOrEmpty(text)) return;
      lock (LinesLock)
      {
        int last = _lines.Count - 1;
        if (last >= 0 && _lines[last].Kind == kind && _lines[last].Text == text)
        {
          var l = _lines[last];
          l.Repeat++;
          _lines[last] = l;
        }
        else
        {
          _lines.Add(new Line { Text = text, Kind = kind, Repeat = 1 });
          if (_lines.Count > MaxLines) _lines.RemoveRange(0, _lines.Count - MaxLines);
        }
        _version++;
      }
    }

    public static void ClearLines()
    {
      lock (LinesLock)
      {
        _lines.Clear();
        _version++;
      }
    }

    // ============================================================================================
    // Opening
    // ============================================================================================

    protected override void OnOpened() => _focusNext = true;

    protected override void OnClosed() => Unfocus();

    /// <summary>Opens with "/" already typed, ready for a command (the / key).</summary>
    public void OpenForCommand()
    {
      Open = true;
      _input = "/";
      _focusNext = true;
      _cursorToEnd = true;
      _slashFixFrames = 3; // the "/" key press may also reach the box: don't end up with "//"
    }

    /// <summary>Opens the console and runs a command, as if typed.</summary>
    public void Run(string command)
    {
      Open = true;
      Submit(command);
    }

    // ============================================================================================
    // Drawing
    // ============================================================================================

    protected override void DrawContent()
    {
      HandleKeys();
      EnsureStyles(TinyUI.IsDarkStyle);

      GUILayout.BeginHorizontal();
      _showLogs = GUILayout.Toggle(_showLogs, " Show logs", GUILayout.ExpandWidth(false));
      GUILayout.FlexibleSpace();
      if (GUILayout.Button("Clear", GUILayout.ExpandWidth(false))) ClearLines();
      if (GUILayout.Button("Copy", GUILayout.ExpandWidth(false))) GUIUtility.systemCopyBuffer = AllText();
      GUILayout.EndHorizontal();

      bool layout = Event.current.type == EventType.Layout;
      if (layout) RefreshShown();
      _list.Begin();
      if (layout) PlanLines();
      if (_gapAbove > 0f) GUILayout.Space(_gapAbove);
      for (int i = _from; i < _to && i < _shown.Count; i++)
      {
        GUILayout.Label(_shown[i].Text, _shown[i].Style);
        if (Event.current.type == EventType.Repaint) _lineWidth = GUILayoutUtility.GetLastRect().width;
      }
      if (_gapBelow > 0f) GUILayout.Space(_gapBelow);
      _list.End();

      GUILayout.BeginHorizontal();
      GUI.SetNextControlName(InputControlName);
      string before = _input;
      _input = GUILayout.TextField(_input ?? "");
      Rect field = GUILayoutUtility.GetLastRect(); // only right on Repaint
      if (_slashFixFrames > 0)
      {
        _slashFixFrames--;
        if (_input.StartsWith("//")) _input = _input.Substring(1);
      }
      if (_input != before)
      {
        _typed = HasText(_input);
        _historyIndex = -1;
      }
      if (GUILayout.Button("Send", GUILayout.ExpandWidth(false)))
        Submit(_input);
      GUILayout.EndHorizontal();
      if (Event.current.type == EventType.Repaint && GUI.GetNameOfFocusedControl() == InputControlName) DrawHints(field);

      if (_focusNext)
      {
        _focusNext = false;
        GUI.FocusControl(InputControlName);
      }
      if (_cursorToEnd && GUI.GetNameOfFocusedControl() == InputControlName && GUIUtility.keyboardControl != 0)
      {
        _cursorToEnd = false;
        var editor = (TextEditor)GUIUtility.GetStateObject(typeof(TextEditor), GUIUtility.keyboardControl);
        editor.text = _input;
        editor.MoveTextEnd();
      }
    }

    /// <summary>The popup over the end of the log, and the faded rest of the line in the box. Repaint only: it takes no clicks.</summary>
    private void DrawHints(Rect field)
    {
      UpdateHints();
      string fill = _picked >= 0 ? _hintLines[_picked] : _filled;
      string ghost = fill.StartsWith(_input, StringComparison.OrdinalIgnoreCase) ? fill.Substring(_input.Length) : "";
      if (ghost.Trim().Length > 0)
      {
        float x = GUI.skin.textField.GetCursorPixelPosition(field, new GUIContent(_input), _input.Length).x;
        var rest = new Rect(x, field.y, field.xMax - x, field.height);
        // A line too long for the box is scrolled, so its end isn't where we'd draw.
        if (_ghostStyle.CalcSize(new GUIContent(ghost)).x <= rest.width) _ghostStyle.Draw(rest, ghost, false, false, false, false);
      }

      if (_structure == null && _hints.Count == 0) return;
      GUIStyle box = GUI.skin.box, head = _styles[Commands.LogKind.Command], row = _styles[Commands.LogKind.Info];
      var lines = new List<KeyValuePair<GUIStyle, GUIContent>>();
      void Add(GUIStyle style, string text) => lines.Add(new KeyValuePair<GUIStyle, GUIContent>(style, new GUIContent(text)));
      if (_structure != null) Add(head, _structure);
      for (int i = _topHint; i < _hints.Count && i < _topHint + MaxHints; i++)
        Add(i == _picked ? head : row, (i == _picked ? "> " : "") + _hints[i]);
      if (_hints.Count > MaxHints) Add(row, _picked >= 0 ? $"({_picked + 1} of {_hints.Count})" : $"...and {_hints.Count - MaxHints} more");

      float width = field.width - box.padding.horizontal;
      float height = lines.Sum(l => l.Key.CalcHeight(l.Value, width)) + box.padding.vertical;
      var popup = new Rect(field.x, field.y - height - 2f, field.width, height);
      for (int i = 0; i < 4; i++) box.Draw(popup, false, false, false, false); // Unity's own box is see-through: layer it over the log
      float y = popup.y + box.padding.top;
      foreach (var l in lines)
      {
        float h = l.Key.CalcHeight(l.Value, width);
        l.Key.Draw(new Rect(popup.x + box.padding.left, y, width, h), l.Value, false, false, false, false);
        y += h;
      }
    }

    /// <summary>Works out the popup for what's in the box now, if that changed; nothing is picked then.</summary>
    private void UpdateHints()
    {
      if (_hintFor == _input) return;
      _hintFor = _input;
      _hints = Commands.Hint(_input, out _hintLines, out _structure);
      _filled = Commands.Fill(_input);
      _picked = -1;
      _topHint = 0;
    }

    /// <summary>Moves the picked row up or down, around the ends, and scrolls it into view.</summary>
    private void Pick(int step)
    {
      if (_hints.Count == 0) return;
      _picked = _picked < 0 ? (step > 0 ? 0 : _hints.Count - 1) : (_picked + step + _hints.Count) % _hints.Count;
      _topHint = Mathf.Clamp(_topHint, _picked - MaxHints + 1, _picked);
    }

    /// <summary>More than the "/" the console opens with.</summary>
    private static bool HasText(string input) => input.Trim('/', ' ').Length > 0;

    /// <summary>Rebuilds the drawn lines if the log, the filter or the skin changed, and measures them once the width is known.</summary>
    private void RefreshShown()
    {
      if (_lineWidth > 0f && Math.Abs(_lineWidth - _measuredWidth) > 0.5f)
      {
        _measuredWidth = _lineWidth;
        foreach (var s in _shown) s.Height = -1f;
      }
      if (_shownVersion != _version || _shownLogs != _showLogs || _shownSkin != _stylesFor)
      {
        lock (LinesLock)
        {
          _shownVersion = _version;
          _shown.Clear();
          foreach (var line in _lines)
          {
            if (!_showLogs && line.Kind != Commands.LogKind.Command && line.Kind != Commands.LogKind.Input) continue;
            string text = line.Repeat > 1 ? $"{line.Text}  (x{line.Repeat})" : line.Text;
            _shown.Add(new Shown { Text = line.Kind == Commands.LogKind.Input ? "> " + text : text, Style = _styles[line.Kind] });
          }
        }
        _shownLogs = _showLogs;
        _shownSkin = _stylesFor;
      }
      if (_measuredWidth <= 0f) return;
      foreach (var s in _shown)
      {
        if (s.Height >= 0f) continue;
        _measure.text = s.Text;
        s.Height = s.Style.CalcHeight(_measure, _measuredWidth);
      }
    }

    /// <summary>Which lines to lay out this frame: those in view, with a space for the rest above and below.</summary>
    private void PlanLines()
    {
      _gapAbove = _gapBelow = 0f;
      _from = 0;
      _to = _shown.Count;
      // Until a repaint gave the width and the view height: everything, like before.
      if (_measuredWidth <= 0f || _list.ViewHeight <= 0f) return;

      float total = 0f;
      foreach (var s in _shown) total += s.Height;
      float top = Mathf.Clamp(_list.ScrollY, 0f, Mathf.Max(0f, total - _list.ViewHeight)) - Overscan;
      float bottom = top + _list.ViewHeight + 2f * Overscan;

      float y = 0f;
      int i = 0;
      for (; i < _shown.Count && y + _shown[i].Height < top; i++) y += _shown[i].Height;
      _from = i;
      _gapAbove = y;
      for (; i < _shown.Count && y <= bottom; i++) y += _shown[i].Height;
      _to = i;
      _gapBelow = total - y;
    }

    /// <summary>Enter, Up/Down, Tab and Esc in the input box. Runs before the box sees the key.</summary>
    private void HandleKeys()
    {
      Event e = Event.current;
      if (e.type != EventType.KeyDown || GUI.GetNameOfFocusedControl() != InputControlName) return;

      // Tab and Enter also come as character events; eat those so they don't reach the box.
      if (e.character == '\t' || e.character == '\n') { e.Use(); return; }

      UpdateHints();
      switch (e.keyCode)
      {
        case KeyCode.Return:
        case KeyCode.KeypadEnter:
          if (_picked >= 0) TakeHint(); else Submit(_input);
          e.Use();
          break;
        case KeyCode.UpArrow:
          if (_typed) { Pick(-1); e.Use(); break; }
          if (_history.Count == 0) break;
          _historyIndex = _historyIndex < 0 ? _history.Count - 1 : Math.Max(0, _historyIndex - 1);
          SetInput(_history[_historyIndex]);
          e.Use();
          break;
        case KeyCode.DownArrow:
          if (_typed) { Pick(1); e.Use(); break; }
          if (_historyIndex < 0) break;
          _historyIndex++;
          if (_historyIndex >= _history.Count) { _historyIndex = -1; SetInput(""); }
          else SetInput(_history[_historyIndex]);
          e.Use();
          break;
        case KeyCode.Tab:
          TakeHint();
          e.Use();
          break;
        case KeyCode.Escape:
          Unfocus();
          e.Use();
          break;
      }
    }

    private void Submit(string text)
    {
      text = (text ?? "").Trim();
      SetInput("");
      _historyIndex = -1;
      if (text.Length == 0) return;
      if (_history.Count == 0 || _history[_history.Count - 1] != text) _history.Add(text);
      if (_history.Count > 50) _history.RemoveAt(0);

      Commands.Execute(text, Add);
    }

    /// <summary>Puts the picked row in the box, or without one what Tab can fill in.</summary>
    private void TakeHint()
    {
      SetInput(_picked >= 0 ? _hintLines[_picked] : _filled);
      _typed = HasText(_input);
      _historyIndex = -1;
    }

    private void SetInput(string text)
    {
      _input = text;
      _typed = false;
      _cursorToEnd = true;
    }

    private static void Unfocus()
    {
      GUI.FocusControl(null);
      GUIUtility.keyboardControl = 0;
    }

    private string AllText()
    {
      lock (LinesLock)
        return string.Join("\n", _lines.Select(l => (l.Kind == Commands.LogKind.Input ? "> " : "") + l.Text + (l.Repeat > 1 ? $"  (x{l.Repeat})" : "")));
    }

    /// <summary>One label style per kind of line. No rich text, so log messages show exactly as written.</summary>
    private void EnsureStyles(bool dark)
    {
      if (_stylesFor == GUI.skin && _styles.Count > 0) return;
      _stylesFor = GUI.skin;
      _styles.Clear();

      GUIStyle Make(Color color, FontStyle font)
      {
        var s = new GUIStyle(GUI.skin.label) { richText = false, wordWrap = true, fontStyle = font, margin = new RectOffset(2, 2, 0, 0) };
        s.padding = new RectOffset(2, 2, 1, 1);
        s.normal.textColor = s.hover.textColor = s.active.textColor = color;
        return s;
      }

      _ghostStyle = new GUIStyle(GUI.skin.textField);
      _ghostStyle.normal.background = null;
      _ghostStyle.padding.left = _ghostStyle.padding.right = 0;
      _ghostStyle.normal.textColor = new Color(0.5f, 0.5f, 0.5f, 0.8f);

      // Darker colours on the cream game skin, lighter ones on the dark skins.
      _styles[Commands.LogKind.Info] = Make(dark ? new Color(0.85f, 0.85f, 0.85f) : new Color(0.25f, 0.24f, 0.2f), FontStyle.Normal);
      _styles[Commands.LogKind.Warning] = Make(dark ? new Color(1f, 0.8f, 0.35f) : new Color(0.62f, 0.4f, 0f), FontStyle.Bold);
      _styles[Commands.LogKind.Error] = Make(dark ? new Color(1f, 0.45f, 0.4f) : new Color(0.75f, 0.12f, 0.08f), FontStyle.Bold);
      _styles[Commands.LogKind.Command] = Make(dark ? new Color(0.55f, 0.85f, 1f) : new Color(0.1f, 0.33f, 0.55f), FontStyle.Bold);
      _styles[Commands.LogKind.Input] = Make(dark ? Color.white : new Color(0.11f, 0.11f, 0.11f), FontStyle.Bold);
    }
  }
}
