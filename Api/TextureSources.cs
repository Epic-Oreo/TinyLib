using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using MelonLoader;
using MelonLoader.Utils;
using TinyLib.Internal;
using UnityEngine;

namespace TinyLib
{
  /// <summary>
  /// Helpers that produce Texture2D factories for custom items and plants.
  /// All textures use point filtering so pixel art stays crisp.
  /// </summary>
  public static class TextureSources
  {
    /// <summary>Loads a PNG from disk (relative paths are resolved against the game's Mods folder).</summary>
    public static Func<Texture2D> FromPng(string path)
    {
      return () =>
      {
        string hostPath = HostPath(path);
        string full = Path.IsPathRooted(hostPath) ? hostPath : Path.Combine(MelonEnvironment.ModsDirectory, hostPath);
        Watch(full);
        if (!File.Exists(full))
        {
          MelonLogger.Error($"[TinyLib] Texture not found: {full}");
          return MissingTexture();
        }
        return DecodePng(File.ReadAllBytes(full), Path.GetFileNameWithoutExtension(full), full);
      };
    }

    /// <summary>
    /// Loads a PNG embedded in a mod DLL by its full manifest resource name
    /// (e.g. "MyMod.Assets.x.png"). ContentPack.EmbeddedTexture is easier: it takes the file path.
    /// </summary>
    public static Func<Texture2D> FromEmbedded(Assembly assembly, string resourceName)
    {
      return () =>
      {
        using (var stream = assembly.GetManifestResourceStream(resourceName))
        {
          if (stream == null)
          {
            MelonLogger.Error($"[TinyLib] Embedded texture not found: {resourceName}. Available: " +
                              string.Join(", ", assembly.GetManifestResourceNames()));
            return MissingTexture();
          }

          var bytes = new byte[stream.Length];
          int read = 0;
          while (read < bytes.Length)
          {
            int n = stream.Read(bytes, read, bytes.Length - read);
            if (n <= 0) break;
            read += n;
          }

          string shortName = Path.GetFileNameWithoutExtension(resourceName);
          int dot = shortName.LastIndexOf('.');
          return DecodePng(bytes, dot >= 0 ? shortName.Substring(dot + 1) : shortName, resourceName);
        }
      };
    }

    // ============================================================================================
    // Files on disk: path conversion and change watching (for DevTools auto reload)
    // ============================================================================================

    private static readonly Dictionary<string, DateTime> _watched = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Under Wine/CrossOver the game is a Windows program, so a macOS path like "/Users/me/x.png"
    /// would be read as "C:\Users\me\x.png". Wine maps the Mac's root to Z:, so this turns
    /// "/Users/me/x.png" into "Z:\Users\me\x.png". Other paths are returned unchanged.
    /// </summary>
    public static string HostPath(string path)
    {
      if (string.IsNullOrEmpty(path)) return path;
      if (Path.DirectorySeparatorChar == '\\' && path.StartsWith("/") && !path.StartsWith("//"))
        return "Z:" + path.Replace('/', '\\');
      return path;
    }

    /// <summary>Remembers a file's last write time so <see cref="AnyWatchedFileChanged"/> can notice edits.</summary>
    internal static void Watch(string fullPath)
    {
      _watched[fullPath] = File.Exists(fullPath) ? File.GetLastWriteTimeUtc(fullPath) : DateTime.MinValue;
    }

    internal static int WatchedFileCount => _watched.Count;

    /// <summary>True if a PNG TinyLib read from disk was saved, created or deleted since it was read.</summary>
    internal static bool AnyWatchedFileChanged()
    {
      foreach (var pair in _watched)
      {
        DateTime now = File.Exists(pair.Key) ? File.GetLastWriteTimeUtc(pair.Key) : DateTime.MinValue;
        if (now != pair.Value) return true;
      }
      return false;
    }

    private static Texture2D DecodePng(byte[] bytes, string name, string sourceForErrors)
    {
      try
      {
        // ImageConversion.LoadImage is stripped from this game's Unity build, so decode ourselves.
        Color32[] pixels = PngDecoder.Decode(bytes, out int width, out int height);
        var tex = new Texture2D(width, height, TextureFormat.RGBA32, false) { name = name };
        tex.SetPixels32(pixels);
        tex.Apply();
        return Prepare(tex);
      }
      catch (Exception ex)
      {
        MelonLogger.Error($"[TinyLib] Could not decode PNG {sourceForErrors}: {ex.Message}");
        return MissingTexture();
      }
    }

