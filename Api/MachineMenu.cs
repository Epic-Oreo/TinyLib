using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace TinyLib
{
  /// <summary>
  /// A CustomMachineClass's menu: the cooking pot's menu panel (above the building, with its close
  /// button) emptied, for you to fill with the game's own text, button and item-slot styles.
  /// Positions are in menu units from the panel's centre (x right, y up); the panel starts
  /// 64 wide and 43 high, and an item slot is 17 across. Change elements later with MachineUi
  /// (SetText, SetSprite, SetColor) or SetActive.
  /// </summary>
  public sealed class MachineMenu
  {
    private readonly CustomMachineClass _machine;
    private readonly GameObject _window;      // the pot's ShowUI: shown/hidden
    private readonly RectTransform _panel;    // its background
    private readonly RectTransform _content;  // what mods add, sized like the panel
    private readonly GameObject _text, _button, _slot;
    private readonly System.Collections.Generic.List<Action> _buttons = new System.Collections.Generic.List<Action>();

    /// <summary>Runs the button added <paramref name="index"/>th (a joiner's press, on the host).</summary>
    internal void Press(int index)
    {
      if (index >= 0 && index < _buttons.Count) _buttons[index]();
    }

    internal MachineMenu(CustomMachineClass machine, GameObject window, RectTransform panel, RectTransform content,
                         GameObject text, GameObject button, GameObject slot)
    {
      _machine = machine;
      _window = window;
      _panel = panel;
      _content = content;
      _text = text;
      _button = button;
      _slot = slot;
    }

    /// <summary>The holder of everything added: add your own children to it.</summary>
    public GameObject Root => _content.gameObject;

    public bool IsOpen => _window.activeSelf;

    /// <summary>The panel's size in menu units. Grows from its centre.</summary>
    public Vector2 Size
    {
      get => _panel.rect.size;
      set
      {
        _panel.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, value.x);
        _panel.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, value.y);
        _content.sizeDelta = value;
      }
    }

    /// <summary>Raised when the menu opens (true) or closes (false).</summary>
    public event Action<bool> Toggled;

    public void Open() => Show(true);
    public void Close() => Show(false);
    public void Toggle() => Show(!IsOpen);

    private void Show(bool open)
    {
      if (open == IsOpen) return;
      _window.SetActive(open);
      Manager manager = Manager.instance;
      if (manager != null)
      {
        // So Escape closes it (TinyLib patches the game's close for custom machines).
        if (open) manager.ProductionBuildingMenuOpen(_machine, true);
        else if (HarmonyLib.Traverse.Create(manager).Field("productionBuildingOpen").GetValue<MonoBehaviour>() == _machine)
          manager.ProductionBuildingMenuOpen(_machine, false);
      }
      AudioManager audio = AudioManager.instance;
      if (audio != null) // through reflection: TinyLib doesn't reference Unity's audio module
      {
        string sound = open ? "cookingpot_open" : "cookingpot_close";
        object clip = HarmonyLib.Traverse.Create(audio).Field(sound).GetValue();
        PlaySound?.Invoke(audio, new[] { clip, 1.2f, sound, _machine.gameObject, null, false, false, 2f });
      }
      Toggled?.Invoke(open);
    }

    private static readonly System.Reflection.MethodInfo PlaySound =
      HarmonyLib.AccessTools.Method(typeof(AudioManager), "PlayAudio_SoundEffect");

    /// <summary>A line of text, centred on <paramref name="at"/>, <paramref name="size"/> menu units high.</summary>
    public GameObject AddText(string text, Vector2 at, float size = 5f)
    {
      GameObject ob = Add(_text, "Text", at);
      TMP_Text t = ob.GetComponent<TMP_Text>();
      t.enableAutoSizing = false;
      t.fontSize = size / Mathf.Max(0.0001f, ob.transform.localScale.y);
      t.textWrappingMode = TextWrappingModes.NoWrap;
      t.SetText(text ?? "");
      return ob;
    }

    /// <summary>A game-styled button with a label. <paramref name="size"/> defaults to the pot's "All" button (26.5 x 11).</summary>
    public GameObject AddButton(string label, Vector2 at, Action onClick, Vector2? size = null)
    {
      GameObject ob = Add(_button, "Button", at);
      if (size.HasValue) ((RectTransform)ob.transform).sizeDelta = size.Value;
      MachineUi.SetText(ob, label ?? "");
      OnClick(ob.GetComponent<Button>(), label, onClick);
      return ob;
    }

    private void OnClick(Button button, string what, Action onClick)
    {
      Action press = Register(what, onClick);
      button.onClick.AddListener(() => press());
    }

    /// <summary>Adds an action pressable by index and returns what presses it: on the host it runs, a joiner's goes to the host.</summary>
    private Action Register(string what, Action onClick)
    {
      int index = _buttons.Count;
      Action run = () =>
      {
        try { onClick?.Invoke(); }
        catch (Exception ex) { Internal.Diag.Error($"Machine '{_machine.Definition?.Id}': button '{what}' failed: {ex.GetType().Name}: {ex.Message}"); }
      };
      _buttons.Add(run);
      return () =>
      {
        Route(index);
        // Multi-select: the same press on each selected machine (same kind, so the same menu and indices).
        foreach (CustomMachineClass other in _selected)
          if (other != null && other != _machine && other.Menu != null) other.Menu.Route(index);
      };
    }

    // In multiplayer the host runs the farm: a joiner's press is sent there, and its result comes back with the machine's state.
    private void Route(int index)
    {
      if (ModNet.IsJoiner) Internal.ContentRegistry.SendMachineButton(_machine, index);
      else Press(index);
    }

    // ---------- multi-select: the game's "All" / "Connected" ----------

    private readonly System.Collections.Generic.List<CustomMachineClass> _selected = new System.Collections.Generic.List<CustomMachineClass>();
    private GameObject _selectAll, _selectConnected;

    /// <summary>
    /// The game's "All" and "Connected" buttons, side by side around <paramref name="at"/>. They select every
    /// machine of this kind (or those touching this one, through others of its kind); from then until the
    /// menu closes every press in this menu also goes to each selected machine. Selecting is per player.
    /// </summary>
    public void AddSelectButtons(Vector2 at, float width = 24f)
    {
      var size = new Vector2(width, 9f);
      _selectAll = Add(_button, "SelectAll", at + new Vector2(-width / 2f - 1f, 0f));
      _selectConnected = Add(_button, "SelectConnected", at + new Vector2(width / 2f + 1f, 0f));
      foreach (GameObject b in new[] { _selectAll, _selectConnected })
      {
        ((RectTransform)b.transform).sizeDelta = size;
        MachineUi.SetTextStyle(b, MachineUi.FontSize(b) * 0.6f);
      }
      // Local only, not through Register: a selection isn't sent to the host.
      _selectAll.GetComponent<Button>().onClick.AddListener(() => Select(false));
      _selectConnected.GetComponent<Button>().onClick.AddListener(() => Select(true));
      Toggled += open => { if (!open) ClearSelection(); };
      ShowSelection();
    }

    private void Select(bool connected)
    {
      Manager manager = Manager.instance;
      if (manager == null) return;
      ClearSelection();
      var tiles = new System.Collections.Generic.List<Vector2Int>();
      if (connected)
      {
        // Like the game's SelectConnectedProductionBuildings: spread over tiles holding a machine of this kind.
        var seen = new System.Collections.Generic.HashSet<Vector2Int> { _machine.Tile };
        var todo = new System.Collections.Generic.Queue<Vector2Int>(seen);
        while (todo.Count > 0)
        {
          Vector2Int t = todo.Dequeue();
          CustomMachineClass m = SameKindAt(manager, t);
          if (m == null) continue;
          tiles.Add(t);
          if (!_selected.Contains(m)) _selected.Add(m);
          foreach (Vector2Int d in new[] { new Vector2Int(-1, 0), new Vector2Int(1, 0), new Vector2Int(0, 1), new Vector2Int(0, -1) })
            if (seen.Add(t + d)) todo.Enqueue(t + d);
        }
      }
      else
      {
        foreach (CustomMachineClass m in Object.FindObjectsByType<CustomMachineClass>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
          if (m.Definition == _machine.Definition && m.Menu != null) { _selected.Add(m); tiles.Add(m.Tile); }
      }
      foreach (Vector2Int t in tiles)
        manager.multiSelectedProductionBuildingTilemap?.SetTile(new Vector3Int(t.x, t.y, 0), manager.highlightTile);
      ShowSelection();
    }

    private CustomMachineClass SameKindAt(Manager manager, Vector2Int t)
    {
      Transform b = manager.GetFarmTileAt(t.x, t.y)?.buildRef;
      CustomMachineClass m = b != null ? b.GetComponent<CustomMachineClass>() : null;
      return m != null && m.Definition == _machine.Definition && m.Menu != null ? m : null;
    }

    private void ClearSelection()
    {
      if (_selected.Count == 0) return;
      _selected.Clear();
      Manager.instance?.multiSelectedProductionBuildingTilemap?.ClearAllTiles();
      ShowSelection();
    }

    private void ShowSelection()
    {
      if (_selectAll == null) return;
      MachineUi.SetText(_selectAll, "All");
      MachineUi.SetText(_selectConnected, _selected.Count > 1 ? $"{_selected.Count} selected" : "Connected");
    }

    // ---------- item picker: the game's recipe grid, filled with any items ----------

    private static readonly System.Collections.Generic.List<GameObject> PickerTiles = new System.Collections.Generic.List<GameObject>();
    private static MachineMenu _pickerOwner;

    /// <summary>
    /// An item slot that opens the game's recipe grid (the popup other machines pick recipes from) listing
    /// <paramref name="choices"/>, for the player to pick one: <paramref name="onPick"/> runs with it (in
    /// multiplayer, on the host, like buttons). Only items the player has unlocked are listed. The list is
    /// fixed here; show the current choice with <see cref="SetItem"/>.
    /// </summary>
    public GameObject AddItemPicker(Item current, Vector2 at, System.Collections.Generic.IList<Item> choices, Action<Item> onPick)
    {
      var presses = new System.Collections.Generic.List<Action>();
      foreach (Item choice in choices) presses.Add(Register("pick " + (choice != null ? choice.name : "null"), () => onPick?.Invoke(choice)));

      GameObject ob = Add(_slot, "Picker", at);
      Button button = ob.GetComponent<Button>() ?? ob.AddComponent<Button>();
      button.transition = Selectable.Transition.None;
      button.onClick.AddListener(() => TogglePicker(ob, choices, presses)); // opening is local; only the pick is synced
      SetItem(ob, current);
      Toggled += open => { if (!open && _pickerOwner == this) RecipeGridSelector.instance?.DisableRecipeGrid(); };
      return ob;
    }

    private void TogglePicker(GameObject slot, System.Collections.Generic.IList<Item> choices, System.Collections.Generic.List<Action> presses)
    {
      RecipeGridSelector grid = RecipeGridSelector.instance;
      Manager manager = Manager.instance;
      if (grid == null || manager == null) return;
      bool wasMine = _pickerOwner == this && grid.parentRecipeHolderGrid.gameObject.activeSelf;
      grid.DisableRecipeGrid(); // also clears the previous picker's tiles (patch)
      if (wasMine) return;

      // Hide the game's tiles (it shows its own again next time it opens) and stop it refilling for its last machine.
      foreach (Transform child in grid.scrollableRect) child.gameObject.SetActive(false);
      HarmonyLib.Traverse.Create(grid).Field("lastTouchedBuilding").SetValue(null);

      var holder = new RecipeGridSelector.RecipeHolder();
      int shown = 0;
      Sprite current = slot.GetComponent<Image>()?.sprite; // the slot shows the current choice
      for (int i = 0; i < choices.Count; i++)
      {
        Item item = choices[i];
        if (item == null || !manager.allUnlockedItems.Contains(item)) continue;
        GameObject tile = Object.Instantiate(grid.prefabTile, grid.scrollableRect);
        tile.name = "TinyLib picker " + item.name;
        Sprite icon = item.displaySpriteUI != null ? item.displaySpriteUI : item.displaySprite;
        tile.transform.GetChild(1).GetComponent<Image>().sprite = icon;
        if (tile.GetComponent<Translator>() is Translator tr)
        {
          Manager.ReturnBaseNSecondaryTranslateKeys(item, out string baseKey, out string partTwo);
          tr.storeBaseKey = baseKey;
          tr.partTwoKey = partTwo;
          tr.ReloadKey();
        }
        Action press = presses[i];
        tile.GetComponent<Button>().onClick.AddListener(() =>
        {
          grid.DisableRecipeGrid();
          press();
        });
        PickerTiles.Add(tile);
        holder.obRef = tile;
        HarmonyLib.Traverse.Create(grid).Method("InternalMove", holder, shown++).GetValue(); // the game's own layout and scrollbar
        if (current != null && icon == current) grid.RecipeSelector.localPosition = tile.transform.localPosition;
      }
      if (shown == 0) return;

      _pickerOwner = this;
      grid.targetWorldPos = _machine.transform.position;
      manager.activeMenu = grid.scrollableRect;
      manager.activeScroll = grid.recipeScrollbar;
      manager.ResetActiveScrollbar();
      grid.parentRecipeHolderGrid.gameObject.SetActive(true);
      manager.recipeGridActive = true;
      grid.SetPositionAfterCameraMove();
    }

    /// <summary>Removes the picker's tiles: run when the game closes or opens the grid (patched in ContentRegistry).</summary>
    internal static void ClearPicker()
    {
      foreach (GameObject tile in PickerTiles)
        if (tile != null) Object.Destroy(tile);
      PickerTiles.Clear();
      _pickerOwner = null;
    }

    /// <summary>An item slot showing <paramref name="item"/>'s icon (null: empty). Change it with <see cref="SetItem"/>.</summary>
    public GameObject AddItemSlot(Item item, Vector2 at)
    {
      GameObject ob = Add(_slot, "Slot", at);
      SetItem(ob, item);
      return ob;
    }

    /// <summary>
    /// A clickable item slot: <paramref name="onClick"/> runs when it's clicked, empty or not (in
    /// multiplayer, on the host, like buttons).
    /// </summary>
    public GameObject AddItemSlot(Item item, Vector2 at, Action onClick)
    {
      GameObject ob = Add(_slot, "Slot", at);
      Button button = ob.GetComponent<Button>() ?? ob.AddComponent<Button>();
      button.transition = Selectable.Transition.None;
      OnClick(button, "slot", onClick);
      SetItem(ob, item);
      return ob;
    }

    /// <summary>Shows <paramref name="item"/>'s icon in a slot from <see cref="AddItemSlot"/> (null: empty).</summary>
    public static void SetItem(GameObject slot, Item item)
    {
      Image image = slot != null ? slot.GetComponent<Image>() : null;
      if (image == null) return;
      image.sprite = item != null ? (item.displaySpriteUI != null ? item.displaySpriteUI : item.displaySprite) : null;
      // A clickable slot stays enabled when empty (invisible) so it still takes clicks.
      bool clickable = slot.GetComponent<Button>() != null;
      image.enabled = image.sprite != null || clickable;
      Color c = image.color;
      image.color = new Color(c.r, c.g, c.b, image.sprite != null ? 1f : 0f);
      image.raycastTarget = image.raycastTarget || clickable;
    }

    private GameObject Add(GameObject template, string name, Vector2 at)
    {
      GameObject ob = Object.Instantiate(template, _content, false);
      ob.name = name;
      ob.SetActive(true);
      var rt = (RectTransform)ob.transform;
      rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
      rt.anchoredPosition = at;
      return ob;
    }
  }
}
