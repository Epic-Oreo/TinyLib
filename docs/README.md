# TinyLib developer docs

TinyLib is a MelonLoader library mod for **Tiny Terraces**. It lets other mods add content to the
game and extend an in-game menu and console, without each mod patching the game itself.

| Page | What's in it |
|---|---|
| [Getting started](getting-started.md) | Setting up a mod project that uses TinyLib, and your first item |
| [Content](content.md) | Content packs, ids, items, plants and trees, producers, recipes, machines, shop and goal unlocks, prices, names |
| [Changing game content](modifying-game-content.md) | `ModifyItem` / `ModifyPlant`: rebalancing the game's own items and plants |
| [JSON packs](json-packs.md) | Adding content with a `pack.json` and PNGs, no C# |
| [Textures](textures.md) | Where textures come from, sprite sizes, live reload, the sprite lint |
| [Art templates](templates/README.md) | Blank PNGs at the game's sizes for each kind of art, and the script that makes them |
| [Menu, windows and commands](ui.md) | Adding windows, menu sections, settings, `/commands`, rebindable controls, the version display |
| [Mod-to-mod messages](multiplayer.md) | `ModNet`: syncing your mod between players in a multiplayer game |
| [Gotchas](gotchas.md) | Things about this game that will bite you (stripped libraries, crashes, logs) |

## The two halves

**Content** (namespace `TinyLib`): `Content`, `ContentPack`, `CustomItemDefinition`,
`CustomPlantDefinition`, `CustomRecipeDefinition`, `TextureSources`, `DevTools`.

```csharp
var pack = Content.CreatePack("MyMod");
pack.AddItem(new CustomItemDefinition { Id = "Pebble", DisplayName = "Pebble", Texture = pack.EmbeddedTexture("Assets/pebble.png"), Value = 3 });
pack.AddRecipe(SpecialBuildingType.Windmill, "Pebble", "Wheat");
pack.ModifyItem("Wheat", item => item.value = 20);
```

**UI** (namespace `TinyLib.UI`, plus `TinyLib.Commands`): `TinyUI`, `TinyWindow`, `ScrollList`,
`Commands`, `ConsoleWindow`, `VersionDisplay`, and `TinyLib.Controls` for rebindable keys.

**Multiplayer** (namespace `TinyLib`): `ModNet` sends small messages to your mod in the other players'
games, when a multiplayer mod is installed. See [Mod-to-mod messages](multiplayer.md).

```csharp
TinyUI.AddMenuSection("My Mod", () => { if (GUILayout.Button("Do it")) DoIt(); });
TinyUI.RegisterWindow(new MyWindow());   // class MyWindow : TinyWindow
Commands.Register(new Commands.Command { Name = "hello", Run = ctx => ctx.Reply("Hi!") });
```

## Examples

- [TinyT.ExampleContent](https://github.com/Epic-Oreo/TinyT.ExampleContent): a berry bush drawn in
  code, jam/juice/jelly recipes, and a JSON pack. The hand-drawn maple tree, Sap Evaporator and Sap
  Collector (a machine with its own class) are in TinyExtras (`TinyExtras/Maple/Maple.cs`).
- [TinyUtility](https://github.com/Epic-Oreo/TinyUtility): cheats and debug tools built on the menu:
  a menu section, two windows and a dozen commands.

## Versions

Written for Tiny Terraces 0.93 (Unity 6000.3.8, Mono) and MelonLoader 0.7.3.
