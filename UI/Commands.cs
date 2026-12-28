using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace TinyLib
{
  /// <summary>
  /// Chat-style commands for the console (TinyLib.UI.ConsoleWindow). Everything typed starting with
  /// "/" is a command: "/help", "/report". TinyLib has the basic ones (help, clear, style, reload,
  /// report); other mods add theirs with <see cref="Register"/>, e.g. TinyUtility's /give and /gold.
  /// <code>
  /// Commands.Register(new Commands.Command
  /// {
  ///   Name = "hello", Usage = "[name]", Description = "Says hello.",
  ///   Run = ctx => ctx.Reply("Hello " + (ctx.Arg(0) ?? "farmer")),
  /// });
  /// </code>
  /// </summary>
  public static class Commands
  {
    public sealed class Command
    {
      public string Name;
      public string[] Aliases = new string[0];
      /// <summary>Arguments shown in /help, e.g. "&lt;item&gt; [amount]".</summary>
      public string Usage = "";
      public string Description = "";
      /// <summary>
      /// Optional, for Tab: everything that can follow the name, e.g. "on", "off" or "reset Wheat Flour".
      /// Each is the whole argument text (spaces allowed); the console keeps those starting with what's typed.
      /// </summary>
      public Func<IEnumerable<string>> Suggest;
      public Action<CommandContext> Run;
    }

    /// <summary>What a command gets: its arguments, and where to write its answer.</summary>
    public sealed class CommandContext
    {
      public string Name;
      /// <summary>Arguments split on spaces; "quoted text" stays one argument.</summary>
      public string[] Args;
      /// <summary>Everything after the command name, as typed.</summary>
      public string Rest;
      internal Action<string, LogKind> Output;

      public void Reply(string text) => Output(text, LogKind.Command);
      public void Error(string text) => Output(text, LogKind.Error);
      public string Arg(int i) => i < Args.Length ? Args[i] : null;
    }

    public enum LogKind { Info, Warning, Error, Command, Input }

    private static readonly Dictionary<string, Command> _byName = new Dictionary<string, Command>(StringComparer.OrdinalIgnoreCase);
    private static readonly List<Command> _all = new List<Command>();

    public static IReadOnlyList<Command> All => _all;

    /// <summary>Adds a command. Names and aliases are without the "/". A later one with the same name replaces the old.</summary>
    public static void Register(Command command)
    {
      if (command == null || string.IsNullOrEmpty(command.Name) || command.Run == null)
        throw new ArgumentException("A command needs a Name and Run.");
      Command old = _all.Find(c => c.Name.Equals(command.Name, StringComparison.OrdinalIgnoreCase));
      if (old != null)
      {
        _all.Remove(old);
        foreach (string name in NamesOf(old)) // the replaced command's aliases must not keep running it
          if (_byName.TryGetValue(name, out var owner) && owner == old) _byName.Remove(name);
      }
      _all.Add(command);
      _all.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
      foreach (string name in NamesOf(command))
      {
        if (_byName.TryGetValue(name, out var other) && other != command)
          MelonLoader.MelonLogger.Warning($"[TinyLib] /{name} belonged to /{other.Name}; it now runs /{command.Name}.");
        _byName[name] = command;
      }
    }

    private static IEnumerable<string> NamesOf(Command c) => new[] { c.Name }.Concat(c.Aliases ?? new string[0]);

    /// <summary>
    /// Gets typed lines that don't start with "/" (e.g. multiplayer chat). Return true when handled:
    /// the line isn't echoed then, so the handler shows it its own way. Null or false: the usual hint.
    /// </summary>
    public static Func<string, bool> PlainTextHandler;

    /// <summary>Runs one line of input. Text without "/" goes to <see cref="PlainTextHandler"/>, if it takes it.</summary>
    public static void Execute(string line, Action<string, LogKind> output)
    {
      line = (line ?? "").Trim();
      if (line.Length == 0) return;
      if (!line.StartsWith("/") && PlainTextHandler != null && PlainTextHandler(line)) return;
      output(line, LogKind.Input);

      if (!line.StartsWith("/"))
      {
        output("Commands start with /. Type /help for the list.", LogKind.Warning);
        return;
      }

      string body = line.Substring(1).Trim();
      int space = body.IndexOf(' ');
      string name = space < 0 ? body : body.Substring(0, space);
      string rest = space < 0 ? "" : body.Substring(space + 1).Trim();

      if (!_byName.TryGetValue(name, out var command))
      {
        var close = _all.Where(c => c.Name.StartsWith(name, StringComparison.OrdinalIgnoreCase)).Select(c => "/" + c.Name).ToList();
        output($"Unknown command /{name}." + (close.Count > 0 ? " Did you mean " + string.Join(", ", close) + "?" : " Type /help."), LogKind.Error);
        return;
      }

      var ctx = new CommandContext { Name = command.Name, Args = Split(rest), Rest = rest, Output = output };
      try
      {
        command.Run(ctx);
      }
      catch (Exception ex)
      {
        // Never ex.ToString() / "{ex}" here: building the stack trace of a BadImageFormatException
        // crashed the game's Mono under Wine (it happened on /find, 2026-11-23). Type + message is safe.
        string what = Describe(ex);
        output($"/{command.Name} failed: {what}", LogKind.Error);
        MelonLoader.MelonLogger.Error($"Command /{command.Name} failed: {what}");
      }
    }

    /// <summary>An exception as "Type: message (inner: ...)", without touching its stack trace.</summary>
    public static string Describe(Exception ex)
    {
      var sb = new StringBuilder();
      for (int depth = 0; ex != null && depth < 4; ex = ex.InnerException, depth++)
      {
        if (depth > 0) sb.Append(" <- ");
        sb.Append(ex.GetType().Name).Append(": ").Append(ex.Message);
      }
      return sb.ToString();
    }

    /// <summary>
    /// The first <paramref name="max"/> lines, each on a new indented line, plus "...and N more".
    /// For command replies. Plain loop, no LINQ.
    /// </summary>
    public static string ListLines(List<string> lines, int max)
    {
      var sb = new StringBuilder();
      for (int i = 0; i < lines.Count && i < max; i++)
        sb.Append("\n  ").Append(lines[i]);
      if (lines.Count > max) sb.Append($"\n  ...and {lines.Count - max} more");
      return sb.ToString();
    }

    /// <summary>
    /// What the typed line can become, without the "/", for Tab completion: command names, or after a
    /// space the name with each of its <see cref="Command.Suggest"/> texts that fits.
    /// </summary>
    public static List<string> Complete(string partial)
    {
      partial = (partial ?? "").TrimStart('/');
      int space = partial.IndexOf(' ');
      if (space >= 0)
      {
        string name = partial.Substring(0, space), typed = partial.Substring(space).TrimStart();
        if (!_byName.TryGetValue(name, out var command) || command.Suggest == null) return new List<string>();
        try
        {
          return command.Suggest().Where(s => s != null && s.StartsWith(typed, StringComparison.OrdinalIgnoreCase))
                        .Distinct().Select(s => name + " " + s).ToList();
        }
        catch (Exception ex) // a mod's code, called while drawing the console
        {
          MelonLoader.MelonLogger.Error($"Suggestions for /{command.Name} failed: {Describe(ex)}");
          return new List<string>();
        }
      }
      return _all.SelectMany(c => new[] { c.Name }.Concat(c.Aliases))
                 .Where(n => n.StartsWith(partial, StringComparison.OrdinalIgnoreCase))
                 .OrderBy(n => n.Length).ThenBy(n => n)
                 .ToList();
    }

    /// <summary>The line after Tab: as much as is certain, plus a space when only one thing fits.</summary>
    public static string Fill(string line)
    {
      if (line == null || !line.StartsWith("/")) return line ?? "";
      List<string> options = Complete(line);
      if (options.Count == 0) return line;
      if (options.Count == 1) return "/" + options[0] + " ";
      string common = options.Aggregate((a, b) =>
      {
        int i = 0;
        while (i < a.Length && i < b.Length && char.ToLowerInvariant(a[i]) == char.ToLowerInvariant(b[i])) i++;
        return a.Substring(0, i);
      });
      return common.Length + 1 > line.Length ? "/" + common : line;
    }

    /// <summary>
    /// The console popup for a line being typed: up to <paramref name="max"/> things that fit, and in
    /// <paramref name="structure"/> the usage and description of its command (null while several could be meant).
    /// </summary>
    public static List<string> Hint(string line, int max, out string structure)
    {
      structure = null;
      var rows = new List<string>();
      if (line == null || !line.StartsWith("/")) return rows;
      List<string> options = Complete(line);
      int space = line.IndexOf(' ');
      string name = space < 0 ? line.Substring(1) : line.Substring(1, space - 1);
      if (space < 0 && options.Count == 1) name = options[0];
      if (_byName.TryGetValue(name, out var command))
        structure = $"/{name} {command.Usage}\n{command.Description}".TrimEnd();

      if (space < 0) // names: each with its usage, except the one explained above them
        options = options.Where(o => !o.Equals(name, StringComparison.OrdinalIgnoreCase)).Select(o => $"{o} {_byName[o].Usage}").ToList();
      foreach (string o in options.Take(max)) rows.Add("/" + o);
      if (options.Count > max) rows.Add($"...and {options.Count - max} more");
      return rows;
    }

    private static string[] Split(string text)
    {
      var args = new List<string>();
      var current = new StringBuilder();
      bool quoted = false, any = false;
      foreach (char c in text)
      {
        if (c == '"') { quoted = !quoted; any = true; continue; }
        if (c == ' ' && !quoted)
        {
          if (any) args.Add(current.ToString());
          current.Clear();
          any = false;
          continue;
        }
        current.Append(c);
        any = true;
      }
      if (any) args.Add(current.ToString());
      return args.ToArray();
    }

    // ============================================================================================
    // Built-in commands
    // ============================================================================================

    static Commands()
    {
      Register(new Command
      {
        Name = "help", Aliases = new[] { "?" }, Usage = "[command]", Description = "Lists commands, or explains one.",
        Suggest = () => _all.Select(c => c.Name),
        Run = ctx =>
        {
          string wanted = ctx.Arg(0)?.TrimStart('/');
          if (wanted != null)
          {
            if (!_byName.TryGetValue(wanted, out var c)) { ctx.Error($"No command /{wanted}."); return; }
            ctx.Reply($"/{c.Name} {c.Usage}\n  {c.Description}" +
                      (c.Aliases.Length > 0 ? "\n  Also: " + string.Join(", ", c.Aliases.Select(a => "/" + a)) : ""));
            return;
          }
          var sb = new StringBuilder("Commands (Tab completes, Up/Down for history):");
          foreach (var c in _all)
            sb.Append($"\n  /{c.Name} {c.Usage}  -  {c.Description}");
          ctx.Reply(sb.ToString());
        },
      });

      Register(new Command
      {
        Name = "style", Usage = "[game | dark | unity]", Description = "Shows or sets the menu style.",
        Suggest = () => Enum.GetNames(typeof(TinyLib.UI.MenuStyle)).Select(s => s.ToLowerInvariant()),
        Run = ctx =>
        {
          string wanted = ctx.Arg(0);
          if (wanted == null) { ctx.Reply($"Menu style is {TinyLib.UI.TinyUI.Style}."); return; }
          foreach (TinyLib.UI.MenuStyle style in Enum.GetValues(typeof(TinyLib.UI.MenuStyle)))
          {
            if (!style.ToString().Equals(wanted, StringComparison.OrdinalIgnoreCase)) continue;
            TinyLib.UI.TinyUI.Style = style;
            ctx.Reply($"Menu style is {style}.");
            return;
          }
          ctx.Error("Use game, dark or unity.");
        },
      });

      Register(new Command
      {
        Name = "reload", Description = "Reloads custom textures from disk.",
        Run = ctx =>
        {
          ctx.Reply($"{DevTools.ReloadTextures()} sprite(s) changed.");
        },
      });

      Register(new Command
      {
        Name = "report", Description = "Prints TinyLib's report: packs, content, sprite lint, warnings and errors.",
        Run = ctx =>
        {
          ctx.Reply(DevTools.Report().TrimEnd());
        },
      });
      Register(new Command
      {
        Name = "controls", Aliases = new[] { "keys" }, Usage = "[reload | reset <mod> <id> | <mod> <id> <key>[,<alt>]]",
        Description = "Lists every mod's controls, re-reads " + Controls.FilePath + ", resets one, or sets one (\"/controls TinyWander Water F\").",
        Suggest = () => new[] { "reload" }.Concat(Controls.List.Select(c => $"{c.Mod} {c.Id}"))
                                          .Concat(Controls.List.Select(c => $"reset {c.Mod} {c.Id}")),
        Run = ctx =>
        {
          string a = ctx.Arg(0);
          if (a == null)
          {
            foreach (var c in Controls.List)
              ctx.Reply($"{c.Mod} {c.Id}: {c.KeysText}   ({c.Name})");
            if (Controls.List.Count == 0) ctx.Reply("No mod has registered controls.");
            return;
          }
          if (a.Equals("reload", StringComparison.OrdinalIgnoreCase))
          {
            int bad = Controls.Reload();
            ctx.Reply(bad == 0 ? "Reloaded " + Controls.FilePath + "." : $"Reloaded; {bad} control(s) have a bad key name and use their defaults (see the log).");
            return;
          }
          bool reset = a.Equals("reset", StringComparison.OrdinalIgnoreCase);
          int at = reset ? 1 : 0;
          Control control = Controls.List.FirstOrDefault(c =>
            c.Mod.Equals(ctx.Arg(at) ?? "", StringComparison.OrdinalIgnoreCase) && c.Id.Equals(ctx.Arg(at + 1) ?? "", StringComparison.OrdinalIgnoreCase));
          if (control == null) { ctx.Error("No such control. /controls lists them as <mod> <id>."); return; }
          if (reset)
          {
            Controls.ResetToDefault(control);
            ctx.Reply($"{control.Mod} {control.Name}: {control.KeysText}");
            return;
          }
          string keys = string.Join(",", ctx.Args.Skip(2));
          if (keys.Length == 0 || !Controls.TryParse(keys, out UnityEngine.KeyCode key, out UnityEngine.KeyCode alt))
          {
            ctx.Error("Give one or two Unity key names, e.g. E, LeftShift, F7, Mouse2, or \"E, Mouse3\".");
            return;
          }
          Controls.Set(control, key, alt);
          ctx.Reply($"{control.Mod} {control.Name}: {control.KeysText}");
        },
      });
    }

  }
}
