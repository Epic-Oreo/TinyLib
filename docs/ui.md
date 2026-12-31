# Menu, windows and commands

TinyLib runs an in-game menu and console that every mod shares (namespace `TinyLib.UI`, plus
`TinyLib.Commands`). Your mod adds to it; TinyLib handles the look, the title bars, dragging,
keeping clicks off the game, the cursor, and pausing the game's keys while the player types.

| Key | What |
|---|---|
| `-` | Show / hide the menu |
| `` ` `` | Console on / off |
| `/` | Console, with "/" typed |

The **TinyT** main menu shows mod sections, then a button for each registered window. Its **C**
button opens **Settings** (console, menu style, texture reload, and mod settings); its **x** hides
the menu.

Needs references to `UnityEngine.IMGUIModule` (from the game's `missingLibs`) and
`UnityEngine.TextRenderingModule`.

## A menu section

A block of IMGUI controls in the main menu, drawn with `GUILayout`:

```csharp
TinyUI.AddMenuSection("My Mod", () =>
{
  GUILayout.Label("Hello from my mod");
  if (GUILayout.Button("Do the thing"))
    DoTheThing();
});
```

`order` (default 0) sorts sections; below 1000 they come before the window buttons, 1000 and up
after. A null title draws no header.

Options belong in **Settings** instead:

```csharp
TinyUI.AddSettingsSection("My Mod", () =>
{
  MySettings.ShowHints = GUILayout.Toggle(MySettings.ShowHints, " Show hints");
});
```

## A guide book page

Tell players how your mod works. The **Guide Book** lists every mod's pages. Players open it
from the title screen, the Esc pause menu or the TinyT menu:

```csharp
// In OnInitializeMelon:
TinyUI.AddGuidePage("My Mod", "Growing maples",
  "Plant a sapling and water it.\n\nOnce it is grown, put a tap on it to collect sap.");
```

Add the id or English name of any item as a fourth argument to show its picture on the page:
`"Maple Syrup"`, or your own item's id.

Pages are grouped by mod name, in the order you add them. Text wraps and scrolls, and `\n` starts a new
line. A line in capitals (`HOW TO GROW`, or `KEYS (by default)`) becomes a heading, and `- ` a bullet.

You don't need a page for your crops' numbers: **All crops** in the Guide Book lists every plant that
has a seed, with prices, times and yields, straight from the game's data and your mod's.

## A window

```csharp
using TinyLib.UI;
using UnityEngine;

public sealed class FarmStatsWindow : TinyWindow
{
  private readonly ScrollList _list = new ScrollList();

  public FarmStatsWindow() : base("Farm Stats", new Rect(320, 10, 300, 400)) { }

  protected override void DrawContent()
  {
    if (Manager.instance == null) { GUILayout.Label("Load a farm first."); return; }

    GUILayout.Label($"{Manager.instance.allPlants.Count} plants on the farm", TinyUI.HeaderLabel);
    _list.Begin();
    foreach (var plant in Manager.instance.allPlants)
      if (plant != null) GUILayout.Label(plant.name);
    _list.End();
  }
}

