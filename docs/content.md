# Content

Everything is added through a **content pack**:

```csharp
var pack = Content.CreatePack("MyMod");
pack.AddItem(...);
pack.AddPlant(...);
pack.AddRecipe(...);
```

## Pack ids and save names

The pack id (letters and digits) prefixes every save name, so two mods can't clash. **Keep it, and
every `Id`, stable**: saves store items and plants by these names, and renaming one drops it from
existing saves.

| Thing | Saved as | Example (`pack = "MyMod"`, `Id = "Berry"`) |
|---|---|---|
| Item | `<pack>.<id>`, lower case | `mymod.berry` |
| Plant's seed | `<pack>.<id>.seed` | `mymod.berry.seed` |
| Plant's own crop | `<pack>.<id>.crop` | `mymod.berry.crop` |
| Plant | `<Pack>_<Id>` | `MyMod_Berry` |

`pack.ItemId("Berry")` gives the full item id. `Content.FindItem(id)` finds a built item (game or
custom) once the content is built (`Content.IsBuilt`).

### Referring to items

Anywhere TinyLib takes an item id (recipes, `CropItemId`, `SapItemId`, `ProduceItemId`,
`ModifyItem`, `AddToShop`, `UnlockAtGoal`) you can use:

- a **local id** from the same pack: `"Berry"`;
- a **full custom id** from any pack: `"otherpack.leaf"`;
- a **game item's `Id`** (a GUID), e.g. the Log: `"3d0ccbc0-1656-47dd-bb17-5c153d20dffb"`;
- an **exact English name**, when only one item has it: `"Wheat Flour"`. Ambiguous names (the
  game has two "Log"s) log an error listing the matching Ids.

To look up game Ids, export the game's data (TinyUtility's "Export Items & Plants (CSV)") or use
`/find <text>` in the console.

## Items

```csharp
pack.AddItem(new CustomItemDefinition
{
  Id = "GlowberryJam",
  DisplayName = "Glowberry Jam",
  Texture = pack.EmbeddedTexture("Assets/glowberry-jam.png"),
  ItemType = InventorySlots.products,   // inventory tab: products, items or seeds
  Value = 30,                           // sell price (fallback when priced from ingredients)
  ValueFromIngredients = 2.5f,          // price = ingredients x 2.5, like the game's jams
  UsableColor = TextureSources.Hex("ffc93c"),  // colour in the pot / barrel
  UsableForVinegar = false,             // accepted by the useful barrel (makes Vinegar)
  Purchasable = false, Cost = 0,        // sold in the shop once owned
});
```

### Hats

Give an item a `HatTexture` and workers can wear it. Once the player owns one, it shows in the
worker's hat menu; wearing it takes it out of storage, like the game's hats.

```csharp
pack.AddItem(new CustomItemDefinition
{
  Id = "CottonCap", DisplayName = "Cotton Cap",
  Texture = cap, HatTexture = cap,      // the same picture for the icon and the worn hat is fine
  ItemType = InventorySlots.items,
});
```

