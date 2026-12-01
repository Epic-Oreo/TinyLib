> [!CAUTION]
> **This project uses AI! You can read more about it [HERE](https://github.com/Epic-Oreo/TinyLib/blob/main/AI_DISCLOSURE.md)**
<div align="center">

# 🌱 TinyLib

**The modding library for _Tiny Terraces_.**
Add items, plants, trees and recipes, rebalance the game's own content, and plug into a shared in-game menu and console, without patching the game yourself.

![Game](https://img.shields.io/badge/game-Tiny%20Terraces-6aa84f?style=for-the-badge)
![MelonLoader](https://img.shields.io/badge/MelonLoader-0.7.3-c27c4e?style=for-the-badge)
![Unity](https://img.shields.io/badge/Unity-6000.3.8%20Mono-222222?style=for-the-badge&logo=unity)
![.NET](https://img.shields.io/badge/.NET%20Framework-4.8-512bd4?style=for-the-badge&logo=dotnet)
![Version](https://img.shields.io/badge/version-0.1.0-e6b85c?style=for-the-badge)

[TinyMultiplayer](https://github.com/Epic-Oreo/TinyMultiplayer) · [TinyWander](https://github.com/Epic-Oreo/TinyWander) · [TinyUtility](https://github.com/Epic-Oreo/TinyUtility) · [TinyT.ExampleContent](https://github.com/Epic-Oreo/TinyT.ExampleContent)

</div>

---

## ✨ Features

| | |
|---|---|
| 🍓 **Custom content** | Items, plants and trees (producers included) and crafting recipes for the cooking pot, keg, oven, fermentation rock and windmill. |
| ⚖️ **Change the game's content** | `ModifyItem` / `ModifyPlant` to rebalance the game's own items and plants. |
| 📦 **JSON content packs** | Drop a `pack.json` and some PNGs into `UserData/TinyLib/Packs/<name>/`. No C# needed. |
| 🎨 **Dev tools** | Live texture reload from disk, a sprite lint that catches soft edges and odd canvas sizes, and `/report`. |
| 🖥️ **In-game menu & console** | Windows, menu and settings sections, and `/commands` that every mod can extend (`TinyLib.UI`). |
| ⌨️ **Rebindable controls** | `Controls.Register(...)` gives each mod keys the player can change in Settings → Controls, in `Controls.cfg`, or with `/controls`. |
| 🌐 **Mod-to-mod networking** | `ModNet` sends small messages to the same mod in the other players' games. A multiplayer mod such as TinyMultiplayer carries them; without one it does nothing. [Docs](docs/multiplayer.md) |
| 🏷️ **Version display** | `VersionDisplay.Add("MyMod", "1.2.0")` adds your mod to the version list in the main menu. [Docs](docs/ui.md#version-display) |

## 🚀 Quick start

Put `TinyLib.dll` in the game's `Mods` folder, reference it from your mod (see [Getting started](docs/getting-started.md)), and register everything in `OnInitializeMelon`:

```csharp
public override void OnInitializeMelon()
{
  var pack = Content.CreatePack("MyMod");

  pack.AddItem(new CustomItemDefinition
  {
    Id = "Pebble", DisplayName = "Pebble", Description = "A smooth little stone.",
    Texture = pack.EmbeddedTexture("Assets/pebble.png"), Value = 3,
  });
  pack.AddRecipe(SpecialBuildingType.Windmill, "Pebble", "Wheat");
  pack.ModifyItem("Wheat", item => item.value = 20);

  Commands.Register(new Commands.Command
  {
    Name = "hello", Description = "Says hello.",
    Run = ctx => ctx.Reply("Hello from MyMod!"),
  });
}
```

Load a farm, press `` ` `` and run `/report` to see what was built and any warnings.

## 📦 No-code JSON packs

```jsonc
// UserData/TinyLib/Packs/MyPack/pack.json
{
  "items":   [ { "id": "Pebble", "name": "Pebble", "texture": "pebble.png", "value": 3 } ],
  "recipes": [ { "output": "Pebble", "ingredients": ["Wheat"], "station": "Windmill", "time": 20 } ],
  "modifyItems": [ { "item": "Wheat", "set": { "value": 20 } } ]
}
```

Plants, trees and producers work too. See [JSON packs](docs/json-packs.md).

## ⌨️ Default keys

| Key | Does |
|:---:|---|
| `-` | Show or hide the menu |
| `` ` `` | Open the console |
| `/` | Open the console with `/` already typed |

All of them can be rebound.

## 📚 Docs

| Page | What's in it |
|---|---|
| [Getting started](docs/getting-started.md) | Project setup and your first item |
| [Content](docs/content.md) | Packs, ids, items, plants and trees, producers, recipes, prices |
| [Changing game content](docs/modifying-game-content.md) | `ModifyItem` / `ModifyPlant` |
| [JSON packs](docs/json-packs.md) | Content from a `pack.json`, no C# |
| [Textures](docs/textures.md) | Sprite sizes, live reload, the sprite lint |
| [Menu, windows and commands](docs/ui.md) | Windows, menu sections, settings, `/commands`, controls, version display |
| [Mod-to-mod messages](docs/multiplayer.md) | `ModNet`: keeping your mod in sync between players |
| [Gotchas](docs/gotchas.md) | Stripped libraries, crashes, logs: read before you go far |

## 🔨 Building

```sh
msbuild TinyLib.csproj
```

Game paths live in `TinyT.Shared.props`. Override them with `-p:GameDir=...`. Each build copies `TinyLib.dll` into the game's `Mods` folder; pass `-p:CopyToGameMods=false` to skip that.

## 🧩 Related

- **[TinyUtility](https://github.com/Epic-Oreo/TinyUtility)**: cheats and debug tools built on TinyLib's menu.
- **[TinyT.ExampleContent](https://github.com/Epic-Oreo/TinyT.ExampleContent)**: an example content mod (Glowberry and a Maple tree).

<div align="center">
<sub>Made for Tiny Terraces by VuVuu. TinyLib is a fan-made mod and isn't affiliated with the developer.</sub>
</div>
