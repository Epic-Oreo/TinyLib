using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TinyLib.Internal
{
  internal enum SpriteKind { Item, Plant, Tree, TreeShadow, Building }

  /// <summary>
  /// One custom sprite: where its texture comes from, and every place it was put.
  /// Kept so textures can be reloaded while the game runs and checked by the sprite lint.
  /// </summary>
  internal sealed class SpriteSlot
  {
    public Func<Texture2D> Source;
    public Func<Texture2D, Sprite> Make;
    public SpriteKind Kind;
    public string Owner;   // "item tinytexample.glowberryjam", "plant TinyTExample_Maple"...
    public string Part;    // "icon", "stage 3", "trunk"...
    public Sprite Sprite;
    public readonly List<Action<Sprite>> Users = new List<Action<Sprite>>();

    public string Describe() => $"{Owner} {Part}";
  }

  /// <summary>
  /// Sprite bookkeeping for hot reloading and the sprite lint.
  /// </summary>
  internal static class SpriteSlots
  {
    private static readonly List<SpriteSlot> _slots = new List<SpriteSlot>();
    private static readonly List<string> _lint = new List<string>();
    private static readonly List<string> _notes = new List<string>();

    internal static IReadOnlyList<SpriteSlot> All => _slots;
    internal static IReadOnlyList<string> LintResults => _lint;
    /// <summary>Lint findings that are probably fine but worth a look (report only, not logged).</summary>
    internal static IReadOnlyList<string> LintNotes => _notes;

    internal static void Clear()
    {
      _slots.Clear();
      _lint.Clear();
      _notes.Clear();
    }

    /// <summary>Builds the sprite now and remembers how, for reloading.</summary>
    internal static SpriteSlot Create(Func<Texture2D> source, Func<Texture2D, Sprite> make, SpriteKind kind, string owner, string part)
    {
      var slot = new SpriteSlot { Source = source, Make = make, Kind = kind, Owner = owner, Part = part };
      slot.Sprite = make(source());
      _slots.Add(slot);
      return slot;
    }

    // ============================================================================================
    // Hot reload
    // ============================================================================================

    /// <summary>
    /// Re-reads every custom texture. Same-size textures are updated in place, so everything on
    /// screen changes at once. A texture whose size changed gets a new sprite, which is swapped into
    /// the item/plant data and into every SpriteRenderer and UI Image showing the old one.
    /// Returns how many sprites changed.
    /// </summary>
    internal static int ReloadAll(Action afterSwap)
    {
      int changed = 0;
      var swapped = new Dictionary<Sprite, Sprite>();

      foreach (var slot in _slots)
      {
        Texture2D fresh;
        try
        {
          fresh = slot.Source();
        }
        catch (Exception ex)
        {
          Diag.Error($"Reload of {slot.Describe()} failed: {ex.Message}");
          continue;
        }
        if (fresh == null) continue;

        Sprite oldSprite = slot.Sprite;
        Texture2D oldTex = oldSprite != null ? oldSprite.texture : null;

        if (oldTex != null && oldTex.width == fresh.width && oldTex.height == fresh.height)
        {
          Color32[] newPixels = fresh.GetPixels32();
          bool same = oldTex.GetPixels32().SequenceEqual(newPixels, Color32Comparer.Instance);
          if (!same)
          {
            oldTex.SetPixels32(newPixels);
            oldTex.Apply();
            changed++;
          }
          Object.Destroy(fresh);
          continue;
        }

        Sprite newSprite = slot.Make(fresh);
        slot.Sprite = newSprite;
        foreach (var use in slot.Users) use(newSprite);
        if (oldSprite != null) swapped[oldSprite] = newSprite;
        changed++;
      }

      if (swapped.Count > 0)
      {
        afterSwap?.Invoke();
        SwapInScene(swapped);
      }
      return changed;
    }

    /// <summary>Points everything already on screen at the new sprites.</summary>
    private static void SwapInScene(Dictionary<Sprite, Sprite> swapped)
    {
      foreach (var r in Object.FindObjectsByType<SpriteRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
      {
        if (r != null && r.sprite != null && swapped.TryGetValue(r.sprite, out var replacement))
          r.sprite = replacement;
      }

      // UI Images (inventory, shop...). Looked up by name so TinyLib doesn't need UnityEngine.UI.
      Type imageType = AppDomain.CurrentDomain.GetAssemblies()
        .Select(a => a.GetType("UnityEngine.UI.Image", false))
        .FirstOrDefault(t => t != null);
      var spriteProp = imageType?.GetProperty("sprite");
      if (spriteProp == null) return;
      foreach (var image in Object.FindObjectsByType(imageType, FindObjectsInactive.Include, FindObjectsSortMode.None))
      {
        if (image == null) continue;
        if (spriteProp.GetValue(image, null) is Sprite s && s != null && swapped.TryGetValue(s, out var replacement))
          spriteProp.SetValue(image, replacement, null);
      }
    }

    private sealed class Color32Comparer : IEqualityComparer<Color32>
    {
      public static readonly Color32Comparer Instance = new Color32Comparer();
      public bool Equals(Color32 a, Color32 b) => a.r == b.r && a.g == b.g && a.b == b.b && a.a == b.a;
      public int GetHashCode(Color32 c) => (c.r << 24) | (c.g << 16) | (c.b << 8) | c.a;
    }

    // ============================================================================================
    // Sprite lint
    // ============================================================================================

    /// <summary>
    /// Checks custom art against how the game's own sprites are made (from the content export):
    /// 451 of 468 items are 16x16, every plant canvas is a multiple of 16 px, art is hard-edged
    /// (no partly transparent pixels, apart from shadows), and a tree's trunk and shadow share
    /// the canvas of the stages that show them.
    /// </summary>
    internal static void Lint(IEnumerable<KeyValuePair<string, TreeParts>> trees)
    {
      _lint.Clear();
      _notes.Clear();

      foreach (var group in _slots.GroupBy(s => s.Owner))
      {
        var notMultiple = new List<string>();
        foreach (var slot in group)
        {
          Texture2D tex = slot.Sprite != null ? slot.Sprite.texture : null;
          if (tex == null || tex.name == "TinyLib_Blank") continue;
          int w = tex.width, h = tex.height;

          if (tex.name == "TinyT_Missing")
          {
            Add($"{slot.Describe()}: the texture is missing (magenta checkerboard). See the error above it in the log.");
            continue;
          }

          if (slot.Kind == SpriteKind.Item)
          {
            if (w % 16 != 0 || h % 16 != 0)
              Add($"{slot.Describe()} is {w}x{h}. Game items are 16x16 (a few are 32x16 or 48x32); other sizes look out of scale in the inventory.");
          }
          else if (w % 16 != 0 || h % 16 != 0)
          {
            notMultiple.Add($"{slot.Part} {w}x{h}");
          }

          Color32[] pixels = tex.GetPixels32();
          // Black at partial alpha is a drawn-in shadow (the maple's are #000000 at 150), which is fine.
          int partial = pixels.Count(p => p.a > 0 && p.a < 255 && !(p.r < 8 && p.g < 8 && p.b < 8));
          bool anyVisible = pixels.Any(p => p.a > 0);
          if (!anyVisible)
            Add($"{slot.Describe()} is completely transparent.");
          else if (partial > 0 && slot.Kind != SpriteKind.TreeShadow)
            Add($"{slot.Describe()} has {partial} partly transparent pixel(s) that aren't black shadow. Game art is hard-edged; this is usually soft-brush or anti-aliasing left over.");

          if (anyVisible && slot.Kind != SpriteKind.Item && slot.Sprite != null)
          {
            int lowest = LowestOpaqueRow(pixels, w, h);
            int pivotY = Mathf.RoundToInt(slot.Sprite.pivot.y);
            if (lowest > pivotY + 2)
              _notes.Add($"{slot.Describe()}: lowest pixel is row {lowest} from the bottom but the plant stands at row {pivotY}, so it will float {lowest - pivotY}px above its tile.");
          }
        }

        if (notMultiple.Count > 0)
          Add($"{group.Key}: canvas not a multiple of 16 px ({string.Join(", ", notMultiple)}). Every game plant canvas is (16x32, 32x64...). " +
              "Odd widths can't be centred on the tile exactly, so TinyLib rounds the pivot to a whole pixel.");
      }

      foreach (var pair in trees)
      {
        TreeParts t = pair.Value;
        foreach (var part in new[] { t.Trunk, t.Shadow })
        {
          if (part?.Sprite == null || part.Sprite.texture.name == "TinyLib_Blank") continue;
          foreach (var stage in t.StagesWithTrunk)
          {
            Texture2D a = part.Sprite.texture, b = stage.Sprite != null ? stage.Sprite.texture : null;
            if (b != null && (a.width != b.width || a.height != b.height))
            {
              Add($"{pair.Key}: {part.Part} is {a.width}x{a.height} but {stage.Part} (which shows it) is {b.width}x{b.height}. " +
                  "They need the same canvas to line up; TextureSources.OnCanvas can pad them.");
              break;
            }
          }
        }
      }

      foreach (var line in _lint) Diag.Warning("Sprite lint: " + line);
    }

    private static void Add(string line) => _lint.Add(line);

    private static int LowestOpaqueRow(Color32[] pixels, int w, int h)
    {
      for (int y = 0; y < h; y++)
      for (int x = 0; x < w; x++)
        if (pixels[y * w + x].a > 0) return y;
      return 0;
    }

    internal sealed class TreeParts
    {
      public SpriteSlot Trunk, Shadow;
      public List<SpriteSlot> StagesWithTrunk = new List<SpriteSlot>();
    }
  }
}
