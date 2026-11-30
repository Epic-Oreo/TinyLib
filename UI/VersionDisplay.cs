using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace TinyLib.UI
{
  /// <summary>
  /// Mod versions on the main menu, in their own text box in the top-left corner. (Under the game's
  /// own version, Manager.versionTextMainMenu, there's no room: the screen edge cuts the lines off.)
  /// Styled from the game's version text and shown and faded with it. Each mod adds its line once:
  /// <code>VersionDisplay.Add("MyMod", "1.2.0");</code>  shows "MyMod v 1.2.0". TinyLib adds its own.
  /// </summary>
  public static class VersionDisplay
  {
    private static readonly List<string> Lines = new List<string>();
    private static TMP_Text _source, _box;
    private static CanvasGroup _sourceGroup, _boxGroup;

    public static void Add(string name, string version)
    {
      Lines.Add($"{name} v {version}");
      if (_box != null) _box.text = string.Join("\n", Lines);
    }

    /// <summary>
    /// Every frame (TinyLibMod.OnUpdate). Cheap: an active check and an alpha copy; the box is only
    /// built again when the game makes a new menu (scene reload).
    /// </summary>
    internal static void Update()
    {
      if (Lines.Count == 0) return;
      var manager = Manager.instance;
      TMP_Text source = manager != null ? manager.versionTextMainMenu : null;
      if (source == null) return;
      if (_box == null || !ReferenceEquals(source, _source)) Build(source);
      if (_box == null) return;

      bool show = source.gameObject.activeInHierarchy;
      if (_box.gameObject.activeSelf != show) _box.gameObject.SetActive(show);
      if (show && _sourceGroup != null) _boxGroup.alpha = _sourceGroup.alpha;
    }

    private static void Build(TMP_Text source)
    {
      _source = source;
      Canvas canvas = source.canvas != null ? source.canvas.rootCanvas : null;
      if (canvas == null) return;
      if (_box != null) Object.Destroy(_box.gameObject);

      // A fresh text, not a copy of the game's object: whatever scripts sit on that (localisation…) can't rewrite ours.
      var go = new GameObject("TinyLib Versions", typeof(RectTransform));
      go.transform.SetParent(canvas.transform, false);
      var rt = (RectTransform)go.transform;
      rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
      rt.anchoredPosition = new Vector2(16f, -12f);
      rt.sizeDelta = new Vector2(900f, 400f);

      var text = go.AddComponent<TextMeshProUGUI>();
      text.font = source.font;
      text.fontSharedMaterial = source.fontSharedMaterial; // the game's outline/shadow
      text.color = source.color;
      text.fontSize = source.fontSize * 0.8f;
      text.alignment = TextAlignmentOptions.TopLeft; // grows downwards from the corner
      text.textWrappingMode = TextWrappingModes.NoWrap;
      text.raycastTarget = false;
      text.text = string.Join("\n", Lines);

      _boxGroup = go.AddComponent<CanvasGroup>();
      _boxGroup.interactable = false;
      _boxGroup.blocksRaycasts = false;
      _sourceGroup = source.GetComponentInParent<CanvasGroup>(); // the menu's fade
      _box = text;
    }
  }
}
