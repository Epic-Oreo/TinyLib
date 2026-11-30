# JSON packs

Content can be added without C#: a folder with a `pack.json` and its PNGs in

```
<game>/UserData/TinyLib/Packs/<folder>/pack.json
```

TinyLib loads every pack there when the game first loads its content, after every mod has started
(it creates the folder and a README the first time). If a pack.json uses the same id as a C# mod's
pack, the C# pack keeps it and the pack.json is skipped with an error.
Problems show up in the console (`/report`) and in `MelonLoader/Latest.log`.

## Example

```jsonc
// Comments are allowed.
{
  "id": "MyPack",                     // defaults to the folder name (letters and digits)

  "items": [
    { "id": "Pebble", "name": "Pebble", "texture": "pebble.png", "value": 3 }
  ],

  "plants": [
    {
      "id": "Berry", "name": "Berry",
      "stages": ["berry-0.png", "berry-1.png", "berry-2.png"],
      "seed": "berry-seed.png",
      "crop": "berry.png",
      "growthTimeInSeconds": 120,
      "producer": true, "produceAmount": 3, "produceTimeInSeconds": 30
    }
  ],

  "recipes": [
    { "output": "Pebble", "ingredients": ["Wheat"], "station": "Windmill", "time": 20 }
  ],

  "modifyItems": [
    { "item": "Wheat", "set": { "value": 20 } }
  ],
  "modifyPlants": [
    { "plant": "p_Carrot", "set": { "growthTimeInSeconds": 60 } }
  ]
}
```

## Keys

Entries in `items`, `plants` and `recipes` use the field names of `CustomItemDefinition`,
`CustomPlantDefinition` and `CustomRecipeDefinition` ([Content](content.md)), in any case. Short
aliases:

| Section | Alias | Field |
|---|---|---|
| items, plants | `name` | `DisplayName` |
| items | `image` | `Texture` |
| items | `color` | `UsableColor` |
| plants | `stages` | `GrowthTextures` |
| plants | `seed`, `crop`, `trunk`, `shadow` | `SeedTexture`, `CropTexture`, `TrunkTexture`, `ShadowTexture` |
| recipes | `output`, `time`, `building` | `OutputItemId`, `ProductionTimeInSeconds`, `Station` |

An unknown key logs a warning with the three closest field names. Keys starting with `_` are
ignored, which is handy for notes.

## Values

- Numbers, `true` / `false`, strings.
- Enums by name, any case: `"Tree"`, `"CookingPot"`, `"products"`.
- Colours as hex: `"ffc93c"` or `"#ffc93c80"`.
- Lists as arrays.
- Item references in the [usual id forms](content.md#referring-to-items); `"Wheat Flour"` works.

## Textures

| JSON | Same as |
|---|---|
| `"berry.png"` | a PNG next to `pack.json` (subfolders allowed) |
| `{ "file": "top.png", "canvas": [27, 53], "at": [0, 0] }` | `TextureSources.OnCanvas`: pad onto a bigger canvas |
| `{ "palette": { "g": "2d935a", "d": "111212" }, "rows": ["..g..", ".ggg.", "ddddd"] }` | `TextureSources.FromAscii`: `.` and space are transparent |

PNGs from a JSON pack are read from disk, so [live reload](textures.md#live-reload) works on them.

## Changing game content

`modifyItems` / `modifyPlants` entries take a target (`"item"` / `"plant"`, as in
[Changing game content](modifying-game-content.md)) and a `set` object of the game object's
**public field names** (`value`, `itemValueMultiplier`, `usableColor`, `growthTimeInSeconds`,
`yield_Main_Max`...). A string works for item fields and for plant outputs (`"output_Extra":
"mymod.goldenseed"`). Sprite fields can't be set from JSON.

## A full example

The [TinyT.ExampleContent](https://github.com/Epic-Oreo/TinyT.ExampleContent) repo has
`JsonPack/pack.json`: a jam tart drawn as ASCII, baked from Wheat Flour and another pack's jam.
