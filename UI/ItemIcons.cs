using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace TinyLib.UI
{
  /// <summary>
  /// Draws item pictures in the menus. GUI.DrawTexture is stripped from this game, and item sprites
  /// share sheets, so each one is copied into its own texture and drawn as a style's background.
  /// </summary>
  internal static class ItemIcons
  {
    private static readonly Dictionary<Sprite, Texture2D> Icons = new Dictionary<Sprite, Texture2D>();
    private static readonly Dictionary<Texture2D, Color32[]> Sheets = new Dictionary<Texture2D, Color32[]>();
    private static readonly GUIStyle Style = new GUIStyle();

    /// <summary>An item by its id or English name; null if there is none (or the game hasn't loaded them yet).</summary>
    public static Item Find(string idOrName)
    {
      IEnumerable<Item> items = SaveManager.allLoadedItemsFromResources;
      if (string.IsNullOrEmpty(idOrName) || items == null) return null;
      return items.FirstOrDefault(i => i != null && i.Id == idOrName)
             ?? items.FirstOrDefault(i => i != null && string.Equals(i.itemName, idOrName, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Takes a square of space in the layout and draws the item in it.</summary>
    public static void Layout(Item item, float size) =>
      Draw(GUILayoutUtility.GetRect(size, size, GUILayout.Width(size), GUILayout.Height(size)), item);

    /// <summary>Draws the item as large as fits in the middle of <paramref name="box"/>.</summary>
    public static void Draw(Rect box, Item item)
    {
      if (Event.current.type != EventType.Repaint || item == null) return;
      Texture2D icon = Get(item.displaySpriteUI != null ? item.displaySpriteUI : item.displaySprite);
      if (icon == null) return;
      float scale = Mathf.Min(box.width / icon.width, box.height / icon.height);
      float w = icon.width * scale, h = icon.height * scale;
      Style.normal.background = icon;
      Style.Draw(new Rect(box.x + (box.width - w) / 2f, box.y + (box.height - h) / 2f, w, h), false, false, false, false);
    }

    /// <summary>Frees the sheet copies. Call it after drawing: many icons come from the same few sheets.</summary>
    public static void ReleaseSheets() => Sheets.Clear();

    private static Texture2D Get(Sprite sprite)
    {
      if (sprite == null || sprite.texture == null) return null;
      if (Icons.TryGetValue(sprite, out Texture2D icon) && icon != null) return icon;
      if (!Sheets.TryGetValue(sprite.texture, out Color32[] sheet))
        Sheets[sprite.texture] = sheet = TextureSources.ReadPixels(sprite.texture);
      return Icons[sprite] = TextureSources.Cut(sprite, sheet);
    }
  }
}