// In OnInitializeMelon:
TinyUI.RegisterWindow(new FarmStatsWindow());
```

That gives a "Farm Stats" button in the main menu, a title bar with a close "x", dragging, and
the current menu style. Options on `TinyWindow`:

| Member | Default | What |
|---|---|---|
| `Title`, `Rect` | | Title bar text; position and size. |
| `Open`, `Toggle()` | closed | Show / hide. `OnOpened()` / `OnClosed()` are called. |
| `FitHeight` | false | Height follows the content (good for button menus). Lists need a fixed height. |
| `ShowInMainMenu` | true | Add an Open/Close button to the main menu. |
| `MenuButtonLabel` | `Title` | That button's text. |
| `MenuOrder` | 0 | Button order (lower first). |
| `StaysWhenMenuHidden` | false | Keep drawing while `-` hides the menu (like the console). |
| `OnCloseClicked()` | closes | What the "x" does. |
| `HasCogButton`, `OnCogClicked()` | off | A "C" button at the top left of the title bar. |

Don't call `GUI.Window` yourself; TinyLib assigns window ids and draws registered windows each
frame. A window that throws while drawing is closed and logged.

### Scrolling

**Don't use `GUILayout.BeginScrollView`**: Unity's scrollbars crash in this game (see
[Gotchas](gotchas.md#imgui-scrollbars-and-sliders)). Use `ScrollList`:

```csharp
private readonly ScrollList _list = new ScrollList();       // FollowEnd = true sticks to the bottom, like a log
...
_list.Begin();
foreach (...) GUILayout.Button(...);
_list.End();
```

It scrolls with the mouse wheel and draws its own scrollbar in the current style. Sliders
(`GUILayout.HorizontalSlider`) crash for the same reason; use buttons or a text field.

### Styles

The player picks the style in Settings: **Game** (built from the game's own UI sprites), **Dark**,
or **Unity**. Use the skin's styles (`GUI.skin.button` etc. are set for you) and these:

- `TinyUI.HeaderLabel`, `TinyUI.SmallLabel` (hints), `TinyUI.CenteredLabel`.
- `TinyUI.IsDarkStyle`: pick light text colours when true (the game style has a cream background).
- Rich text (`<b>`, `<size>`) is only on in the Game style; use the label styles instead.

## Commands

Console commands start with `/`. Register yours in `OnInitializeMelon`:

```csharp
Commands.Register(new Commands.Command
{
  Name = "water",
  Aliases = new[] { "w" },
  Usage = "[all]",
  Description = "Waters the plant under the mouse, or every plant.",
  Run = ctx =>
  {
    if (Manager.instance == null) { ctx.Error("Load a farm first."); return; }
    bool all = ctx.Arg(0) == "all";
    int n = WaterPlants(all);
    ctx.Reply($"Watered {n} plant(s).");
  },
});
```

- `ctx.Args`: the arguments split on spaces (`"quoted text"` stays together); `ctx.Arg(i)` is
  null past the end; `ctx.Rest` is everything after the name as typed.
- `ctx.Reply(text)` / `ctx.Error(text)` write to the console. `Commands.ListLines(lines, max)`
  formats a list with "...and N more".
- `/help` lists every command with its `Usage` and `Description`; Tab completes names.
- While a command is typed, a popup shows its `Usage`, `Description` and what fits, and faded text in the
  box shows what Tab will fill in. Up/Down pick from the popup once something is typed, and Tab or Enter
  takes the picked one; with an empty box (or just "/") they go through history.
- `Usage` is also what Tab and the popup complete from, so write it the same way in every mod:

  | In `Usage` | Means | Tab |
  |---|---|---|
  | `all` | the word itself | completes it |
  | `<item>` | a value of a known type | completes from the type's list |
  | `<amount>` | any other value | nothing to complete |
  | `[ ... ]` | can be left out | |
  | `a \| b` | one or the other | offers both |

  For example `"<item> [<amount>]"` or `"[stop | name <name>]"`. An optional value is `[<amount>]`;
  `[amount]` would be the word "amount".
- TinyLib has the types `item`, `command` and `control` (`<mod> <id>`); TinyUtility adds `plant`, `guy` and
  `guytype`. Add your own, for every mod to use:
  `Commands.RegisterType("charter", () => Charters.Select(c => c.Id));`. The list is asked for on every key
  typed, so keep it quick.
- Values can contain spaces (`/give Wheat Flour 5`) and are filled in without quotes, so such a value can be
  more than one of `ctx.Args`.
- Registering a name that exists replaces the old command.
- An exception in `Run` is caught and shown as `Type: message`.
- Lines typed without `/` go to `Commands.PlainTextHandler` (one handler, e.g. multiplayer chat). Return
  true to take the line (it isn't echoed); false or no handler shows the "Commands start with /" hint.

TinyLib's own commands: `/help`, `/clear`, `/style`, `/reload`, `/report`.

## The console and logging

The console shows every mod's MelonLoader log lines and Unity's errors, so `LoggerInstance.Msg(...)`
in your mod appears there. To write a line directly (from any thread):

```csharp
ConsoleWindow.Add("Something happened", Commands.LogKind.Warning);
```

`TinyUI.Console` is the window (`Open`, `Run("/command")`, `OpenForCommand()`).

## Controls (hotkeys)

Register each key your mod uses with `TinyLib.Controls`, so players can change it. Every control shows up in
**Settings → Controls** (the cog on the main menu), grouped by mod. Click a key button, then press the new
key: Esc cancels, Backspace clears. A control has a key and an optional second key, and **Reset** puts
both back to your defaults. A line under a control warns when another control uses the same key.

```csharp
private static Control _boost;

