# TinyLib

A [MelonLoader](https://melonwiki.xyz) library mod for **Tiny Terraces** (Unity 6000.3.8, Mono).

- **Custom content**: items, plants and trees (incl. producers), crafting recipes, changes to the game's own items/plants (`ModifyItem` / `ModifyPlant`), and JSON content packs in `UserData/TinyLib/Packs/<name>/pack.json`.
- **Dev tools**: live texture reload from disk, a sprite lint, and a report (`DevTools`).
- **In-game menu and console** that other mods extend (`TinyLib.UI`):
  - `TinyUI.RegisterWindow(new MyWindow())` (subclass `TinyWindow`), `TinyUI.AddMenuSection(...)`, `TinyUI.AddSettingsSection(...)`
  - `VersionDisplay.Add("MyMod", "1.2.0")`: a "MyMod v 1.2.0" line in the mod-versions box in the main menu's top-left corner (TinyLib shows its own)
  - `Commands.Register(...)` for `/commands` in the console
  - Keys: `-` menu, `` ` `` console, `/` console with "/" typed

## Docs
Developer docs are in [`docs/`](docs/README.md): getting started, content, changing game content,
JSON packs, textures, the menu/console API, and gotchas.

## Building
`msbuild TinyLib.csproj`. Game paths are in `TinyT.Shared.props` (override with `-p:GameDir=...`); builds copy `TinyLib.dll` into the game's `Mods` folder (`-p:CopyToGameMods=false` to skip).

Related: [TinyUtility](https://github.com/Epic-Oreo/TinyUtility) (cheats/debug tools), [TinyT.ExampleContent](https://github.com/Epic-Oreo/TinyT.ExampleContent) (example content mod).