- Draw the worn hat on a 16x16 canvas like the game's: its bottom row is row 10 from the top,
  centred on x 8 (the game's crown fills columns 5-10, rows 7-10).
- A worker's hat is saved as a number made from the item's full id, so keep the `Id`. Without the
  mod, the game logs "Missing Hat" and the worker loads bareheaded.
- Custom hats are never added to the shop, even after loading a save.

## Plants

A plant definition builds the plant, its seed item, and (unless it drops an existing item) its crop
item.

```csharp
pack.AddPlant(new CustomPlantDefinition
{
  Id = "Berry",
  DisplayName = "Berry",                 // seed shows as "Berry Seed"
  GrowthTextures = new[]                 // smallest first; the last one is fully grown
  {
    pack.EmbeddedTexture("Assets/berry-0.png"),
    pack.EmbeddedTexture("Assets/berry-1.png"),
    pack.EmbeddedTexture("Assets/berry-2.png"),
  },
  SeedTexture = pack.EmbeddedTexture("Assets/berry-seed.png"),
  CropTexture = pack.EmbeddedTexture("Assets/berry.png"),  // or CropItemId = "..." to drop an existing item
  CropDescription = "A tasty berry.",
  GrowthTimeInSeconds = 120,
  WaterAmount = 1,                       // times it asks for water while growing
  CropYieldMin = 1, CropYieldMax = 3,
  SeedReturnMin = 1, SeedReturnMax = 2,
  CropValue = 10, SeedValue = 2, SeedCost = 5, SeedPurchasable = true,
});
```

Other options:

| Field | Default | What it does |
|---|---|---|
| `RegrowthStages` | 0 | Extra harvests before the plant is removed. |
| `InfiniteRegrow` | false | Never removed by harvesting (the player can still mark it). Producers produce forever. |
| `IsWaterPlant` | false | Planted on water tiles instead of soil. |
| `PollenType` | `Base` | `Base`, `Wildflower` or `Tree`. |
| `RustleType` | `Bush` | `Grass`, `Bush` or `Mushroom`: how it rustles when brushed past. |
| `ShakeAmount` | -1 | Sway. -1 picks the game's value: 0.1 trees, 0.5 bushes, 1 otherwise. |
| `DisplayTexture` | null | The plant's own picture (menus). Default: the crop's for plants, the seed packet's for trees. |
| `SeedWord` | `"Seed"` | `"Sapling"` for trees; the game uses the word to pick the label. |
| `CropUsableForVinegar`, `CropUsableColor` | | As on items, for the crop TinyLib creates. |
| `SapItemId` | null | What a tree tap on it produces. |
| `SeedDescription` | | Stored but never shown: the shop shows a seed's name. |

### Trees

Set `PollenType = Manager.PollenType.Tree`. The game draws a grown tree in three layers:

- the **growth sprite** (canopy and trunk shaft), which sways and falls when chopped;
- `TrunkTexture`, the stump drawn behind it, which stays after chopping;
- `ShadowTexture`, on the ground.

Trunk and shadow show from `TrunkFromStage` (default -1 = the last stage). They use the same pivot
as the growth sprites, so draw all three on **the same canvas size**. `TextureSources.OnCanvas`
lines up layers you exported tightly cropped:

```csharp
// full-top.png sits at (0,0), the stump at (5,44) and the shadow at (1,46) on a 27x53 canvas.
GrowthTextures = new[] { ..., TextureSources.OnCanvas(pack.EmbeddedTexture("Assets/full-top.png"), 27, 53, 0, 0) },
TrunkTexture  = TextureSources.OnCanvas(pack.EmbeddedTexture("Assets/full-stump.png"), 27, 53, 5, 44),
ShadowTexture = TextureSources.OnCanvas(pack.EmbeddedTexture("Assets/full-shadow.png"), 27, 53, 1, 46),
```

Both are optional; if the growth sprites already include everything, leave them null (TinyLib
gives the game transparent placeholders, which its felling code needs).

Trees usually drop the game's Log (`CropItemId`), and `CropYield`/`SeedReturn` count **per trunk
segment**, as the game drops along the fallen trunk.

### Producers (fruit trees, berry bushes)

A producer grows once, then is **plucked** again and again:

```csharp
Producer = true,
ProduceAmount = 3,          // plucks before the final harvest
ProduceTimeInSeconds = 30,  // time between plucks
ProduceItemId = null,       // what a pluck drops; null = the crop
ProduceResetStage = -1,     // sprite after a pluck; -1 = the stage before the last (plants) or TrunkFromStage (trees)
```

How the game runs it:

- The first pluck is ready as soon as the plant is fully grown. **Each pluck drops exactly one
  item** (hard-coded).
- After a pluck, the sprite drops back to `ProduceResetStage` and works back up to the last stage.
  It stays on the reset stage for most of the cycle, so a two-stage cycle (bare, then fruit) looks
  best.
- After `ProduceAmount` plucks, the next harvest is the final one (crop yield, seeds, felling).
- The plant regrows after that final harvest only if `ProduceAmount` is at least 2 (a game rule;
  TinyLib warns when `RegrowthStages` would have no effect).
- On a tree, `TrunkFromStage` and `ProduceResetStage` are one field in the game. Set only one of
  them; different values throw.

## Recipes

Recipes are made in the game's crafting buildings: `CookingPot`, `Oven`, `Keg` (the juice
barrel), `Windmill` and `FermentationRock`.

