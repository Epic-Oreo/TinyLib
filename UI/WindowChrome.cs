using UnityEngine;

namespace TinyLib.UI
{
  /// <summary>
  /// Title bar pieces shared by every window: the close "x", an optional settings button ("C") on
  /// the left, and the drag strip.
  /// Call <see cref="TitleBar"/> first thing in a window function: the close button has to come
  /// before GUI.DragWindow, which otherwise takes the mouse-down over the whole title bar.
  /// </summary>
  public static class WindowChrome
  {
    private static GUISkin _styleFor;
    private static GUIStyle _closeStyle;

    /// <summary>Draws the close button and makes the title bar draggable. Returns true when "x" was clicked.</summary>
    public static bool TitleBar(float windowWidth) => TitleBar(windowWidth, false, out _);

    /// <summary>
    /// Like <see cref="TitleBar(float)"/>, plus a settings button ("C") at the top left when
    /// <paramref name="withCog"/> is set; <paramref name="cogClicked"/> says whether it was clicked.
    /// </summary>
    public static bool TitleBar(float windowWidth, bool withCog, out bool cogClicked)
    {
      bool game = IsGameSkin;
      int s = GameSkin.PixelScale;

      // Game skin: on the ends of the beige title bar (3 art px in, 9 art px tall).
      // Other skins: small squares in the ~20 px title strip.
      Rect close = game
        ? new Rect(windowWidth - 12 * s, 3 * s, 9 * s, 9 * s)
        : new Rect(windowWidth - 20f, 2f, 16f, 16f);

      bool clicked = GUI.Button(close, "x", CloseStyle(game));

      cogClicked = false;
      if (withCog)
      {
        Rect cog = game ? new Rect(3 * s, 3 * s, 9 * s, 9 * s) : new Rect(4f, 2f, 16f, 16f);
        cogClicked = GUI.Button(cog, "C", CloseStyle(game));
      }

      GUI.DragWindow(new Rect(0, 0, 10000, DragHeight));
      return clicked;
    }

    /// <summary>The draggable strip at the top of a window: the title bar of whichever skin is active.</summary>
    public static float DragHeight => Mathf.Max(20f, GUI.skin.window.padding.top);

    private static bool IsGameSkin => GUI.skin != null && GUI.skin.name == GameSkin.SkinName;

    private static GUIStyle CloseStyle(bool game)
    {
      if (_closeStyle != null && _styleFor == GUI.skin) return _closeStyle;
      _styleFor = GUI.skin;
      _closeStyle = new GUIStyle(GUI.skin.button)
      {
        alignment = TextAnchor.MiddleCenter,
        fontStyle = FontStyle.Bold,
        wordWrap = false,
        margin = new RectOffset(),
        overflow = new RectOffset(),
        // The game button texture has its shadow in the bottom 2 art px: keep the "x" on the face.
        padding = game ? new RectOffset(0, 0, 0, 2 * GameSkin.PixelScale) : new RectOffset(0, 0, 0, 1),
        fontSize = game ? 16 : 11,
      };
      return _closeStyle;
    }
  }
}
