using System;
using System.Collections.Generic;
using System.Linq;
using TinyLib.Internal;
using TinyLib.UI;
using UnityEngine;

namespace TinyLib
{
  /// <summary>
  /// Small messages between the same mod in every player's game, when a multiplayer mod is installed
  /// (TinyMultiplayer fills in <see cref="Provider"/>). Without one, or outside a session,
  /// <see cref="InSession"/> is false and <see cref="Send"/> does nothing, so mods can use this freely.
  /// Messages go to every other player, never back to the sender. Keep them small and few: channel
  /// names up to 32 characters, up to 1 KB each, about 30 a second per player; bigger or faster ones are dropped.
  /// Handlers run on the main thread.
  /// </summary>
  public static class ModNet
  {
    /// <summary>What a multiplayer mod gives ModNet. Only one at a time.</summary>
    public interface IProvider
    {
      bool InSession { get; }
      /// <summary>The local player's id; the host is 0.</summary>
      byte LocalId { get; }
      /// <summary>Everyone else in the session.</summary>
      IEnumerable<byte> OtherPlayers { get; }
      string NameOf(byte id);
      Color ColorOf(byte id);
      void Send(string channel, byte[] data);
    }

    private static readonly Dictionary<string, Action<byte, byte[]>> Listeners = new Dictionary<string, Action<byte, byte[]>>();
    private static readonly HashSet<string> BrokenChannels = new HashSet<string>();

    /// <summary>Set by the multiplayer mod when it loads.</summary>
    public static IProvider Provider { get; set; }

    public static bool InSession => Provider != null && Provider.InSession;
    /// <summary>The local player's id (the host is 0); 0 outside a session.</summary>
    public static byte LocalId => InSession ? Provider.LocalId : (byte)0;
    /// <summary>In a session and not the host: playing a copy of someone else's farm.</summary>
    public static bool IsJoiner => InSession && Provider.LocalId != 0;
    public static IEnumerable<byte> OtherPlayers => InSession ? Provider.OtherPlayers : Enumerable.Empty<byte>();
    public static string NameOf(byte id) => Provider?.NameOf(id) ?? "Player " + id;
    public static Color ColorOf(byte id) => Provider?.ColorOf(id) ?? Color.white;

    /// <summary>Sends to every other player on this channel (nothing outside a session).</summary>
    public static void Send(string channel, byte[] data)
    {
      if (InSession) Provider.Send(channel, data);
    }

    /// <summary>Calls <paramref name="onData"/>(from player id, bytes) for each message on the channel. One listener per channel.</summary>
    public static void Listen(string channel, Action<byte, byte[]> onData) => Listeners[channel] = onData;

    /// <summary>For the provider: hands a received message to its channel's listener. Unknown channels are ignored.</summary>
    public static void Deliver(byte from, string channel, byte[] data)
    {
      if (!Listeners.TryGetValue(channel, out var onData)) return;
      try { onData(from, data); }
      catch (Exception e)
      {
        // Warn once per channel; data from other players can be anything.
        if (BrokenChannels.Add(channel)) Diag.Warning($"ModNet: the '{channel}' listener failed: {Commands.Describe(e)}");
      }
    }
  }
}