```csharp
pack.AddRecipe(new CustomRecipeDefinition
{
  OutputItemId = "MapleSyrup",
  Ingredients = new[] { "MapleSap", "MapleSap" },  // first = main ingredient; repeat for more than one
  Station = SpecialBuildingType.CookingPot,
  ProductionTimeInSeconds = 30,
});

// Shorthand:
pack.AddRecipe(SpecialBuildingType.Oven, "GlowberryJamTart", "Wheat Flour", "GlowberryJam");
```

- One craft makes one output item.
- The output can be a game item: a new way to make something that already exists.
- A building lists the recipe once the player has owned every ingredient (the recipe book shows
  "???" until then).
- **A building only uses the first recipe for itself on an item.** A second CookingPot recipe for
  the same output won't appear (TinyLib warns).
- The useful barrel (vinegar) has no recipes: give the ingredient `UsableForVinegar = true`.
- **More than one item per craft:** `OutputCount = 2` makes two of the output, and
  `ExtraOutputs = new List<RecipeOutput> { new RecipeOutput { ItemId = "MapleSyrup", Chance = 0.25f } }`
  adds other items or bonus copies, each with a chance (`Count` defaults to 1, `Chance` to 1). They
  drop next to the building when a worker collects the craft. The game's menus still show one item,
  and a building's "x5" counts crafts, so mention extras in the description.
- **Price with several recipes:** the game adds up the ingredients of all an item's recipes, so a
  second recipe would raise its price. TinyLib keeps the price its first recipe gives.

The game's own chains, for reference: jam = fruit in the pot (240 s, ×2.5), juice = fruit in the
keg (180 s, ×2), jelly = juice in the pot (240 s, ×2), jam tart = Wheat Flour + jam in the oven
(60 s, ×1.5).

## Machines

A machine is a copy of one of the crafting buildings, with its own name, picture, price and
recipes. It works exactly like the building it copies; it only makes the recipes given to it.

```csharp
pack.AddMachine(new CustomMachineDefinition
{
  Id = "SapEvaporator",                       // save key: "<pack>.sapevaporator"; don't change it later
  DisplayName = "Sap Evaporator",
  Description = "Boils maple sap down into syrup.",
  BaseStation = SpecialBuildingType.CookingPot,
  Texture = pack.EmbeddedTexture("Assets/Evaporator/evap_off.png"), // optional: null keeps the copied picture
  Cost = 150,                                 // optional: below 0 keeps the copied price
});
pack.AddToShop("SapEvaporator");              // or UnlockAtGoal(...), same as items
pack.AddRecipe(new CustomRecipeDefinition { OutputItemId = "MapleSyrup", Ingredients = new[] { "MapleSap", "MapleSap" }, Machine = "SapEvaporator" });
```

