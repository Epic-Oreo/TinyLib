using UnityEngine;

namespace TinyLib.UI
{
  /// <summary>
  /// A GUILayout scroll view with our own scrollbar.
  ///
  /// Unity's IMGUI scrollbars can't be used in this game: the IMGUIModule we run on (missingLibs)
  /// calls UnityEngine.SystemClock from SliderHandler, and the game's stripped CoreModule doesn't
  /// have it. Every scrollbar throws a TypeLoadException, which stops the window drawing (so lists
  /// came out empty) and repeats every frame. So the scroll view is opened with GUIStyle.none
  /// scrollbars, which Unity skips entirely (mouse wheel scrolling still works), and the bar is
  /// drawn and dragged here using the skin's verticalScrollbar / verticalScrollbarThumb styles.
  /// </summary>
  public sealed class ScrollList
  {
    private const float MinThumb = 20f;

    private Vector2 _position;
    private float _contentHeight;
    private float _viewHeight;
    private bool _dragging;
    private float _dragGrabOffset;
    private bool _atEnd = true;

    /// <summary>
    /// Keep showing the newest content (like a chat or log): while scrolled to the bottom, the list
    /// stays at the bottom as content is added. Scrolling up stops it; scrolling back down resumes it.
    /// </summary>
    public bool FollowEnd { get; set; }

    /// <summary>How far down the content is scrolled (may be past the end until Unity clamps it).</summary>
    public float ScrollY => _position.y;

    /// <summary>The visible height, from the last repaint (0 before the first).</summary>
    public float ViewHeight => _viewHeight;

    public void Begin()
    {
      GUILayout.BeginHorizontal();
      if (FollowEnd && _atEnd && !_dragging) _position.y = 1e9f; // Unity clamps it to the bottom
      _position = GUILayout.BeginScrollView(_position, false, false, GUIStyle.none, GUIStyle.none, GUI.skin.scrollView);
    }

    public void End()
    {
      // An empty marker after the content: its bottom is the content height.
      GUILayout.Space(0);
      if (Event.current.type == EventType.Repaint)
        _contentHeight = GUILayoutUtility.GetLastRect().yMax;
      GUILayout.EndScrollView(); // also handles the mouse wheel
      if (Event.current.type == EventType.Repaint)
        _viewHeight = GUILayoutUtility.GetLastRect().height;

      GUIStyle track = GUI.skin.verticalScrollbar;
      float width = track.fixedWidth > 0 ? track.fixedWidth : 12f;
      Rect bar = GUILayoutUtility.GetRect(width, width, 0f, 100000f, GUILayout.Width(width), GUILayout.ExpandHeight(true));
      GUILayout.EndHorizontal();

      DrawBar(bar, track, GUI.skin.verticalScrollbarThumb);
    }

    private void DrawBar(Rect bar, GUIStyle trackStyle, GUIStyle thumbStyle)
    {
      float maxScroll = Mathf.Max(0f, _contentHeight - _viewHeight);
      _position.y = Mathf.Clamp(_position.y, 0f, maxScroll);
      if (Event.current.type == EventType.Repaint) _atEnd = _position.y >= maxScroll - 2f;
      if (maxScroll <= 0f || bar.height <= 0f)
      {
        _dragging = false;
        return; // everything fits: no bar, like Unity's default
      }

      float thumbHeight = Mathf.Max(MinThumb, bar.height * _viewHeight / _contentHeight);
      float travel = bar.height - thumbHeight;
      var thumb = new Rect(bar.x, bar.y + travel * (_position.y / maxScroll), bar.width, thumbHeight);

      int id = GUIUtility.GetControlID(FocusType.Passive);
      Event e = Event.current;
      switch (e.GetTypeForControl(id))
      {
        case EventType.MouseDown:
          if (e.button == 0 && bar.Contains(e.mousePosition))
          {
            // Grab the thumb where it was clicked, or centre it on the click when clicking the track.
            _dragGrabOffset = thumb.Contains(e.mousePosition) ? e.mousePosition.y - thumb.y : thumbHeight / 2f;
            _dragging = true;
            GUIUtility.hotControl = id;
            ScrollTo(e.mousePosition.y, bar, travel, maxScroll);
            e.Use();
          }
          break;
        case EventType.MouseDrag:
          if (_dragging && GUIUtility.hotControl == id)
          {
            ScrollTo(e.mousePosition.y, bar, travel, maxScroll);
            e.Use();
          }
          break;
        case EventType.MouseUp:
          if (GUIUtility.hotControl == id)
          {
            GUIUtility.hotControl = 0;
            e.Use();
          }
          _dragging = false;
          break;
        case EventType.Repaint:
          bool hover = thumb.Contains(e.mousePosition) || _dragging;
          trackStyle.Draw(bar, false, false, false, false);
          thumbStyle.Draw(thumb, hover, _dragging, false, false);
          break;
      }
    }

    private void ScrollTo(float mouseY, Rect bar, float travel, float maxScroll)
    {
      float t = travel <= 0f ? 0f : Mathf.Clamp01((mouseY - _dragGrabOffset - bar.y) / travel);
      _position.y = t * maxScroll;
    }
  }
}