    /// <summary>
    /// Builds a texture from rows of characters (first row = top of the image).
    /// Each character is looked up in the palette; '.' and ' ' are transparent.
    /// All rows must be the same length.
    /// </summary>
    public static Func<Texture2D> FromAscii(string name, Dictionary<char, Color32> palette, params string[] rows)
    {
      return () =>
      {
        int height = rows.Length;
        int width = rows[0].Length;
        var tex = new Texture2D(width, height, TextureFormat.RGBA32, false) { name = name };
        var pixels = new Color32[width * height];

        for (int row = 0; row < height; row++)
        {
          string line = rows[row];
          if (line.Length != width)
            throw new ArgumentException($"[TinyLib] Texture '{name}' row {row} is {line.Length} wide, expected {width}.");

          int y = height - 1 - row; // Unity textures start at the bottom row
          for (int x = 0; x < width; x++)
          {
            char c = line[x];
            Color32 color;
            if (c == '.' || c == ' ')
              color = new Color32(0, 0, 0, 0);
            else if (!palette.TryGetValue(c, out color))
              throw new ArgumentException($"[TinyLib] Texture '{name}' uses '{c}' which is not in the palette.");
            pixels[y * width + x] = color;
          }
        }

        tex.SetPixels32(pixels);
        tex.Apply();
        return Prepare(tex);
      };
    }

    /// <summary>
    /// Draws a texture onto a bigger transparent canvas, with its top-left corner at (x, y) counted
    /// from the canvas's top-left like in an image editor. Use it to line up a tree's top, trunk and
    /// shadow that were exported as separate, tightly cropped images.
    /// </summary>
    public static Func<Texture2D> OnCanvas(Func<Texture2D> source, int canvasWidth, int canvasHeight, int x, int y)
    {
      return () =>
      {
        Texture2D src = source();
        var tex = new Texture2D(canvasWidth, canvasHeight, TextureFormat.RGBA32, false) { name = src.name };
        var pixels = new Color32[canvasWidth * canvasHeight];
        Color32[] srcPixels = src.GetPixels32();
        for (int sy = 0; sy < src.height; sy++)
        for (int sx = 0; sx < src.width; sx++)
        {
          int cx = x + sx;
          int cy = canvasHeight - y - src.height + sy; // both bottom-up
          if (cx < 0 || cy < 0 || cx >= canvasWidth || cy >= canvasHeight) continue;
          pixels[cy * canvasWidth + cx] = srcPixels[sy * src.width + sx];
        }
        tex.SetPixels32(pixels);
        tex.Apply();
        return Prepare(tex);
      };
    }

    /// <summary>
    /// A copy of an item's icon (the game's or a mod's), by item id, e.g. a game item's GUID Id or
    /// "mypack.myitem". For icons made from the game's art, like an item with a badge drawn on
    /// (<see cref="Overlay"/>). Items are only known once the content is built, which is when
    /// TinyLib calls this. Unknown items give a blank texture and a warning.
    /// </summary>
    public static Func<Texture2D> FromItemIcon(string itemId)
    {
      return () =>
      {
        Item item = Content.FindItem(itemId);
        Sprite sprite = item == null ? null : (item.displaySpriteUI != null ? item.displaySpriteUI : item.displaySprite);
        if (sprite == null || sprite.texture == null)
        {
          Internal.Diag.Warning($"TextureSources.FromItemIcon: no item '{itemId}' with an icon; using a blank picture.");
          return Blank();
        }
        return Cut(sprite, ReadPixels(sprite.texture));
      };
    }

    /// <summary>A sprite's own part of its sheet, as a new texture. <paramref name="sheet"/> is ReadPixels of sprite.texture.</summary>
    internal static Texture2D Cut(Sprite sprite, Color32[] sheet)
    {
      Rect r = sprite.textureRect; // within the sheet, bottom-up like the pixels
      int w = Mathf.RoundToInt(r.width), h = Mathf.RoundToInt(r.height), x0 = Mathf.RoundToInt(r.x), y0 = Mathf.RoundToInt(r.y);
      var pixels = new Color32[w * h];
      for (int y = 0; y < h; y++)
        Array.Copy(sheet, (y0 + y) * sprite.texture.width + x0, pixels, y * w, w);
      var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { name = sprite.name };
      tex.SetPixels32(pixels);
      tex.Apply();
      return Prepare(tex);
    }