- `Machine` on a recipe takes the local id or the full id (another pack's machine works too).
- An item can be made both in the copied building and in the machine, with different recipes
  (the example: Maple Syrup from 2 sap in the cooking pot, from 1 sap in the Sap Evaporator).
- `AnimationTextures` replaces the copied building's animation frames, keyed by the game sprite's
  name (`"cookingPot_0_0"`...). A frame without a picture shows the original and is named once in
  the log, which is how to find the names. In a pack.json: `"frames": { "cookingPot_0_0": "on0.png" }`.
- The picture is anchored at the bottom, at the same height and pixels-per-unit as the copied
  building. The log line "'b_CookingPot' prefab: ..." shows the original's size and parts.
- `Size = new Vector2Int(2, 1)` makes a machine take more than one tile: the tile it's placed on
  plus tiles to the right and up. Every tile must be free to place it, and stays taken while it
  stands. Draw its picture to the footprint (16 px a tile; it's centred on it). Workers walk around
  all of it, but it's clicked, sold and moved on the placed (left) tile, and the placement preview
  shows that tile only: the game's stripped Physics2D can't resize the building's own collider.
- With a machine registered, every crafting building gets its own recipe lists (the game shares one
  per kind). Mods that read `Oven.availableRecipes` and the like from outside a machine should wrap
  the read in `using (Content.MachineRecipeScope(machine)) { ... }`.
- **Its own menu.** The menu is the copied building's (a world-space canvas in the prefab), so the
  game still opens, places and scales it. Three hooks, with `MachineUi` helpers that work on
  GameObjects and the machine's field names (no uGUI/TextMeshPro references needed):

  ```csharp
  EditPrefab = prefab =>               // once, when built; every placed machine copies the result
  {
    GameObject output = MachineUi.Element(prefab, "outputSlot");
    GameObject label = MachineUi.Clone(MachineUi.Element(prefab, "produceOverlayText"), "MyMod_Yield");
    MachineUi.PlaceBy(label, output, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), Vector2.zero); // bottom of the slot
    MachineUi.SetTextStyle(label, 10f);                 // font size, one line
    MachineUi.SetText(label, "x2 +25%");
  },
  OnSpawn = machine => { /* each placed machine: button actions (onClick.AddListener) */ },
  OnRecipeSelected = (machine, recipe) =>   // menu content that depends on the shown recipe
    MachineUi.SetText(MachineUi.Find(MachineUi.Element(machine, "outputSlot").transform.parent.gameObject, "MyMod_Yield"), $"x{recipe?.OutputCount}"),
  ```

  - `OnRecipeSelected` gets a `MachineRecipe`: `Output`, `OutputCount`, `Extras` (item, count,
    chance), `Seconds`, `Ingredients` and the game's `Recipe`, or null when no recipe is shown. The
    game's menu shows the ingredient and output icons, but not counts, bonus chances or the time.
  - `UserData/TinyLib/Machines/<full id>.txt` lists the copied menu: every element's path,
    components, text, and the machine fields pointing at it (`MachineUi.Describe`).
  - Hide elements with `SetActive(false)`; never delete or rename them (the game's code uses them).
  - Place new elements with `MachineUi.PlaceBy` (beside a target, upright), not as children of it:
    some elements are rotated or flipped (the recipe arrow), and a child would be too.
  - Add elements with `MachineUi.Clone`, so they keep the game's font and style. Cloned buttons lose
    their click actions; add yours in `OnSpawn` (Unity doesn't copy actions added from code).
  - Settings you add aren't saved or synced in multiplayer yet; keep to looks and information.
- If the mod is removed, placed machines can't load. Test what the game does with them before shipping.

### Machines with their own class

For a machine that isn't a crafting building, subclass `CustomMachineClass` and pass it as `Class`.
TinyLib builds it from a cooking pot with the pot's crafting, animation and menu contents removed,
so the game places, moves, sells and saves it like any building. Your class adds the behaviour.

```csharp
public class SapCollector : CustomMachineClass
{
  private int _stock;
  private GameObject _label;

  protected override void BuildMenu(MachineMenu menu)            // once per placed machine
  {
    menu.AddItemSlot(Content.FindItem("mymod.sap"), new Vector2(-18f, 8f));
    _label = menu.AddText("0", new Vector2(8f, 8f), 6f);
    menu.AddButton("Collect", new Vector2(0f, -11f), () => { Drop(Content.FindItem("mymod.sap"), _stock); _stock = 0; });
  }

  private void Update() { /* Unity's own Update: timers, work */ }

  public override void Save(MachineSave save) => save.Set("stock", _stock);
  public override void Load(MachineSave save) => _stock = save.GetInt("stock");
}

pack.AddMachine(new CustomMachineDefinition { Id = "SapCollector", DisplayName = "Sap Collector", Class = typeof(SapCollector), Cost = 300 });
```

- **Hooks:** `BuildMenu(menu)`, `OnPlaced(loaded)`, `OnClicked()` (default: toggle the menu),
  `Save`/`Load`, `OnRemoved()` (sold: drop or refund what's inside). `Drop(item, count)` drops items
  in front of it, as the game's machines do.
- **Workers:**
  - `RequestItem(item, count)` asks workers to bring items from storage. They arrive in
    `OnItemsDelivered(item, count)`. `Owed(item)` is what's still on its way;
    `CancelRequests()` withdraws the requests.
  - `SetReadyToCollect(true)` sends a worker to collect. TinyLib calls `OnCollected()` (drop the
    output there; workers carry it to storage) and sets it back to not ready.
  - TinyLib saves what's owed and whether it's ready, and asks again after a load.
- **Pictures:** with `Class`, `AnimationTextures` keys are names you choose; `ShowFrame("working")`
  shows one and `ShowFrame(null)` goes back to the normal picture.
- **Menu (`MachineMenu`):** the pot's panel above the building, with its close button.
  - Add elements in the game's styles with `AddText`, `AddButton` and `AddItemSlot`. Positions are
    in menu units from the panel's centre: the panel is 64 x 43 and a slot is 17 across.
  - `AddItemSlot(item, at, onClick)` makes a slot clickable, even when empty. Like buttons, a
    joiner's click runs on the host.
  - `AddItemPicker(current, at, choices, onPick)` is a slot that opens the game's recipe grid (the
    popup the pot and keg pick recipes from) listing `choices`; only unlocked items are shown. The
    pick runs `onPick` (on the host for a joiner). Show the new choice with `MachineMenu.SetItem`.
  - `AddSelectButtons(at, width)` adds the game's "All" and "Connected" buttons. They select
    machines of the same kind (highlighted, per player); until the menu closes, every button and
    pick in this menu is also pressed on each selected machine.
  - `Size` resizes the panel; `Open`, `Close`, `Toggle`, `IsOpen` and the `Toggled` event control it.
  - Escape closes it.
  - Change elements later with `MachineUi.SetText` and the other `MachineUi` helpers, or
    `MachineMenu.SetItem` for a slot.
- **Hover:** `SetHoverText("7 / 10 sap")` shows a line on the game's hover card while the mouse is
  over it (and its menu is closed); `OnHovered(bool)` and `Hovered` for anything else.
- **Saving:** `MachineSave` holds text, numbers and flags. It's stored inside the game's save, in
  the building's own entry, so cloud saves carry it. State saved by older TinyLib versions in
  `<save file>.tinylib` is still read.
- **Multiplayer (TinyMultiplayer):** the host runs the machine and sends its state (what `Save`
  writes) to joiners, who get it through `Load`. A joiner's menu button press runs on the host.
  Joiners don't ask workers for anything. Make `Load` redraw your menu.
  - The host checks once a second and sends a machine only when its state changed. To keep
    traffic down, override `SaveForSync`/`LoadFromSync` to send only what a joiner can't work out
    itself: leave out timers its own `Update` advances. Both default to `Save`/`Load`.
- **Doesn't apply:** `BaseStation`, `OnSpawn`, `OnRecipeSelected` and recipes.
  Without `Texture` it looks like a cooking pot.
- **Not possible:** JSON packs can't use a class (it's code).

## Shop and goal unlocks

By default a purchasable item (`Purchasable = true`, or a seed with `SeedPurchasable`) only joins
the shop once the player has owned one. Two ways to put it there sooner:

```csharp
pack.AddToShop("Pebble", "Glowberry.seed");       // in the shop from the start
pack.UnlockAtGoal("3", "GlowberryJam");           // joins the shop when goal 3 is completed
pack.UnlockAtGoal("<progressId>", "MapleSyrup");  // same, by the goal's id
```

- Both take any [item id](#referring-to-items), game items included, and several at once.
- **Goals** are the game's progress goals, counted from 1 like its "Goal 3 Completed!" screen, or
  named by their `progressId`. `/report` in the console lists both for the loaded farm. An
  unknown goal logs an error with the list.
- `UnlockAtGoal` adds the item to the goal's own unlocks, so it shows on the goal-complete screen
  and joins the shop the moment the goal is finished. Farms that already finished the goal get it
  when they load.
- An item that isn't purchasable is made purchasable (with a warning). Set a price (`Cost`,
  `SeedCost`): a cost of 0 is free, and TinyLib warns about that too.
- Applied every time a farm starts, new or loaded. Nothing about it is saved, **but** the game
  saves the shop's contents: once an item is in a farm's shop, it stays there even if your mod
  stops adding it. Removing the mod entirely drops the item, like any custom item.
- Adding brand new goals isn't supported.

## Prices

`Value` is the sell price. For crafted items, `ValueFromIngredients` (> 0) prices it like the game
does: the sum of its recipe's ingredient values × the multiplier, rounded. TinyLib also re-prices
the game's crafted items when one of their ingredients' values changes (see
[Changing game content](modifying-game-content.md)). `ValueFromItem = "<item id>"` with
`ValueMultiplier` prices it from another item instead (that item's sell price × the multiplier),
e.g. a finer grade of a game wine.

## Names and translations

TinyLib adds your `DisplayName` and description to every language (the game's own text is never
overwritten). It asks the game for the exact translation keys it will look up. Two consequences:

- The game removes the words *seed, sapling, jam, juice, jelly, ale, candy, soda, cider* from the
  name key and shows its own translated label instead. "Glowberry Jam" is displayed as "Glowberry"
  + the game's "Jam", so it's translated for free. Name things that way on purpose.
- Products whose name only differs by such a word share the base key (Glowberry, Glowberry Jam,
  Glowberry Juice all use `item.glowberry`), so only one description can be shown for them. The
  game's own jams have no description for the same reason.
- If the game already has a key (e.g. it has an unused Maple Syrup item), the game's text wins.

## Tabs and farm-wide data

A **game tab** is a button in the bottom-right bar (beside animals, shop, workers, inventory) that
opens a panel in the game's side menu, opened and closed like the game's own tabs:

```csharp
GameTab tab = GameTab.Add("MyMod.Market", "Market", icon: null, build: t =>
{
  // Canvas units from the panel's top centre; y goes down (negative). The money header covers the top ~100.
  t.AddText("Market", new Vector2(0f, -150f), 56f);                    // cream, on the dark panel
  RectTransform card = t.AddCard(new Vector2(0f, -300f), new Vector2(950f, 125f)); // a workers-tab card
  // Parts with a parent are placed from the parent's centre, and text on a card is dark.
  RectTransform frame = t.AddFrame(new Vector2(-410f, 0f), new Vector2(100f, 100f), card);
  Image icon = t.AddImage(someItem.displaySprite, Vector2.zero, new Vector2(76f, 76f), frame);
  GameTab.AlignLeft(t.AddText("40 Bread", new Vector2(-340f, 20f), 32f, null, card), 560f);
  GameObject deliver = t.AddButton("Deliver", new Vector2(370f, 0f), new Vector2(180f, 72f), () => { /* ... */ }, 26f, card);
  t.SetChosen(deliver, false); // true: the game's highlight colour and a dark label, e.g. for the picked option
});
```

The card, frame and grey button copy their look from the game's workers tab at runtime. Text shrinks
to fit its box (down to 60%) instead of spilling over; make the box taller for more lines.
`build` runs once per farm. Change texts with `MachineUi.SetText`. Buttons run locally: in multiplayer,
send joiners' presses to the host yourself (`ModNet`).

**FarmData** saves a mod's own values for the whole farm beside the game's save slot
(`UserData/TinyLib/Saves/<id>_slot<N>.json`), whenever the game saves:

```csharp
FarmData.Register("MyModMarket", save => save.Set("rep", rep), load => rep = load.GetInt("rep"));
```

`load` runs once per farm before it starts, with empty values for a new farm, so reset there.
`MachineSave.ToJson` / `FromJson` turn the same values into text, e.g. for a `ModNet` message.
