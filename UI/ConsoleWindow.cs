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
  /// history, Tab completes command names, Esc leaves the box.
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

      List<Line> lines;
      lock (LinesLock) lines = new List<Line>(_lines);

      _list.Begin();
      foreach (var line in lines)
      {
        if (!_showLogs && line.Kind != Commands.LogKind.Command && line.Kind != Commands.LogKind.Input) continue;
        string text = line.Repeat > 1 ? $"{line.Text}  (x{line.Repeat})" : line.Text;
        GUILayout.Label(line.Kind == Commands.LogKind.Input ? "> " + text : text, _styles[line.Kind]);
      }
      _list.End();

      GUILayout.BeginHorizontal();
      GUI.SetNextControlName(InputControlName);
      _input = GUILayout.TextField(_input ?? "");
      if (_slashFixFrames > 0)
      {
        _slashFixFrames--;
        if (_input.StartsWith("//")) _input = _input.Substring(1);
      }
      if (GUILayout.Button("Send", GUILayout.ExpandWidth(false)))
        Submit(_input);
      GUILayout.EndHorizontal();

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

    /// <summary>Enter, Up/Down, Tab and Esc in the input box. Runs before the box sees the key.</summary>
    private void HandleKeys()
    {
      Event e = Event.current;
      if (e.type != EventType.KeyDown || GUI.GetNameOfFocusedControl() != InputControlName) return;

      // Tab and Enter also come as character events; eat those so they don't reach the box.
      if (e.character == '\t' || e.character == '\n') { e.Use(); return; }

      switch (e.keyCode)
      {
        case KeyCode.Return:
        case KeyCode.KeypadEnter:
          Submit(_input);
          e.Use();
          break;
        case KeyCode.UpArrow:
          if (_history.Count == 0) break;
          _historyIndex = _historyIndex < 0 ? _history.Count - 1 : Math.Max(0, _historyIndex - 1);
          SetInput(_history[_historyIndex]);
          e.Use();
          break;
        case KeyCode.DownArrow:
          if (_historyIndex < 0) break;
          _historyIndex++;
          if (_historyIndex >= _history.Count) { _historyIndex = -1; SetInput(""); }
          else SetInput(_history[_historyIndex]);
          e.Use();
          break;
        case KeyCode.Tab:
          Complete();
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

    /// <summary>Tab: completes the command name, or lists the options when several fit.</summary>
    private void Complete()
    {
      if (!_input.StartsWith("/") || _input.Contains(" ")) return;
      List<string> options = Commands.Complete(_input);
      if (options.Count == 0) return;
      if (options.Count == 1)
      {
        SetInput("/" + options[0] + " ");
        return;
      }
      string common = options.Aggregate((a, b) =>
      {
        int i = 0;
        while (i < a.Length && i < b.Length && char.ToLowerInvariant(a[i]) == char.ToLowerInvariant(b[i])) i++;
        return a.Substring(0, i);
      });
      if (common.Length > _input.Length - 1) SetInput("/" + common);
      Add(string.Join("   ", options.Select(o => "/" + o)), Commands.LogKind.Command);
    }

    private void SetInput(string text)
    {
      _input = text;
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

      // Darker colours on the cream game skin, lighter ones on the dark skins.
      _styles[Commands.LogKind.Info] = Make(dark ? new Color(0.85f, 0.85f, 0.85f) : new Color(0.25f, 0.24f, 0.2f), FontStyle.Normal);
      _styles[Commands.LogKind.Warning] = Make(dark ? new Color(1f, 0.8f, 0.35f) : new Color(0.62f, 0.4f, 0f), FontStyle.Bold);
      _styles[Commands.LogKind.Error] = Make(dark ? new Color(1f, 0.45f, 0.4f) : new Color(0.75f, 0.12f, 0.08f), FontStyle.Bold);
      _styles[Commands.LogKind.Command] = Make(dark ? new Color(0.55f, 0.85f, 1f) : new Color(0.1f, 0.33f, 0.55f), FontStyle.Bold);
      _styles[Commands.LogKind.Input] = Make(dark ? Color.white : new Color(0.11f, 0.11f, 0.11f), FontStyle.Bold);
    }
  }
}
