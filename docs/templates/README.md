# Art templates

Blank, fully transparent PNGs at the sizes the game's own art uses. Copy one, draw on it, and pass
it to TinyLib (see [textures.md](../textures.md) for the rules the sprite lint checks).

Made by `make_templates.py` (standard-library Python): `python3 make_templates.py [folder]`.

| Template | Size | Used for | Anchor (bottom-left is 0,0) |
|---|---|---|---|
| `item_16x16.png` | 16×16 | Items, seed bags, crops (`Texture`, `SeedTexture`, `CropTexture`) | centre |
| `item_wide_32x16.png` | 32×16 | Wide items (a few game items) | centre |
| `item_large_48x32.png` | 48×32 | Large items (a few game items) | centre |
| `plant_stage_16x32.png` | 16×32 | A crop's growth stages (`GrowthTextures`) | stands on a row 5–8 px up; rows below are for the shadow |
| `tree_stage_32x64.png` | 32×64 | A tree's growth stages | as plants |
| `tree_trunk_32x64.png` | 32×64 | `TrunkTexture` | same canvas as the stages that show it |
| `tree_shadow_32x64.png` | 32×64 | `ShadowTexture`: black at partial alpha | same canvas |
| `machine_32x32.png` | 32×32 | Machines (`Texture`, `AnimationTextures`) | x 16, y 6 (the cooking pot's) |
| `animal_frame_16x16.png` | 16×16 | Each animal frame (`AnimationTextures`) | x 8, y 2 (the chicken's) |

Where the sizes come from:

- Items: 451 of the game's 468 items are 16×16; the rest are 32×16 or 48×32.
- Plants and trees: every game plant canvas is a multiple of 16. 16×32 and 32×64 are common
  sizes, not the only ones: a taller plant can use 16×48, a bigger tree 48×64.
- Machine: the cooking pot (`cookingPot_0_7`, 32×32, pivot 16,6), which class machines and pot
  copies use. A copy of the oven, juice barrel, windmill or fermentation rock uses that building's
  size; TinyLib logs it ("'b_Oven' prefab: ...") the first time it builds one.
- Animal: the chicken (`Animals_0_17`, 16×16, pivot 8,2). The duck and quail aren't measured yet;
  TinyLib logs the copied animal's sprite size when it builds a custom animal.
