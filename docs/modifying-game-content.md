# Changing game content

`ModifyItem` and `ModifyPlant` change existing items and plants: the game's own, another pack's,
or your own.

```csharp
pack.ModifyItem("Wheat", item => item.value = 20);
pack.ModifyItem("Blueberry", item => item.usableColor = new Color32(80, 90, 255, 255));
pack.ModifyItem("Wheat Flour", item => item.itemValueMultiplier = 2f);

pack.ModifyPlant("p_Carrot", plant => plant.growthTimeInSeconds = 60);
pack.ModifyPlant("p_Carrot", plant => plant.yield_Main_Max = 4);
```

The callback gets the game's own `Item` / `PlantData` object, so any public field can be changed.
To see what's there, export the game's data (TinyUtility's "Export Items & Plants (CSV)" writes
every public field of every item and plant).

## Finding the target

**Items:** any [item id form](content.md#referring-to-items): a local or full custom id, a game
GUID, or an exact English name that only one item has.

**Plants:**

- a `PlantData` name: `"p_Carrot"` (see `plants.csv` from the export);
- `"Carrot"`, tried as `"p_Carrot"`;
- a custom plant: `"Maple"` (in the same pack) or `"TinyTExample_Maple"`;
- a seed item: changes every plant that seed can grow.

## When it runs

Modifications run once, while TinyLib builds the content (when a farm first loads): after custom
items and plants are built, before recipes are attached. They apply each time the game starts and
are **never written to the save**; remove the line and the game is back to normal.

Each change runs once per object, so `item.value += 5` doesn't stack if the content is rebuilt.

## Prices of crafted items

Crafted items like flour, jams and juices have `setValueViaItem` set: the game shows
`itemSetValue`, which is the ingredients' value × `itemValueMultiplier`. The game only works this
out in the editor, so TinyLib recomputes every crafted item that depends on something you changed
(logged as `'Wheat Flour' value 16 -> 25`). So:

- **Change the ingredient's `value`**: `ModifyItem("Wheat", i => i.value = 20)` re-prices Wheat
  Flour and everything made from it.
- **Change the multiplier**: `ModifyItem("Wheat Flour", i => i.itemValueMultiplier = 2f)`.
- Changing Wheat Flour's own `value` does nothing, because it isn't used.

## Changing drops

Plant outputs (`output_Main`, `output_Extra`, `output_Secondary`, `output_Sap`, `output_Produce`)
are hidden template objects, not items. `Content.DropTemplate(item)` makes one:

```csharp
pack.ModifyPlant("p_Wheat", plant =>
  plant.output_Extra = Content.DropTemplate(Content.FindItem("mymod.goldenseed")));
```

Inside `ModifyPlant`, the content is always built, so `Content.FindItem` works.

## From JSON

A [JSON pack](json-packs.md) can do the same with `modifyItems` / `modifyPlants` and a `set` block
of field values.
