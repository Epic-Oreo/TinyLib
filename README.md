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
![Version](https://img.shields.io/badge/version-0.2.0-e6b85c?style=for-the-badge)

[TinyMultiplayer](https://github.com/Epic-Oreo/TinyMultiplayer) · [TinyWander](https://github.com/Epic-Oreo/TinyWander) · [TinyUtility](https://github.com/Epic-Oreo/TinyUtility) · [TinyT.ExampleContent](https://github.com/Epic-Oreo/TinyT.ExampleContent)

</div>

---

## ✨ Features

| | |
|---|---|
| 🍓 **Custom content** | Items, plants and trees (producers included), machines, animals, hats, and crafting recipes for the cooking pot, keg, oven, fermentation rock and windmill. |
| ⚖️ **Change the game's content** | `ModifyItem` / `ModifyPlant` to rebalance the game's own items and plants. |
| 📦 **JSON content packs** | Drop a `pack.json` and some PNGs into `UserData/TinyLib/Packs/<name>/`. No C# needed. |
| 🎨 **Dev tools** | Live texture reload from disk, a sprite lint that catches soft edges and odd canvas sizes, and `/report`. |
| 🖥️ **In-game menu & console** | Windows, menu and settings sections, and `/commands` that every mod can extend (`TinyLib.UI`). |
| 📖 **Guide book** | `TinyUI.AddGuidePage(...)` adds pages that explain your mod to players, in the Guide Book (on the title screen, pause menu and TinyLib's menu). It also lists every crop, modded ones included, by itself. [Docs](docs/ui.md#a-guide-book-page) |
| ⌨️ **Rebindable controls** | `Controls.Register(...)` gives each mod keys the player can change in Settings → Controls, in `Controls.cfg`, or with `/controls`. |
| 🌐 **Mod-to-mod networking** | `ModNet` sends small messages to the same mod in the other players' games. A multiplayer mod such as TinyMultiplayer carries them; without one it does nothing. [Docs](docs/multiplayer.md) |
| 🏷️ **Version display** | `VersionDisplay.Add("MyMod", "1.2.0")` adds your mod to the version list in the main menu. [Docs](docs/ui.md#version-display) |

## 📥 Installing

Tiny Terraces ships cut-down versions of some Unity and .NET files. MelonLoader and TinyLib need the full versions, so there are a few steps on top of a normal MelonLoader install. You only do this once.

The game folder below is the one that contains `Tiny Terraces.exe`. In Steam, right-click the game and choose **Manage → Browse local files**.

1. **Install MelonLoader 0.7.3.** Download the installer from [MelonLoader's releases](https://github.com/LavaGang/MelonLoader/releases), choose `Tiny Terraces.exe`, pick version **0.7.3** and click Install. Start the game once so MelonLoader creates its folders, then close it.

2. **Point MelonLoader at its own .NET files.** Open `UserData/Loader.cfg` in the game folder, find these two lines under `[unityengine]` and change them to the following. Use your own game folder path:
   ```toml
   mono_search_path_override = 'C:\Program Files (x86)\Steam\steamapps\common\Tiny Terraces\TinyTerraces\MelonLoader\Dependencies\MonoBleedingEdgePatches'
   mono_bleeding_edge_environment_patches = false
   ```
3. **Add the full Unity GUI files.** The game uses Unity **6000.3.8**. Download these two zips from the [Unity Libs Repository](https://unity.bepinex.dev/):
   - [`libraries/6000.3.8.zip`](https://unity.bepinex.dev/libraries/6000.3.8.zip): take `UnityEngine.IMGUIModule.dll` from it.
   - [`corlibs/6000.3.8.zip`](https://unity.bepinex.dev/corlibs/6000.3.8.zip): take `netstandard.dll` from it.

   In the game's `Tiny Terraces_Data/Managed/` folder, rename the existing `UnityEngine.IMGUIModule.dll` to `UnityEngine.IMGUIModule.dll.stripped-original`. Then copy both DLLs into that folder.

4. **Add the mods.** Put `TinyLib.dll` ([download it from the latest release](https://github.com/Epic-Oreo/TinyLib/releases/latest)) and any mods that use it, such as [TinyMultiplayer](https://github.com/Epic-Oreo/TinyMultiplayer) or [TinyWander](https://github.com/Epic-Oreo/TinyWander), in the game's `Mods` folder.

5. **Start the game.** `MelonLoader/Latest.log` should list the mods as loaded, and pressing `` ` `` in game opens TinyLib's console.

> [!NOTE]
> A Steam update or "Verify integrity of game files" puts the game's cut-down `UnityEngine.IMGUIModule.dll` back. If the mods stop working after that, repeat step 3. If a game update changes the Unity version (it's in `MelonLoader/Latest.log`), use that version in the download links.

**Uninstalling:** delete `version.dll`, `MelonLoader/`, `Mods/`, `UserData/`, `Plugins/`, `UserLibs/` and `Tiny Terraces_Data/Managed/netstandard.dll`. Then rename `UnityEngine.IMGUIModule.dll.stripped-original` back to `UnityEngine.IMGUIModule.dll`, or verify the game files in Steam.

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
- **[TinyT.ExampleContent](https://github.com/Epic-Oreo/TinyT.ExampleContent)**: an example content mod (Glowberry).

<div align="center">
<sub>Made for Tiny Terraces by VuVuu. TinyLib is a fan-made mod and isn't affiliated with the developer.</sub>
</div>