public override void OnInitializeMelon()
{
  // mod, id (stable: it's the name in the file), name players see, default key, optional second key
  _boost = Controls.Register("MyMod", "Boost", "Boost", KeyCode.F9, KeyCode.Mouse3,
    description: "Hold to go faster.");
}

public override void OnUpdate()
{
  if (_boost.Pressed) StartBoost();   // went down this frame
  if (_boost.Held) KeepBoosting();    // is down
  if (_boost.Released) StopBoost();   // came up this frame
}
```

`Pressed`, `Held` and `Released` are false while the player types in a menu text box or is choosing a key in
Settings, so you don't need your own `TinyUI.IsTyping` check. To show a key in your UI, use `control.KeysText`
("W / Up Arrow") or `Controls.KeyName(control.Key)`.

**The file:** `UserData/TinyLib/Controls.cfg` (MelonLoader preferences, TOML), written when the controls are
registered and whenever one changes, with one line per control:

```toml
[TinyLib_Controls]
TinyWander_Water = "E"
TinyWander_WalkUp = "W, UpArrow"
```

Values are Unity `KeyCode` names (any case), one or two separated by a comma; `""` or `"None"` means no
key. A name that isn't a key is warned about in the log, and that control uses its defaults. After editing
the file with the game running, type `/controls reload`.

**Console:** `/controls` lists every control as `<mod> <id>: keys`; `/controls <mod> <id> <key[,alt]>`
sets one (`/controls TinyWander Water K`); `/controls reset <mod> <id>`; `/controls reload`.

The left and right mouse buttons can't be chosen in Settings (they click the menu and work the farm); other
mouse buttons (`Mouse2`, `Mouse3`...) can. While a text box has focus, TinyLib also pauses the game's own keys
and camera (through the game's `Manager.disableFromSearch`, the flag its own search bar uses). TinyLib's own
controls default to `-` (menu), `` ` `` (console) and `/` (command).

**Pick keys the game doesn't use.** Besides Esc, Enter, F11 (fullscreen) and WASD/arrows (camera), the game
has its own rebindable hotkeys. Their defaults:

| Keys | Game action |
|---|---|
| `I` `L` `M` `P` `B` `X` `V` `G` `H` | inventory, little guy, shop, planting method, build, destroy, sort visibility, progress goal, hide HUD |
| `Tab` `E` `Q` `1` `2` `3` | highlight guys, next / previous seed, quick sort 0-2 |
| `Left Ctrl` `F` `C` `Z` `J` `R` | adjust mode, animal, sickle, axe, journal, recipe |

Free letters: `K` `N` `O` `T` `U` `Y`, plus `Space`, F-keys other than F11, and the numpad. With
[TinyUtility](https://github.com/Epic-Oreo/TinyUtility), `/gamekeys` lists the game's hotkeys as the player
has them bound, and marks any that share a key with a mod control.

## Version display

Add your mod's version to the list in the top-left corner of the game's main menu:

```csharp
// In OnInitializeMelon:
VersionDisplay.Add("My Mod", Info.Version);   // shows "My Mod v 1.0.0"
```

Call it once. Lines show in the order mods add them, below TinyLib's own, in the game's version-text
font, and fade with the menu. They only show on the main menu, not on a farm.

## Mods list

Under the version lines, a **[ Mods (n) ]** button opens the Mods window: every loaded mod with its
version and author, and what its content packs add (items, plants, recipes, machines). JSON packs
are listed after them. The same window opens from Settings (the cog), and in code
with `TinyUI.Mods.Open = true`. Nothing to register: name, version and author come from your
`MelonInfo` attribute.
