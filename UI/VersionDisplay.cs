using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TinyLib.UI
{
  /// <summary>
  /// Mod versions on the main menu, in their own text box in the top-left corner. (Under the game's
  /// own version, Manager.versionTextMainMenu, there's no room: the screen edge cuts the lines off.)
  /// Styled from the game's version text and shown and faded with it. Each mod adds its line once:
  /// <code>VersionDisplay.Add("MyMod", "1.2.0");</code>  shows "MyMod v 1.2.0". TinyLib adds its own.
  /// Under the lines, a "Mods (n)" button opens the mods list (TinyUI.Mods).
  /// </summary>
  public static class VersionDisplay
  {
    private static readonly List<string> Lines = new List<string>();
    private static TMP_Text _source, _box;
    private static CanvasGroup _sourceGroup, _boxGroup, _buttonGroup;
    private static TMP_Text _button;

    public static void Add(string name, string version)
    {
      Lines.Add($"{name} v {version}");
      if (_box != null)
      {
        _box.text = string.Join("\n", Lines);
        PlaceButton();
      }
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
      if (_button == null) return;
      if (_button.gameObject.activeSelf != show) _button.gameObject.SetActive(show);
      if (show && _sourceGroup != null)
      {
        _buttonGroup.alpha = _sourceGroup.alpha;
        _buttonGroup.interactable = _buttonGroup.blocksRaycasts = _sourceGroup.alpha > 0.5f; // not while faded out
      }
      string label = $"[ Mods ({MelonLoader.MelonBase.RegisteredMelons.Count}) ]";
      if (_button.text != label) _button.text = label;
    }

    private static void Build(TMP_Text source)
    {
      _source = source;
      Canvas canvas = source.canvas != null ? source.canvas.rootCanvas : null;
      if (canvas == null) return;
      if (_box != null) Object.Destroy(_box.gameObject);
      if (_button != null) Object.Destroy(_button.gameObject);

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
      BuildButton(canvas, text);
      PlaceButton();
    }

    /// <summary>A clickable line in the same style, its own object so the version box stays click-through.</summary>
    private static void BuildButton(Canvas canvas, TMP_Text style)
    {
      var go = new GameObject("TinyLib Mods Button", typeof(RectTransform));
      go.transform.SetParent(canvas.transform, false);
      var rt = (RectTransform)go.transform;
      rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
      rt.sizeDelta = new Vector2(300f, style.fontSize * 1.4f);

      var text = go.AddComponent<TextMeshProUGUI>();
      text.font = style.font;
      text.fontSharedMaterial = style.fontSharedMaterial;
      text.color = style.color;
      text.fontSize = style.fontSize;
      text.alignment = TextAlignmentOptions.TopLeft;
      text.textWrappingMode = TextWrappingModes.NoWrap;
      text.raycastTarget = true; // the click area

      var button = go.AddComponent<Button>();
      button.targetGraphic = text;
      button.onClick.AddListener(() => TinyUI.Mods.Toggle());

      _buttonGroup = go.AddComponent<CanvasGroup>();
      _button = text;
    }

    /// <summary>Just under the version lines (their height changes as mods add lines).</summary>
    private static void PlaceButton()
    {
      if (_box == null || _button == null) return;
      ((RectTransform)_button.transform).anchoredPosition = new Vector2(16f, -12f - _box.preferredHeight - 4f);
    }
  }
}
