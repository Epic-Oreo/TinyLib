# Mod-to-mod messages (`ModNet`)

In a multiplayer game, each player runs their own copy of your mod. `ModNet` lets those copies send
each other small messages, so your mod can keep its own state in sync across players.

TinyLib doesn't connect players itself. A multiplayer mod such as
[TinyMultiplayer](https://github.com/Epic-Oreo/TinyMultiplayer) carries the messages. Without one
installed, or when no game is being hosted or joined, `ModNet.InSession` is false and `Send` does
nothing. So you can call `ModNet` unconditionally; single player just works.

## Sending and listening

```csharp
using TinyLib;

private const string Channel = "MyMod/wave";   // prefix channels with your mod's name

public override void OnInitializeMelon()
{
  ModNet.Listen(Channel, (from, data) =>
  {
    MelonLogger.Msg($"{ModNet.NameOf(from)} waved {data[0]} times");
  });
}

void Wave(byte times) => ModNet.Send(Channel, new[] { times });
```

- `Send(channel, bytes)` goes to **every other player**, never back to you.
- `Listen(channel, handler)` gets `(from player id, bytes)`. One listener per channel: a second
  `Listen` on the same channel replaces the first. Register in `OnInitializeMelon`.
- Handlers run on the main thread, so they can touch the game directly.
- Messages on a channel nobody listens to are ignored. A listener that throws is logged once
  (per channel) and keeps receiving.

## Who's who

| Member | What |
|---|---|
| `InSession` | In a hosted or joined game. |
| `LocalId` | Your player id. The host is always `0`; `0` outside a session too. |
| `IsJoiner` | In a session and not the host, so you're playing a copy of the host's farm. |
| `OtherPlayers` | Everyone else's ids. |
| `NameOf(id)`, `ColorOf(id)` | A player's name and colour, as the multiplayer mod shows them. |

## Limits

Keep messages small and infrequent; they share the connection with the farm sync.

| Limit | Value |
|---|---|
| Channel name | 32 characters |
| Message size | 1 KB |
| Rate | about 30 messages a second per player |

Anything over a limit is **dropped without an error**. To send a stream of updates (a position,
say), send a few a second and smooth between them on the receiving side.

With TinyMultiplayer, messages are reliable and arrive in order. A guest's message goes to the host
first, which hands it to its own listener and passes it on to the other guests.

## The host decides

In TinyMultiplayer the host's farm is the real one; guests play a copy that follows it. So when a
guest does something that changes the farm, send the host a request and let the host make the
change with the game's own code. The farm sync then shows the result to everyone.

**Check everything that arrives.** Another player's bytes can be anything: wrong length, out of
range, or asking for something their player couldn't do.

```csharp
// Guest: ask the host to water a tile.
if (ModNet.IsJoiner)
{
  var data = new byte[8];
  Buffer.BlockCopy(BitConverter.GetBytes(cell.x), 0, data, 0, 4);
  Buffer.BlockCopy(BitConverter.GetBytes(cell.y), 0, data, 4, 4);
  ModNet.Send("MyMod/water", data);
}
else Manager.instance.WaterTile((Vector2Int)cell);

// Host: do it, after checking the request.
ModNet.Listen("MyMod/water", (from, data) =>
{
  if (ModNet.IsJoiner || data == null || data.Length < 8 || Manager.instance == null) return;
  var cell = new Vector2Int(BitConverter.ToInt32(data, 0), BitConverter.ToInt32(data, 4));
  if (!AllowedFor(from, cell)) return;      // e.g. is it near that player?
  Manager.instance.WaterTile(cell);
});
```

TinyWander's `Watering.cs` and `Chores.cs` are full examples.

## Writing a multiplayer mod

If you're writing the mod that connects players, implement `ModNet.IProvider` and set
`ModNet.Provider` when your mod loads (only one provider at a time). Call
`ModNet.Deliver(from, channel, data)` on the main thread for each message that arrives, and
enforce the limits above on what you send and receive. TinyMultiplayer's `ModNetBridge.cs` is the
reference implementation.
