using System;
using MelonLoader;
using UnityEngine;

namespace TinyLib.UI
{
  /// <summary>
  /// Keeps the mouse cursor visible over the mod's windows.
  ///
  /// The game hides the system cursor and draws its own as a UI Image (CursorHandler.cursorUISpr,
  /// placed at the mouse on a screen-space canvas). IMGUI windows draw after the game's UI, so they
  /// cover it. While the mouse is over one of our windows this switches on Unity's software cursor
  /// (drawn last, above IMGUI) using the game's own arrow sprite at the same on-screen size and
  /// hotspot. When the mouse leaves, it hands the cursor back to the game.
  /// </summary>
  internal static class MenuCursor
  {
    private static readonly MelonLogger.Instance Log = new MelonLogger.Instance("TinyLib");

    private static bool _active;
    private static Texture2D _texture;
    private static Vector2 _hotspot;
    private static int _builtForHeight;
    private static bool _failed;

    /// <summary>Call once per OnGUI with whether the mouse is over one of our windows.</summary>
    public static void Update(bool overMenu)
    {
      if (overMenu)
      {
        if (!Build()) return;
        // Set every frame: the game may change the cursor (e.g. its own hardware cursors) meanwhile.
        if (!_active || !Cursor.visible)
        {
          Cursor.SetCursor(_texture, _hotspot, CursorMode.ForceSoftware);
          Cursor.visible = true;
          _active = true;
        }
      }
      else if (_active)
      {
        // Back to how the game keeps it over the farm: no system cursor, its UI cursor instead.
        Cursor.SetCursor(null, Vector2.zero, CursorMode.Auto);
        Cursor.visible = false;
        _active = false;
      }
    }

    /// <summary>The game's arrow, scaled to the size the game currently draws it. Rebuilt if that size changes.</summary>
    private static bool Build()
    {
      if (_failed) return false;
      CursorHandler handler = CursorHandler.instance;
      if (handler == null || handler.baseCursor == null || handler.cursorUISpr == null) return _texture != null;

      try
      {
        Sprite sprite = handler.baseCursor;
        RectTransform rt = handler.cursorUISpr.rectTransform;
        var corners = new Vector3[4];
        rt.GetWorldCorners(corners); // screen pixels: the cursor canvas is placed in screen space
        float shownHeight = Mathf.Abs(corners[1].y - corners[0].y);
        int spriteHeight = Mathf.RoundToInt(sprite.rect.height);
        int scale = shownHeight > 1f && spriteHeight > 0 ? Mathf.Clamp(Mathf.RoundToInt(shownHeight / spriteHeight), 1, 8) : 2;
        int targetHeight = spriteHeight * scale;
        if (_texture != null && targetHeight == _builtForHeight) return true;

        Rect r = sprite.textureRect;
        int w = Mathf.RoundToInt(r.width), h = Mathf.RoundToInt(r.height);
        Color32[] all = TextureSources.ReadPixels(sprite.texture);
        int tw = sprite.texture.width, x0 = Mathf.RoundToInt(r.x), y0 = Mathf.RoundToInt(r.y);

        int W = w * scale, H = h * scale;
        var pixels = new Color32[W * H];
        for (int y = 0; y < H; y++)
        for (int x = 0; x < W; x++)
          pixels[y * W + x] = all[(y0 + y / scale) * tw + x0 + x / scale];

        if (_texture != null) UnityEngine.Object.Destroy(_texture);
        _texture = new Texture2D(W, H, TextureFormat.RGBA32, false)
        {
          name = "TinyT_MenuCursor", filterMode = FilterMode.Point, hideFlags = HideFlags.HideAndDontSave,
        };
        _texture.SetPixels32(pixels);
        _texture.Apply();

        // The game puts the image's pivot on the mouse, so the pivot is the hotspot (from the top-left).
        Vector2 pivot = sprite.pivot / new Vector2(sprite.rect.width, sprite.rect.height);
        _hotspot = new Vector2(pivot.x * W, (1f - pivot.y) * H);
        _builtForHeight = targetHeight;
        _active = false; // apply the new texture
        return true;
      }
      catch (Exception ex)
      {
        _failed = true;
        Log.Warning("Couldn't copy the game's cursor for the menus: " + ex.Message);
        return false;
      }
    }
  }
}
