# Gotchas

Things about Tiny Terraces that will bite you, each found the hard way.

## Stripped libraries

Unity stripped everything the game doesn't use from its DLLs, and the game's copies are the ones
loaded at runtime, even where MelonLoader ships a full copy of the same version. Your code compiles
against the full one and then fails in game with **"Method not found"**, `TypeLoadException` or
`BadImageFormatException`.

Known missing pieces:

| Missing | Use instead |
|---|---|
| `ImageConversion.LoadImage` / `EncodeToPNG` | TinyLib's PNG decoder (`TextureSources.FromPng`, `EmbeddedTexture`) |
| `ColorUtility` | `TextureSources.Hex` |
| `UnityEngine.SystemClock` (used by IMGUI scrollbars and sliders) | `ScrollList` |
| `GUI.DrawTexture` / `DrawTextureWithTexCoords` (their `Internal_DrawTextureArguments` is gone) | A `GUIStyle` with the texture as `normal.background`, drawn with `style.Draw(rect, false, false, false, false)` and tinted by `GUI.color` |
| `Newtonsoft.Json.Linq.JsonLoadSettings` constructor (the game ships its own trimmed `Newtonsoft.Json.dll`) | `JObject.Parse(text, null)` |

Before relying on a Unity or .NET API you haven't used in this game before, check it exists in the
game's own DLL in `Tiny Terraces_Data/Managed` (e.g. `monodis --method <dll> | grep Name`).

## IMGUI scrollbars and sliders

`GUILayout.BeginScrollView(pos)`, `GUI.VerticalScrollbar` and the sliders throw a
`TypeLoadException` every frame (the stripped `SystemClock` above). The window stops drawing at
that point, so a list just comes out empty. Use `ScrollList`, which skips Unity's scrollbar and draws
its own.

## Don't log exceptions in full

`ex.ToString()`, `$"{ex}"`, `"..." + ex` and `ex.StackTrace` build a stack trace, and for some
exceptions (a `BadImageFormatException` from a stripped method) that **crashes the game** under
Wine. Log the type and message instead:

```csharp
catch (Exception ex)
{
  LoggerInstance.Error("Thing failed: " + Commands.Describe(ex));   // "Type: message <- inner..."
}
```

To find calls like these before they fail in game, TinyMultiplayer's `Tools/check-stripped.sh path/to/MyMod.dll`
checks a built DLL against the game's own libraries.

## Don't rebuild while the game runs

Under CrossOver/Wine (Mac, Linux), nothing stops a build from overwriting a mod DLL the game has
loaded. The running mod then breaks: every method that hasn't run yet fails with
**"BadImageFormatException: Method has zero rva"**. The TinyT repos' `TinyT.Shared.props` refuses
to copy into `Mods` while the game runs; quit the game and build again. If you see that error anyway,
restart the game before debugging. (On Windows the game locks the DLL, so the copy fails instead.)

## Where errors go

- MelonLoader's log: `<game>/MelonLoader/Latest.log` (and the in-game console).
- **Unity's own errors only go to `Player.log`**:
  `%USERPROFILE%/AppData/LocalLow/VuVuu/Tiny Terraces/Player.log` (under CrossOver:
  `drive_c/users/crossover/AppData/LocalLow/...` in the bottle). The console also shows Unity
  errors since it was added, but check `Player.log` when something fails silently.
- Native crashes: the game's crash handler writes to
  `AppData/Local/Temp/VuVuu/Tiny Terraces/Crashes`, sometimes empty.

## The game's cursor

The game hides the system cursor and draws its own as a UI image, which IMGUI windows cover.
TinyLib swaps in a software copy of the game's arrow while the mouse is over its windows. If you
draw IMGUI outside a `TinyWindow`, the cursor will disappear over it.

## Timing

- TinyLib builds content on the game's first `Resources.LoadAll("Items")`, when a farm starts.
  `Content.FindItem` returns null before that (`Content.IsBuilt`).
- `Manager.instance` is null outside a farm (main menu). Check it in commands and buttons.
- Crafting buildings cache their recipe lists on first use, after TinyLib has added its recipes.
  Recipes added at runtime later won't show until a restart.

## Saves

- Custom content is saved by name ([Content: ids](content.md#pack-ids-and-save-names)). Renaming a
  pack or an `Id` removes it from existing saves; the game drops unknown plants without breaking
  the save.
- `ModifyItem` / `ModifyPlant` changes are never saved; they're reapplied each start.
