using System;
using System.Linq;
using MelonLoader;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TinyLib.UI
{
  /// <summary>
  /// An IMGUI skin built from the game's own UI sprites, so the mod menu looks like the game's menus.
  ///
  /// The game draws nearly every panel and button with one 16x16 white rounded sprite,
  /// "PixelUIMain" (3 px border), tinted per use, and checkboxes with "UI_2_0". Buttons sit on a
  /// darker copy of themselves as a drop shadow. Text is Liberation Sans Bold, which is also Unity's
  /// built-in IMGUI font, so only bold needs setting. (Found with the Dev Tools UI dump, 2026-11-23.)
  ///
  /// The sprites are tinted and layered into small textures once, then scaled up by
  /// <see cref="PixelScale"/> with point filtering so the pixel art stays crisp.
  /// </summary>
  public static class GameSkin
  {
    private static readonly MelonLogger.Instance Log = new MelonLogger.Instance("TinyLib");

    /// <summary>Screen pixels per art pixel.</summary>
    public const int PixelScale = 3;

    /// <summary>GUISkin.name of the built skin, so other code can tell it's active.</summary>
    public const string SkinName = "TinyT Game Skin";

    private const int FontSize = 15;

    // The game's palette (tints from the UI dump).
    private static readonly Color32 Dark = Hex("1c1c1c");
    private static readonly Color32 Cream = Hex("f1ecdb");
    private static readonly Color32 Beige = Hex("ddd4b3");
    private static readonly Color32 Tan = Hex("beb38c");
    private static readonly Color32 Shadow = Hex("766d4b");
    private static readonly Color32 HoverYellow = Hex("ffe6a0");
    private static readonly Color32 Gold = Hex("ffc02a");
    private static readonly Color32 FieldWhite = Hex("fffcf2");

    private static GUISkin _skin;
    private static bool _failed;
    private static float _nextTry;

    /// <summary>
    /// The skin, or null if the game's UI sprites aren't loaded yet (it retries every 2 s) or
    /// building failed. Call from OnGUI: it copies GUI.skin, which only works there.
    /// </summary>
    public static GUISkin Get()
    {
      if (_skin != null || _failed) return _skin;
      if (Time.unscaledTime < _nextTry) return null;
      _nextTry = Time.unscaledTime + 2f;

      try
      {
        Sprite main = FindSprite("PixelUIMain", 16, 16);
        Sprite box = FindSprite("UI_2_0", 16, 16);
        if (main == null || box == null) return null; // not loaded yet, e.g. very early start-up
        _skin = Build(new Art(main), new Art(box));
        Log.Msg("Game-style menu skin built from the game's UI sprites.");
      }
      catch (Exception ex)
      {
        _failed = true;
        Log.Error("Couldn't build the game-style menu skin; using the default look. " + Commands.Describe(ex));
      }
      return _skin;
    }

    private static Sprite FindSprite(string name, int width, int height) =>
      Resources.FindObjectsOfTypeAll<Sprite>()
        .FirstOrDefault(s => s != null && s.name == name && s.texture != null
                             && Mathf.RoundToInt(s.rect.width) == width && Mathf.RoundToInt(s.rect.height) == height);

    // ============================================================================================
    // Styles
    // ============================================================================================

    private static GUISkin Build(Art main, Art box)
    {
      const int S = PixelScale;
      GUISkin skin = Object.Instantiate(GUI.skin);
      skin.name = SkinName;
      skin.hideFlags = HideFlags.HideAndDontSave;

      // ---- Window: dark outline, cream panel, beige title bar (stretches sideways only) ----
      var win = new Canvas(24, 32);
      win.Draw(main, 0, 0, 24, 32, Dark);
      win.Draw(main, 1, 1, 22, 30, Cream);
      win.Draw(main, 3, 3, 18, 9, Beige);
      int titleTop = 14 * S + 4;
      skin.window = Text(new GUIStyle(skin.window), Dark, TextAnchor.UpperCenter);
      skin.window.fontSize = FontSize + 2;
      SetAll(skin.window, win.ToTexture("window"));
      skin.window.border = Scaled(6, 6, 14, 6);
      skin.window.padding = new RectOffset(6 * S, 6 * S, titleTop, 6 * S);
      skin.window.overflow = new RectOffset();
      // GUI.Window draws the title inside the padding; move it up into the title bar.
      skin.window.contentOffset = new Vector2(0, 3 * S + (9 * S - LineHeight(FontSize + 2)) / 2f - titleTop);

      // ---- Box: a panel without the title bar ----
      var panel = new Canvas(16, 16);
      panel.Draw(main, 0, 0, 16, 16, Dark);
      panel.Draw(main, 1, 1, 14, 14, Cream);
      skin.box = Text(new GUIStyle(skin.box), Dark, TextAnchor.UpperCenter);
      SetAll(skin.box, panel.ToTexture("box"));
      skin.box.border = Scaled(4, 4, 4, 4);
      skin.box.padding = new RectOffset(4 * S, 4 * S, 4 * S, 4 * S);

      // ---- Button: tan face on a darker shadow 2 px below; pressed = face moved onto the shadow ----
      Texture2D ButtonTex(Color32 face, bool pressed, string name)
      {
        var c = new Canvas(16, 18);
        c.Draw(main, 0, 2, 16, 16, Shadow);
        c.Draw(main, 0, pressed ? 2 : 0, 16, 16, face);
        return c.ToTexture(name);
      }
      skin.button = Text(new GUIStyle(skin.button), Dark, TextAnchor.MiddleCenter);
      skin.button.normal.background = ButtonTex(Tan, false, "button");
      skin.button.hover.background = ButtonTex(HoverYellow, false, "button_hover");
      skin.button.focused.background = skin.button.normal.background;
      skin.button.active.background = ButtonTex(Tan, true, "button_pressed");
      skin.button.onNormal.background = ButtonTex(Beige, true, "button_on");
      skin.button.onHover.background = ButtonTex(HoverYellow, true, "button_on_hover");
      skin.button.onActive.background = skin.button.active.background;
      skin.button.onFocused.background = skin.button.onNormal.background;
      SetTextColor(skin.button, Dark);
      skin.button.border = Scaled(3, 3, 3, 5);
      skin.button.padding = new RectOffset(4 * S, 4 * S, 2 * S, 4 * S); // extra bottom = the shadow
      skin.button.margin = new RectOffset(S, S, S, S);
      skin.button.overflow = new RectOffset();
      skin.button.wordWrap = true;

      // ---- Label ----
      skin.label = Text(new GUIStyle(skin.label), Dark, TextAnchor.UpperLeft);
      skin.label.wordWrap = true;
      skin.label.padding = new RectOffset(S, S, S, S);

      // ---- Text field: dark outline, near-white inside; gold outline when typing ----
      Texture2D FieldTex(Color32 outline, string name)
      {
        var c = new Canvas(16, 16);
        c.Draw(main, 0, 0, 16, 16, outline);
        c.Draw(main, 1, 1, 14, 14, FieldWhite);
        return c.ToTexture(name);
      }
      skin.textField = Text(new GUIStyle(skin.textField), Dark, TextAnchor.MiddleLeft);
      skin.textField.normal.background = FieldTex(Dark, "field");
      skin.textField.hover.background = skin.textField.normal.background;
      skin.textField.focused.background = FieldTex(Gold, "field_focused");
      skin.textField.active.background = skin.textField.focused.background;
      SetTextColor(skin.textField, Dark);
      skin.textField.border = Scaled(4, 4, 4, 4);
      skin.textField.padding = new RectOffset(3 * S, 3 * S, 2 * S, 2 * S);
      skin.textField.overflow = new RectOffset();
      skin.settings.cursorColor = Dark;
      skin.settings.selectionColor = new Color32(255, 192, 42, 140);

      // ---- Toggle: the game's small box; the checkbox sits in the unstretched left border ----
      Texture2D ToggleTex(Color32 outline, Color32? check, string name)
      {
        var c = new Canvas(9, 7); // 7x7 box + 2 transparent columns that stretch behind the label
        c.Draw(box, 0, 0, 7, 7, outline, 2);
        c.Draw(box, 1, 1, 5, 5, Cream, 2);
        if (check.HasValue) c.Draw(box, 2, 2, 3, 3, check.Value, 1);
        return c.ToTexture(name);
      }
      skin.toggle = Text(new GUIStyle(skin.toggle), Dark, TextAnchor.MiddleLeft);
      skin.toggle.normal.background = ToggleTex(Dark, null, "toggle");
      skin.toggle.hover.background = ToggleTex(Shadow, null, "toggle_hover");
      skin.toggle.active.background = skin.toggle.hover.background;
      skin.toggle.focused.background = skin.toggle.normal.background;
      skin.toggle.onNormal.background = ToggleTex(Dark, Gold, "toggle_on");
      skin.toggle.onHover.background = ToggleTex(Shadow, Gold, "toggle_on_hover");
      skin.toggle.onActive.background = skin.toggle.onHover.background;
      skin.toggle.onFocused.background = skin.toggle.onNormal.background;
      SetTextColor(skin.toggle, Dark);
      skin.toggle.border = Scaled(7, 1, 0, 0);
      skin.toggle.fixedHeight = 7 * S;
      skin.toggle.padding = new RectOffset(7 * S + 6, 0, 0, 0);
      skin.toggle.margin = new RectOffset(S, S, 2 * S, 2 * S);
      skin.toggle.overflow = new RectOffset();
      skin.toggle.contentOffset = Vector2.zero;
      skin.toggle.wordWrap = false;

      // ---- Scrollbars: beige track, darker thumb, no arrow buttons ----
      var track = new Canvas(6, 16);
      track.Draw(main, 0, 0, 6, 16, Beige);
      var thumb = new Canvas(6, 16);
      thumb.Draw(main, 0, 0, 6, 16, Shadow);
      var thumbHover = new Canvas(6, 16);
      thumbHover.Draw(main, 0, 0, 6, 16, Dark);
      Texture2D trackTex = track.ToTexture("scroll_track"), thumbTex = thumb.ToTexture("scroll_thumb"),
                thumbHoverTex = thumbHover.ToTexture("scroll_thumb_hover");

      skin.verticalScrollbar = Plain(trackTex, 6 * S, 0, Scaled(3, 3, 3, 3));
      skin.verticalScrollbar.margin = new RectOffset(S, 0, 0, 0);
      skin.verticalScrollbarThumb = Plain(thumbTex, 6 * S, 0, Scaled(3, 3, 3, 3));
      skin.verticalScrollbarThumb.hover.background = thumbHoverTex;
      skin.verticalScrollbarThumb.active.background = thumbHoverTex;
      skin.horizontalScrollbar = Plain(trackTex, 0, 6 * S, Scaled(3, 3, 3, 3));
      skin.horizontalScrollbarThumb = Plain(thumbTex, 0, 6 * S, Scaled(3, 3, 3, 3));
      skin.horizontalScrollbarThumb.hover.background = thumbHoverTex;
      skin.verticalScrollbarUpButton = Hidden();
      skin.verticalScrollbarDownButton = Hidden();
      skin.horizontalScrollbarLeftButton = Hidden();
      skin.horizontalScrollbarRightButton = Hidden();
      // Keep the default scroll view's layout settings (it must stretch to fill the window), minus any background.
      skin.scrollView = new GUIStyle(skin.scrollView);
      foreach (var state in States(skin.scrollView)) state.background = null;

      return skin;
    }

    private static GUIStyle Text(GUIStyle style, Color color, TextAnchor anchor)
    {
      style.font = null; // the built-in font (LegacyRuntime = Liberation Sans, the game's font)
      style.fontSize = FontSize;
      style.fontStyle = FontStyle.Bold;
      style.alignment = anchor;
      style.richText = true;
      SetTextColor(style, color);
      return style;
    }

    private static void SetTextColor(GUIStyle s, Color c)
    {
      foreach (var state in States(s)) state.textColor = c;
    }

    private static void SetAll(GUIStyle s, Texture2D tex)
    {
      foreach (var state in States(s)) state.background = tex;
    }

    private static GUIStyleState[] States(GUIStyle s) =>
      new[] { s.normal, s.hover, s.active, s.focused, s.onNormal, s.onHover, s.onActive, s.onFocused };

    private static GUIStyle Plain(Texture2D tex, float fixedWidth, float fixedHeight, RectOffset border)
    {
      var s = new GUIStyle { border = border, fixedWidth = fixedWidth, fixedHeight = fixedHeight };
      s.normal.background = tex;
      return s;
    }

    private static GUIStyle Hidden() => new GUIStyle { fixedWidth = 0.001f, fixedHeight = 0.001f };

    private static RectOffset Scaled(int left, int right, int top, int bottom) =>
      new RectOffset(left * PixelScale, right * PixelScale, top * PixelScale, bottom * PixelScale);

    private static float LineHeight(int fontSize) => Mathf.Ceil(fontSize * 1.15f);

    private static Color32 Hex(string hex) =>
      new Color32(Convert.ToByte(hex.Substring(0, 2), 16), Convert.ToByte(hex.Substring(2, 2), 16),
                  Convert.ToByte(hex.Substring(4, 2), 16), 255);

    // ============================================================================================
    // Pixel work
    // ============================================================================================

    /// <summary>A game sprite's pixels, top row first, and its 9-slice border.</summary>
    private sealed class Art
    {
      public readonly Color32[] Pixels;
      public readonly int Width, Height, Border;

      public Art(Sprite sprite)
      {
        Rect r = sprite.textureRect;
        Width = Mathf.RoundToInt(r.width);
        Height = Mathf.RoundToInt(r.height);
        Border = Mathf.RoundToInt(sprite.border.x);
        Color32[] all = TextureSources.ReadPixels(sprite.texture);
        int tw = sprite.texture.width, x0 = Mathf.RoundToInt(r.x), y0 = Mathf.RoundToInt(r.y);
        Pixels = new Color32[Width * Height];
        for (int y = 0; y < Height; y++)
          Array.Copy(all, (y0 + Height - 1 - y) * tw + x0, Pixels, y * Width, Width); // flip to top-first
      }
    }

    /// <summary>A small image built from tinted, 9-sliced game sprites. Coordinates from the top-left.</summary>
    private sealed class Canvas
    {
      private readonly Color32[] _px;
      private readonly int _w, _h;

      public Canvas(int width, int height)
      {
        _w = width;
        _h = height;
        _px = new Color32[width * height];
      }

      /// <summary>Draws <paramref name="art"/> stretched (9-slice) into the rect, tinted, alpha-blended.</summary>
      public void Draw(Art art, int x, int y, int w, int h, Color32 tint, int border = -1)
      {
        int b = border >= 0 ? border : art.Border;
        for (int ty = 0; ty < h; ty++)
        for (int tx = 0; tx < w; tx++)
        {
          int cx = x + tx, cy = y + ty;
          if (cx < 0 || cy < 0 || cx >= _w || cy >= _h) continue;
          Color32 s = art.Pixels[Slice(ty, h, art.Height, b) * art.Width + Slice(tx, w, art.Width, b)];
          var src = new Color32((byte)(s.r * tint.r / 255), (byte)(s.g * tint.g / 255), (byte)(s.b * tint.b / 255),
                                (byte)(s.a * tint.a / 255));
          _px[cy * _w + cx] = Over(src, _px[cy * _w + cx]);
        }
      }

      /// <summary>Which source pixel a target pixel samples: corners 1:1, the middle stretched.</summary>
      private static int Slice(int t, int target, int source, int border)
      {
        int b = Math.Min(border, Math.Min(target / 2, source / 2));
        if (t < b) return t;
        if (t >= target - b) return source - (target - t);
        int middleSource = source - 2 * b, middleTarget = target - 2 * b;
        return b + (middleTarget <= 0 ? 0 : (t - b) * middleSource / middleTarget);
      }

      private static Color32 Over(Color32 src, Color32 dst)
      {
        if (src.a == 255 || dst.a == 0) return src;
        if (src.a == 0) return dst;
        float sa = src.a / 255f, da = dst.a / 255f, oa = sa + da * (1 - sa);
        byte Mix(byte s, byte d) => (byte)Mathf.RoundToInt((s * sa + d * da * (1 - sa)) / oa);
        return new Color32(Mix(src.r, dst.r), Mix(src.g, dst.g), Mix(src.b, dst.b), (byte)Mathf.RoundToInt(oa * 255));
      }

      /// <summary>Scaled up by PixelScale (nearest), point filtered, bottom row first as Unity wants.</summary>
      public Texture2D ToTexture(string name)
      {
        int s = PixelScale, w = _w * s, h = _h * s;
        var pixels = new Color32[w * h];
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
          pixels[(h - 1 - y) * w + x] = _px[(y / s) * _w + x / s];
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
        {
          name = "TinyT_" + name, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp,
          hideFlags = HideFlags.HideAndDontSave,
        };
        tex.SetPixels32(pixels);
        tex.Apply();
        return tex;
      }
    }
  }
}
