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
`ModifyItem`) you can use:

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

The game's own chains, for reference: jam = fruit in the pot (240 s, ×2.5), juice = fruit in the
keg (180 s, ×2), jelly = juice in the pot (240 s, ×2), jam tart = Wheat Flour + jam in the oven
(60 s, ×1.5).

## Prices

`Value` is the sell price. For crafted items, `ValueFromIngredients` (> 0) prices it like the game
does: the sum of its recipe's ingredient values × the multiplier, rounded. TinyLib also re-prices
the game's crafted items when one of their ingredients' values changes (see
[Changing game content](modifying-game-content.md)).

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
