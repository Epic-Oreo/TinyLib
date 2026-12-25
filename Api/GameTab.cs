using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace TinyLib
{
  /// <summary>
  /// A tab in the game's bottom-right bar, beside the animals, shop, workers and inventory buttons:
  /// a button (a copy of the game's, left of the leftmost) that opens a panel in the game's side
  /// menu, which slides in and closes like the game's own tabs (opening one closes the others;
  /// Escape closes it). Add it in OnInitializeMelon; <c>build</c> fills the empty panel once per farm.
  /// </summary>
  public sealed class GameTab
  {
    public string Id { get; }

    /// <summary>The button's hover text.</summary>
    public string Title { get; }

    /// <summary>The panel, empty but for the game's background; null until the farm has loaded.</summary>
    public RectTransform Panel { get; private set; }

    public bool IsOpen { get; private set; }

    /// <summary>Opened (true) or closed (false).</summary>
    public event Action<bool> Toggled;

    private readonly Func<Texture2D> _icon;
    private readonly Action<GameTab> _build;
    private Image _button;
    private TMP_Text _textTemplate;
    private Manager _failedFor;

    private static readonly List<GameTab> Tabs = new List<GameTab>();
    private static bool _patched;

    private GameTab(string id, string title, Func<Texture2D> icon, Action<GameTab> build)
    {
      Id = id;
      Title = title;
      _icon = icon;
      _build = build;
    }

    /// <summary>
    /// Adds a tab. <paramref name="icon"/> is the whole button picture, like the game's (28 x 30
    /// pixels, background included); null uses a copy of the shop button's. Tabs line up leftwards in
    /// the order added.
    /// </summary>
    public static GameTab Add(string id, string title, Func<Texture2D> icon, Action<GameTab> build)
    {
      if (string.IsNullOrEmpty(id)) throw new ArgumentException("GameTab needs an id.");
      if (Tabs.Any(t => t.Id == id)) throw new ArgumentException($"GameTab '{id}' was already added.");
      var tab = new GameTab(id, title ?? id, icon, build);
      Tabs.Add(tab);
      Patch();
      return tab;
    }

    public void Open() { if (!IsOpen) Toggle(); }
    public void Close() { if (IsOpen) Toggle(); }

    public void Toggle()
    {
      Manager m = Manager.instance;
      if (m == null || Panel == null) return;
      if (!IsOpen) CloseOthers(m, ""); // the game's tabs, and ours through the postfix
      SetOpen(m, !IsOpen);
      GoldHeader.Invoke(m, new object[] { IsOpen }); // the money header at the panel's top, as the game's tabs show it
      CheckMenu(m); // slides the side menu in or out
    }

    // Positions: canvas units from the panel's top centre (x right, y up, so negative is down; the
    // panel is about 1080 wide, and the game's money header covers the top ~100). With a parent (a
    // card from AddCard), from the parent's centre instead.

    /// <summary>
    /// A line of text in the game's font, centred on <paramref name="at"/>. Light cream by default, as
    /// the game writes on its dark panels; dark on a card, as on the workers tab. Change it later with
    /// MachineUi.SetText / SetColor.
    /// </summary>
    public GameObject AddText(string text, Vector2 at, float size = 40f, Color? color = null, RectTransform parent = null)
    {
      if (Panel == null || _textTemplate == null) return null;
      TMP_Text t = Object.Instantiate(_textTemplate, Panel, false);
      t.gameObject.SetActive(true);
      t.name = "Text";
      Place(t.rectTransform, at, new Vector2(parent != null ? parent.rect.width - 20f : 1000f, size * 1.4f), parent);
      // Shrinks (to 60%) rather than spilling out of its box; give a text more lines with a taller box.
      t.enableAutoSizing = true;
      t.fontSizeMax = t.fontSize = size;
      t.fontSizeMin = size * 0.6f;
      t.alignment = TextAlignmentOptions.Center;
      t.color = color ?? (parent != null ? _cardTextColor : TextColor);
      t.raycastTarget = false; // labels never take clicks from the buttons under them
      t.SetText(text ?? "");
      return t.gameObject;
    }

    /// <summary>Makes a text from <see cref="AddText"/> left-aligned, starting at its x and <paramref name="width"/> wide.</summary>
    public static GameObject AlignLeft(GameObject text, float width)
    {
      TMP_Text t = text != null ? text.GetComponent<TMP_Text>() : null;
      if (t == null) return text;
      var r = t.rectTransform;
      r.pivot = new Vector2(0f, 0.5f);
      r.sizeDelta = new Vector2(width, r.sizeDelta.y);
      t.alignment = TextAlignmentOptions.Left;
      return text;
    }

    /// <summary>A cream card like one worker on the workers tab, to hold other parts (pass it as their parent).</summary>
    public RectTransform AddCard(Vector2 at, Vector2 size, RectTransform parent = null) =>
      AddLook("Card", _cardLook, at, size, parent);

    /// <summary>A dark square like the one behind a worker's portrait, e.g. behind an item icon.</summary>
    public RectTransform AddFrame(Vector2 at, Vector2 size, RectTransform parent = null) =>
      AddLook("Frame", _frameLook, at, size, parent);

    private RectTransform AddLook(string name, Image look, Vector2 at, Vector2 size, RectTransform parent)
    {
      if (Panel == null) return null;
      var ob = new GameObject(name, typeof(RectTransform), typeof(Image));
      var r = (RectTransform)ob.transform;
      Place(r, at, size, parent);
      Image image = ob.GetComponent<Image>();
      CopyLook(look, image);
      image.raycastTarget = false;
      return r;
    }

    private static void CopyLook(Image from, Image to)
    {
      if (from == null) return;
      to.sprite = from.sprite;
      to.type = from.type;
      to.color = from.color;
      to.pixelsPerUnitMultiplier = from.pixelsPerUnitMultiplier;
      to.fillCenter = from.fillCenter;
    }

    /// <summary>
    /// A grey button like a worker's task buttons, with a label (its only TMP_Text: MachineUi.SetText
    /// works). Show it as chosen with <see cref="SetChosen"/>.
    /// </summary>
    public GameObject AddButton(string label, Vector2 at, Vector2 size, Action onClick, float textSize = 30f, RectTransform parent = null)
    {
      if (Panel == null) return null;
      GameObject ob;
      if (_buttonLook != null)
      {
        ob = Object.Instantiate(_buttonLook.gameObject, Panel, false);
        foreach (Transform child in ob.transform) Object.Destroy(child.gameObject); // its task icon and check box
        foreach (var mb in ob.GetComponents<MonoBehaviour>())
          if (!(mb is Graphic) && !(mb is Selectable)) Object.DestroyImmediate(mb); // hover texts, translators
      }
      else ob = new GameObject("Button", typeof(RectTransform), typeof(Image), typeof(Button));
      ob.name = "Button";
      ob.SetActive(true);
      Place((RectTransform)ob.transform, at, size, parent);
      Button button = ob.GetComponent<Button>() ?? ob.AddComponent<Button>();
      button.onClick = new Button.ButtonClickedEvent();
      button.onClick.AddListener(() =>
      {
        try { onClick?.Invoke(); }
        catch (Exception ex) { Internal.Diag.Error($"Tab '{Id}': button '{label}' failed: {ex.GetType().Name}: {ex.Message}"); }
      });
      GameObject text = AddText(label, Vector2.zero, textSize, TextColor);
      if (text != null)
      {
        text.transform.SetParent(ob.transform, false);
        var tr = (RectTransform)text.transform;
        tr.anchorMin = Vector2.zero;
        tr.anchorMax = Vector2.one;
        tr.pivot = new Vector2(0.5f, 0.5f);
        tr.anchoredPosition = Vector2.zero;
        tr.offsetMin = tr.offsetMax = Vector2.zero;
      }
      return ob;
    }

    /// <summary>Marks a button from <see cref="AddButton"/> as the chosen one (the game's highlight colour, dark label) or not.</summary>
    public void SetChosen(GameObject button, bool chosen)
    {
      Image image = button != null ? button.GetComponent<Image>() : null;
      Manager m = Manager.instance;
      if (image == null || m == null) return;
      image.color = chosen ? m.ui_highlightedColor : (_buttonLook != null ? _buttonLook.color : m.ui_baseColor);
      TMP_Text label = button.GetComponentInChildren<TMP_Text>(true);
      if (label != null) label.color = chosen ? _cardTextColor : TextColor;
    }

    /// <summary>A picture (e.g. an item's icon, or null for none yet). Change it with Image.sprite.</summary>
    public Image AddImage(Sprite sprite, Vector2 at, Vector2 size, RectTransform parent = null)
    {
      if (Panel == null) return null;
      var ob = new GameObject("Image", typeof(RectTransform), typeof(Image));
      Place((RectTransform)ob.transform, at, size, parent);
      Image image = ob.GetComponent<Image>();
      image.sprite = sprite;
      image.preserveAspect = true;
      image.raycastTarget = false;
      image.enabled = sprite != null;
      return image;
    }

    private void Place(RectTransform r, Vector2 at, Vector2 size, RectTransform parent = null)
    {
      r.SetParent(parent != null ? parent : Panel, false);
      r.anchorMin = r.anchorMax = parent != null ? new Vector2(0.5f, 0.5f) : new Vector2(0.5f, 1f);
      r.pivot = new Vector2(0.5f, 0.5f);
      r.anchoredPosition = at;
      r.sizeDelta = size;
      r.localScale = Vector3.one;
    }

    // The workers tab's card (Manager.prefabLittleGuySlotObject), looked at once per farm for its look.
    private Image _cardLook, _frameLook, _buttonLook;
    private Color _cardTextColor = new Color32(0x3b, 0x35, 0x2e, 0xff);

    private void SampleWorkerCard(Manager m)
    {
      Transform slot = m.prefabLittleGuySlotObject != null ? m.prefabLittleGuySlotObject.transform : null;
      Image Find(string path) => slot != null ? slot.Find(path)?.GetComponent<Image>() : null;
      _cardLook = Find("Background");
      _frameLook = Find("Background/ImageBackground");
      _buttonLook = Find("Background/FocusGroup/FocusButtonsHolder/FocusButton_0");
      TMP_Text name = slot != null ? slot.Find("Background/NameText")?.GetComponent<TMP_Text>() : null;
      if (name != null) _cardTextColor = name.color;
      if (_cardLook == null || _frameLook == null || _buttonLook == null)
        Internal.Diag.Warning($"Tab '{Id}': the workers tab's card has changed; some parts use plain colours.");
    }

    // ---------- each farm: button and panel ----------

    internal static void Update()
    {
      Manager m = Manager.instance;
      if (m == null || Tabs.Count == 0 || m.shopButton == null) return;
      RectTransform left = m.animalButton != null && m.animalButton.gameObject.activeSelf ? m.animalButton.rectTransform : m.shopButton.rectTransform;
      float step = m.shopButton.rectTransform.anchoredPosition.x - m.littleGuyButton.rectTransform.anchoredPosition.x; // the game's spacing
      int shown = 0;
      foreach (GameTab tab in Tabs)
      {
        if (tab._button == null && tab._failedFor != m) tab.Create(m);
        if (tab._button == null) continue;
        // shortcut: the game moves its tools aside only when they reach its own leftmost button; fine at normal widths, else patch AdjustBottomMenuToolsInternal.
        tab._button.rectTransform.anchoredPosition = left.anchoredPosition + new Vector2(step * ++shown, 0f);
      }
    }

    private void Create(Manager m)
    {
      try
      {
        // Button: the animal button's copy, with only the parts that draw and hover.
        GameObject ob = Object.Instantiate(m.animalButton.gameObject, m.animalButton.transform.parent, false);
        ob.name = "TinyLib_Tab_" + Id;
        foreach (Transform child in ob.transform) child.gameObject.SetActive(false); // label and notification badge
        foreach (var tr in ob.GetComponents<Translator>()) Object.DestroyImmediate(tr);
        Button button = ob.GetComponent<Button>() ?? ob.AddComponent<Button>();
        button.onClick = new Button.ButtonClickedEvent();
        button.onClick.AddListener(Toggle);
        _button = ob.GetComponent<Image>();
        Sprite sprite = m.shopButton.sprite;
        Texture2D tex = _icon?.Invoke();
        if (tex != null)
        {
          tex.filterMode = FilterMode.Point;
          sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), m.shopButton.sprite.pixelsPerUnit);
          sprite.name = ob.name;
        }
        _button.sprite = sprite;
        _button.color = m.ui_baseColor;
        if (ob.GetComponent<ButtonHover>() is ButtonHover hover)
        {
          hover.hoverText = Title;
          hover.baseSprite = sprite;
          hover.swapSpriteOnHover = false;
        }
        ob.SetActive(true);

        // Panel: the animal menu's copy, emptied; one of its texts is kept hidden as the font template.
        GameObject panel = Object.Instantiate(m.animalMenuMain.gameObject, m.animalMenuMain.parent, false);
        panel.name = "TinyLib_TabPanel_" + Id;
        TMP_Text text = panel.GetComponentsInChildren<TMP_Text>(true).FirstOrDefault();
        if (text != null)
        {
          text.transform.SetParent(panel.transform, false);
          foreach (var tr in text.GetComponents<Translator>()) Object.DestroyImmediate(tr);
          text.gameObject.SetActive(false);
          _textTemplate = text;
        }
        foreach (Transform child in panel.transform.Cast<Transform>().ToList())
          if (child != text?.transform) Object.Destroy(child.gameObject);
        // The animal menu's own scripts (sorting, scrolling) would look for the slots just removed.
        foreach (var mb in panel.GetComponents<MonoBehaviour>())
          if (!(mb is Graphic) && !(mb is GraphicRaycaster)) Object.DestroyImmediate(mb);
        Panel = (RectTransform)panel.transform;
        SampleWorkerCard(m);
        IsOpen = false;
        Show(m, false);
        _build?.Invoke(this);
        Internal.Diag.Msg($"Added the '{Id}' tab to the game's bottom bar.");
      }
      catch (Exception ex)
      {
        _failedFor = m;
        Internal.Diag.Error($"Couldn't add the '{Id}' tab: {ex.GetType().Name}: {ex.Message}");
      }
    }

    // ---------- open and close, as the game does its tabs ----------

    private void SetOpen(Manager m, bool open)
    {
      IsOpen = open;
      Show(m, open);
      _button.color = open ? m.ui_highlightedColor : m.ui_baseColor;
      RectTransform highlight = Highlight(m);
      if (highlight != null && open)
      {
        highlight.gameObject.SetActive(true);
        highlight.SetParent(_button.transform);
        highlight.localScale = Vector3.one;
        highlight.SetAsFirstSibling();
        highlight.position = _button.transform.position;
      }
      else if (highlight != null && highlight.parent == _button.transform) highlight.gameObject.SetActive(false);
      try { Toggled?.Invoke(open); }
      catch (Exception ex) { Internal.Diag.Error($"Tab '{Id}': Toggled failed: {ex.GetType().Name}: {ex.Message}"); }
    }

    private void Show(Manager m, bool open)
    {
      GameObject ob = Panel.gameObject;
      if (ob.GetComponent<CanvasGroup>() is CanvasGroup group)
      {
        group.alpha = open ? 1 : 0;
        group.interactable = open;
        group.blocksRaycasts = open;
      }
      if (ob.GetComponent<Canvas>() is Canvas canvas) canvas.enabled = open;
      if (ob.activeSelf != open) ob.SetActive(open);
    }

    private static readonly HarmonyLib.AccessTools.FieldRef<Manager, RectTransform> Highlight =
      HarmonyLib.AccessTools.FieldRefAccess<Manager, RectTransform>("mainButtonHighlight");
    private static readonly HarmonyLib.AccessTools.FieldRef<Manager, bool> MenuOpenField =
      HarmonyLib.AccessTools.FieldRefAccess<Manager, bool>("menuOpen");
    private static readonly System.Reflection.MethodInfo CloseOtherMenus =
      HarmonyLib.AccessTools.Method(typeof(Manager), "CloseOtherMenus");
    private static readonly System.Reflection.MethodInfo GoldHeader =
      HarmonyLib.AccessTools.Method(typeof(Manager), "GoldHeaderGroupActiveCheck");
    private static readonly Color TextColor = new Color32(0xf1, 0xec, 0xdb, 0xff);
    private static readonly System.Reflection.MethodInfo CheckMenuMethod =
      HarmonyLib.AccessTools.Method(typeof(Manager), "CheckMenu");

    private static void CloseOthers(Manager m, string opening) => CloseOtherMenus.Invoke(m, new object[] { opening });
    private static void CheckMenu(Manager m) => CheckMenuMethod.Invoke(m, null);

    private static void Patch()
    {
      if (_patched) return;
      _patched = true;
      var harmony = new HarmonyLib.Harmony("TinyLib.GameTab");
      try
      {
        // Any game tab opening (or Escape, which passes "") closes ours; the game then slides the menu itself.
        harmony.Patch(CloseOtherMenus, postfix: new HarmonyLib.HarmonyMethod(typeof(GameTab), nameof(CloseOtherMenusPostfix)));
        // The game decides whether the side menu stays out from its own four tabs: count ours too.
        harmony.Patch(HarmonyLib.AccessTools.Method(typeof(Manager), "MenuOpen"),
                      postfix: new HarmonyLib.HarmonyMethod(typeof(GameTab), nameof(MenuOpenPostfix)));
      }
      catch (Exception ex)
      {
        Internal.Diag.Error($"Couldn't patch the game's tabs, so mod tabs may not close with them: {ex.GetType().Name}: {ex.Message}");
      }
    }

    private static void CloseOtherMenusPostfix(Manager __instance)
    {
      foreach (GameTab tab in Tabs)
        if (tab.IsOpen && tab._button != null) tab.SetOpen(__instance, false);
    }

    private static void MenuOpenPostfix(Manager __instance)
    {
      if (Tabs.Any(t => t.IsOpen)) MenuOpenField(__instance) = true;
    }
  }
}
