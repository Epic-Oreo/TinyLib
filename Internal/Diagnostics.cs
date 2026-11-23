using System;
using System.Collections.Generic;
using MelonLoader;

namespace TinyLib.Internal
{
  /// <summary>
  /// TinyLib's log. Warnings and errors are also kept so DevTools.Report() can list them
  /// (the menu shows them in game, no need to dig through Latest.log).
  /// </summary>
  internal static class Diag
  {
    internal enum Level { Info, Warning, Error }

    internal struct Entry
    {
      public Level Level;
      public string Message;
      public DateTime Time;
    }

    private static readonly MelonLogger.Instance Log = new MelonLogger.Instance("TinyLib");
    private static readonly List<Entry> _entries = new List<Entry>();
    private const int MaxEntries = 500;

    internal static IReadOnlyList<Entry> Entries => _entries;

    internal static void Msg(string message) => Log.Msg(message);

    internal static void Warning(string message)
    {
      Log.Warning(message);
      Add(Level.Warning, message);
    }

    internal static void Error(string message)
    {
      Log.Error(message);
      Add(Level.Error, message);
    }

    /// <summary>Kept for the report only, not logged (e.g. lint notes that would be noisy in the log).</summary>
    internal static void Note(string message) => Add(Level.Info, message);

    private static void Add(Level level, string message)
    {
      if (_entries.Count >= MaxEntries) _entries.RemoveAt(0);
      _entries.Add(new Entry { Level = level, Message = message, Time = DateTime.Now });
    }
  }
}
