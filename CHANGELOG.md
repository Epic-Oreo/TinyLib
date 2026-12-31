# Changelog

## 0.2.0 - 2026-12-31

### For players
- **Guide Book**: pages explaining each mod, opened from the title screen, the Esc pause menu or the TinyT menu. It also lists every crop, modded ones included, with prices, times and yields.
- **Mods list**: a "Mods" button on the title screen and in Settings shows every loaded mod and what it adds.
- **Console**: a popup shows a command's usage and suggestions while you type, and Tab completes arguments as well as names. Up/Down pick a suggestion once something is typed, and go through history otherwise.
- The console is faster with a long log.
- New setting: only one building menu open at a time.
- Escape leaves any of TinyLib's text boxes.
- Fixed beehives keeping their range outline on screen after the mouse had left.

### For mod makers
- **Machines** (`AddMachine`): copies of the game's crafting buildings with their own recipes, picture, price, size and menu, or your own behaviour with `CustomMachineClass`. The copying kind also works in `pack.json`.
- **Animals** (`AddAnimal`): based on the chicken, duck or quail.
- **Hats**: give an item a `HatTexture` and workers can wear it.
- **Shop and goals**: `AddToShop` and `UnlockAtGoal`, or `shop` and `goalUnlocks` in `pack.json`.
- **Recipes**: several outputs per craft and bonus items with a chance (`OutputCount`, `ExtraOutputs`).
- **Prices**: `ValueFromItem` prices an item from another one.
- **`GameTab`** adds a tab to the game's own side menu, and **`FarmData`** saves your mod's values per farm.
- **`TinyUI.AddGuidePage`** adds pages to the Guide Book.
- **Commands**: `Usage` now drives Tab completion, so write values as `<name>`. `Commands.RegisterType` adds your own kinds of value. See [the docs](docs/ui.md).
- `TextureSources.FromItemIcon`, `Overlay` and `Tint`, and blank [art templates](docs/templates/README.md).
- `/report` lists machines and the farm's goals.
- `Content.ContentIds` lists all custom content.
- `pack.json` keys work in any case, as the docs said.
- Errors are logged without their stack trace, which could crash the game.

## 0.1.0 - 2026-12-01

First release.
