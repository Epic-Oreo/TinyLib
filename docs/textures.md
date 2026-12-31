# Textures

Every texture field takes a `Func<Texture2D>`: a factory, not a texture. TinyLib calls it when it
builds the content (Unity is ready by then), and again when textures are reloaded.

## Sources

| Method | Use |
|---|---|
| `pack.EmbeddedTexture("Assets/x.png")` | A PNG embedded in your DLL (`<EmbeddedResource Include="Assets\**\*.png" />`). The path is the file's path in the project. |
| `TextureSources.FromPng(path)` | A PNG on disk. Relative paths are from the game's `Mods` folder. |
| `TextureSources.FromAscii(name, palette, rows...)` | Pixel art written in code: one string per row (top first), one character per pixel, `.` and space transparent. |
| `TextureSources.FromItemIcon(itemId)` | A copy of an item's icon (game or mod item). |
| `TextureSources.Overlay(under, over)` | `over` drawn on `under`, lined up bottom-left, e.g. a badge on an item icon. |
| `TextureSources.Tint(source, color)` | Every pixel multiplied by `color`, alpha kept, e.g. a smoky-brown copy of a game icon as a placeholder. |
| `TextureSources.OnCanvas(source, w, h, x, y)` | Puts a texture on a bigger transparent canvas, top-left at (x, y) like an image editor. Used to line up tree layers. |
| `TextureSources.Blank()` | 1×1 transparent. |
| `TextureSources.Hex("ffc93c")` | A colour (`ColorUtility` is stripped from this game). |
| `TextureSources.ReadPixels(texture)` | All pixels of any texture, including the game's (they aren't CPU-readable). |

The game's `ImageConversion.LoadImage` is stripped too, so TinyLib decodes PNGs itself:
non-interlaced 8-bit RGBA/RGB, palette and greyscale work. Missing or broken textures show as a
magenta checkerboard and log an error.

```csharp
var palette = new Dictionary<char, Color32>
{
  { 'd', TextureSources.Hex("111212") },
  { 'y', TextureSources.Hex("ffc93c") },
};
Texture = TextureSources.FromAscii("Berry", palette,
  "..dd..",
  ".dyyd.",
  ".dyyd.",
  "..dd..");
```

## Making art that fits

Blank PNGs at these sizes are in [templates/](templates/README.md).

TinyLib copies the game's pixels-per-unit (16) and pivots, and rounds pivots to whole pixels. Your
art still needs to look like the game's:

- **Items**: 16×16 (451 of the game's 468 items; a few are 32×16 or 48×32).
- **Plants**: canvases are multiples of 16 wide and tall (16×32, 32×64...). Odd widths can't be
  centred on a tile exactly.
- The plant stands on a row 5 to 8 px above the bottom of its canvas (the game's pivot; TinyLib
  copies it from a game plant). Leave the rows below that for the shadow.
- **Hard edges**: no partly transparent pixels, except shadows (drawn in black at partial alpha,
  e.g. the example maple's 150/255; the lint doesn't flag those).
- **Trees**: the trunk and shadow textures use the same canvas size as the growth stages that show
  them.

## The sprite lint

After building (and after every reload) TinyLib checks your art against those rules and logs
"Sprite lint: ..." warnings. `/report` in the console lists them, plus notes such as "the lowest
pixel is 7 rows above the pivot, so it floats". Black semi-transparent pixels count as shadow and
aren't flagged.

## Live reload

While drawing, you don't need to rebuild or restart:

1. Point the pack at your project folder, so `EmbeddedTexture` reads the PNGs from disk when they
   exist there (and from the DLL when they don't):

   ```csharp
   pack.SourceFolder = @"/Users/me/Projects/MyMod";   // the folder "Assets/x.png" is relative to
   ```

   Under Wine/CrossOver, macOS paths like `/Users/...` work (TinyLib reads them through `Z:`). A
   folder that doesn't exist is ignored, so it's safe to ship, but keep your home path out of
   released DLLs (the example mod writes it into a generated file in Debug builds only).

2. In game, open **Settings** (the "C" button on the TinyT menu) and press **Reload Textures**, or
   tick **Auto** to reload whenever a watched PNG is saved. `/reload` does the same.

Same-size textures update in place, so everything on screen changes at once. A texture that changed
size gets a new sprite, swapped into the item/plant data and into every renderer and UI image
showing it.

Reload re-reads files on disk only: `FromPng`, JSON pack PNGs, and `EmbeddedTexture` with a
`SourceFolder`. Embedded-only and ASCII textures reload to the same pixels.

From code: `DevTools.ReloadTextures()`, `DevTools.AutoReloadTextures`, `DevTools.WatchedFileCount`,
`DevTools.Report()`.