    /// <summary>
    /// <paramref name="over"/> drawn on top of <paramref name="under"/> (alpha blended), both lined up at
    /// their bottom-left corner; the result is <paramref name="under"/>'s size. E.g. a star badge
    /// on an item icon: Overlay(FromItemIcon(id), FromEmbedded(asm, "star.png")).
    /// </summary>
    public static Func<Texture2D> Overlay(Func<Texture2D> under, Func<Texture2D> over)
    {
      return () =>
      {
        Texture2D a = under(), b = over();
        Color32[] pa = ReadPixels(a), pb = ReadPixels(b);
        for (int y = 0; y < Math.Min(a.height, b.height); y++)
        for (int x = 0; x < Math.Min(a.width, b.width); x++)
        {
          Color32 top = pb[y * b.width + x];
          if (top.a == 0) continue;
          int i = y * a.width + x;
          Color32 bottom = pa[i];
          float t = top.a / 255f;
          pa[i] = new Color32((byte)(bottom.r + (top.r - bottom.r) * t), (byte)(bottom.g + (top.g - bottom.g) * t),
                              (byte)(bottom.b + (top.b - bottom.b) * t), (byte)Math.Max(bottom.a, top.a));
        }
        var tex = new Texture2D(a.width, a.height, TextureFormat.RGBA32, false) { name = a.name };
        tex.SetPixels32(pa);
        tex.Apply();
        return Prepare(tex);
      };
    }

    /// <summary>
    /// <paramref name="source"/> with every pixel's colour multiplied by <paramref name="tint"/> (alpha
    /// kept), e.g. a darker, browner copy of a game icon as a placeholder for a smoked version.
    /// </summary>
    public static Func<Texture2D> Tint(Func<Texture2D> source, Color tint)
    {
      return () =>
      {
        Texture2D a = source();
        Color32[] p = ReadPixels(a);
        for (int i = 0; i < p.Length; i++)
          p[i] = new Color32((byte)(p[i].r * tint.r), (byte)(p[i].g * tint.g), (byte)(p[i].b * tint.b), p[i].a);
        var tex = new Texture2D(a.width, a.height, TextureFormat.RGBA32, false) { name = a.name };
        tex.SetPixels32(p);
        tex.Apply();
        return Prepare(tex);
      };
    }

    /// <summary>
    /// All pixels of any texture (bottom row first), including the game's own: those usually
    /// aren't CPU-readable, so they are drawn into a RenderTexture and read back from there.
    /// Use it to copy game sprites (see TinyLib.UI.GameSkin).
    /// </summary>
    public static Color32[] ReadPixels(Texture2D tex)
    {
      if (tex.isReadable)
      {
        try { return tex.GetPixels32(); }
        catch { /* compressed formats: fall through to the GPU copy */ }
      }

      var rt = RenderTexture.GetTemporary(tex.width, tex.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
      RenderTexture previous = RenderTexture.active;
      try
      {
        Graphics.Blit(tex, rt);
        RenderTexture.active = rt;
        var copy = new Texture2D(tex.width, tex.height, TextureFormat.RGBA32, false);
        copy.ReadPixels(new Rect(0, 0, tex.width, tex.height), 0, 0);
        copy.Apply();
        Color32[] pixels = copy.GetPixels32();
        UnityEngine.Object.Destroy(copy);
        return pixels;
      }
      finally
      {
        RenderTexture.active = previous;
        RenderTexture.ReleaseTemporary(rt);
      }
    }

    /// <summary>A 1x1 transparent texture.</summary>
    public static Texture2D Blank()
    {
      var tex = new Texture2D(1, 1, TextureFormat.RGBA32, false) { name = "TinyLib_Blank" };
      tex.SetPixels32(new[] { new Color32(0, 0, 0, 0) });
      tex.Apply();
      return Prepare(tex);
    }

    /// <summary>"rrggbb" or "rrggbbaa", with or without '#'. (ColorUtility is stripped from this game.)</summary>
    public static Color32 Hex(string hex)
    {
      hex = hex.TrimStart('#');
      if (hex.Length != 6 && hex.Length != 8)
        throw new ArgumentException($"Bad colour '{hex}'");
      byte Part(int i) => Convert.ToByte(hex.Substring(i, 2), 16);
      return new Color32(Part(0), Part(2), Part(4), hex.Length == 8 ? Part(6) : (byte)255);
    }

    private static Texture2D Prepare(Texture2D tex)
    {
      tex.filterMode = FilterMode.Point;
      tex.wrapMode = TextureWrapMode.Clamp;
      tex.hideFlags = HideFlags.DontUnloadUnusedAsset;
      return tex;
    }

    private static Texture2D MissingTexture()
    {
      var tex = new Texture2D(16, 16, TextureFormat.RGBA32, false) { name = "TinyT_Missing" };
      var pixels = new Color32[16 * 16];
      for (int y = 0; y < 16; y++)
      for (int x = 0; x < 16; x++)
        pixels[y * 16 + x] = ((x / 4 + y / 4) % 2 == 0) ? new Color32(255, 0, 255, 255) : new Color32(0, 0, 0, 255);
      tex.SetPixels32(pixels);
      tex.Apply();
      return Prepare(tex);
    }
  }
}
