using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace TinyLib
{
  /// <summary>
  /// Base class for a machine with its own behaviour and menu, instead of a copy of the game's
  /// crafting buildings. Subclass it, then register it with
  /// <c>new CustomMachineDefinition { Id = ..., DisplayName = ..., Class = typeof(MyMachine) }</c>.
  ///
  /// It's a MonoBehaviour on the placed building, so use Unity's Update for timers and work. TinyLib
  /// gives it a click handler, a game-styled menu (<see cref="Menu"/>, built in <see cref="BuildMenu"/>)
  /// and saving (<see cref="Save"/>/<see cref="Load"/>, stored next to the game's save file).
  /// It is placed, moved, sold and saved like any building.
  ///
  /// Workers: <see cref="RequestItem"/> asks them to bring items from storage (they arrive in
  /// <see cref="OnItemsDelivered"/>), and <see cref="SetReadyToCollect"/> asks one to come and collect
  /// (<see cref="OnCollected"/>, where you usually <see cref="Drop"/> the output). TinyLib saves what's
  /// still owed and whether it's ready, and asks again after a load.
  /// </summary>
  public abstract class CustomMachineClass : MonoBehaviour
  {
    /// <summary>The definition it was registered with.</summary>
    public CustomMachineDefinition Definition { get; private set; }

    /// <summary>Its menu: open on click by default. Null until the machine is placed.</summary>
    public MachineMenu Menu { get; private set; }

    /// <summary>The tile it stands on.</summary>
    public Vector2Int Tile => new Vector2Int(Mathf.FloorToInt(transform.position.x), Mathf.FloorToInt(transform.position.y));

    /// <summary>Once, when placed or loaded, before <see cref="Load"/>: add the menu's elements.</summary>
    protected virtual void BuildMenu(MachineMenu menu) { }

    /// <summary>After it's placed (<paramref name="loaded"/> false) or loaded with a save (true; <see cref="Load"/> has run).</summary>
    protected virtual void OnPlaced(bool loaded) { }

    /// <summary>The player clicked it (not in build mode). Default: open or close the menu.</summary>
    protected virtual void OnClicked() => Menu?.Toggle();

    /// <summary>Write what must survive a reload. Called on every game save.</summary>
    public virtual void Save(MachineSave save) { }

    /// <summary>Read what <see cref="Save"/> wrote, when the game is loaded.</summary>
    public virtual void Load(MachineSave save) { }

    /// <summary>Called when the machine is sold or removed, before it's destroyed: drop or refund what's inside.</summary>
    protected virtual void OnRemoved() { }

    // ---------- workers ----------

    private readonly Dictionary<Item, int> _owed = new Dictionary<Item, int>();
    private bool _ready;

    /// <summary>Asks workers to bring <paramref name="count"/> of <paramref name="item"/> from storage. Adds to what's already asked.</summary>
    protected void RequestItem(Item item, int count = 1)
    {
      Manager manager = Manager.instance;
      BuildingRef me = GetComponent<BuildingRef>();
      if (item == null || count <= 0 || manager == null || me == null) return;
      manager.RequestItemAtBuilding(item, me, out _, count);
      _owed[item] = Owed(item) + count;
    }

    /// <summary>How many of <paramref name="item"/> are asked for and not delivered yet.</summary>
    protected int Owed(Item item) => item != null && _owed.TryGetValue(item, out int n) ? n : 0;

    /// <summary>Withdraws every request. A worker already carrying items still delivers them.</summary>
    protected void CancelRequests()
    {
      _owed.Clear();
      Manager manager = Manager.instance;
      BuildingRef me = GetComponent<BuildingRef>();
      if (manager?.itemsRequested != null && me != null) manager.itemsRequested.RemoveAll(r => r != null && r.buildingWhoRequested == me);
    }

    /// <summary>A worker delivered items (one call per kind of item), asked for or not.</summary>
    protected virtual void OnItemsDelivered(Item item, int count) { }

    /// <summary>Whether a worker should come and collect. It's set back to false when one does.</summary>
    protected void SetReadyToCollect(bool ready)
    {
      _ready = ready;
      Manager manager = Manager.instance;
      if (manager == null) return;
      if (manager.findHarvestableObject == null) manager.findHarvestableObject = new Dictionary<GameObject, Manager.HarvestableObject>();
      if (manager.brain_HarvestableObjects == null) manager.brain_HarvestableObjects = new List<Manager.HarvestableObject>();
      if (manager.findHarvestableObject.TryGetValue(gameObject, out var entry))
      {
        entry.availableForHarvest = ready;
        return;
      }
      entry = new Manager.HarvestableObject
      {
        scriptToAccess = this, objectRef = gameObject, transformRef = transform, availableForHarvest = ready,
      };
      manager.brain_HarvestableObjects.Add(entry);
      manager.findHarvestableObject.Add(gameObject, entry);
    }

    /// <summary>Whether it's waiting for a worker to collect (<see cref="SetReadyToCollect"/>).</summary>
    protected bool ReadyToCollect => _ready;

    /// <summary>A worker came to collect: usually <see cref="Drop"/> the output here; they carry it to storage.</summary>
    protected virtual void OnCollected() { }

    /// <summary>
    /// Shows one of the definition's AnimationTextures pictures by its key (null: the normal picture),
    /// e.g. a "working" frame while busy. Call it each time the picture should change.
    /// </summary>
    protected void ShowFrame(string name)
    {
      SpriteRenderer r = _renderer != null ? _renderer : (_renderer = GetComponent<SpriteRenderer>());
      BuildingRef me = _ref != null ? _ref : (_ref = GetComponent<BuildingRef>());
      BuildingData data = me != null ? me.dataRef : null;
      if (r == null || data == null) return;
      Sprite s = name == null ? data.sprite : Internal.ContentRegistry.MachineFrame(data, name);
      if (s != null) r.sprite = s;
      else Internal.Diag.Warning($"Machine '{Definition?.Id}': no AnimationTextures picture named '{name}'.");
    }

    private SpriteRenderer _renderer; // ShowFrame may be called every frame
    private BuildingRef _ref;

    /// <summary>Drops items on the ground in front of it, the way the game's machines do; workers pick them up.</summary>
    protected void Drop(Item item, int count = 1)
    {
      Manager manager = Manager.instance;
      if (item == null || manager == null) return;
      for (int i = 0; i < count; i++)
        manager.SpawnItemWithBounce(i * 0.1f, transform.position - new Vector3(0f, 0.35f, 0f), Random.Range(0.15f, 0.25f), null, item);
    }

    // ---------- hover ----------

    private GameObject _hoverCard, _hoverLabel;
    private string _hoverText;

    /// <summary>Whether the mouse is over it.</summary>
    protected bool Hovered { get; private set; }

    /// <summary>The mouse moved onto it (true) or off it (false).</summary>
    protected virtual void OnHovered(bool hovering) { }

    /// <summary>
    /// A line shown on the game's hover card while the mouse is over it and its menu is closed, e.g.
    /// "7 / 10 sap". Null or empty: no card. Call it again whenever the text should change.
    /// </summary>
    protected void SetHoverText(string text)
    {
      _hoverText = text;
      ShowHover();
    }

    private void ShowHover()
    {
      if (_hoverCard == null) return;
      bool show = Hovered && !string.IsNullOrEmpty(_hoverText) && !(Menu?.IsOpen ?? false);
      if (show && _hoverLabel != null) MachineUi.SetText(_hoverLabel, _hoverText);
      if (_hoverCard.activeSelf != show) _hoverCard.SetActive(show);
    }

    internal void SetHoverUi(GameObject card, GameObject label)
    {
      _hoverCard = card;
      _hoverLabel = label;
    }

    internal void HoverCheck(bool hovering)
    {
      if (hovering == Hovered) return;
      Hovered = hovering;
      try { OnHovered(hovering); }
      catch (System.Exception ex) { Internal.Diag.Error($"Machine '{Definition?.Id}': OnHovered failed: {ex.GetType().Name}: {ex.Message}"); }
      ShowHover();
    }

    internal void Init(CustomMachineDefinition def, MachineMenu menu)
    {
      Definition = def;
      Menu = menu;
      menu.Toggled += _ => ShowHover();
      BuildMenu(menu);
    }

    internal void Placed(bool loaded) => OnPlaced(loaded);
    internal void Clicked() => OnClicked();
    internal void Removed() => OnRemoved();

    internal void Collected()
    {
      SetReadyToCollect(false);
      OnCollected();
    }

    internal void Delivered(IEnumerable<Item> items)
    {
      foreach (var group in items.Where(i => i != null).GroupBy(i => i))
      {
        int n = group.Count();
        if (_owed.TryGetValue(group.Key, out int owed))
        {
          if (owed <= n) _owed.Remove(group.Key);
          else _owed[group.Key] = owed - n;
        }
        OnItemsDelivered(group.Key, n);
      }
    }

    // ---------- multiplayer ----------

    /// <summary>
    /// Multiplayer: what the host sends joiners. Default: everything <see cref="Save"/> writes.
    /// The host checks once a second and resends only when this changed, so leave out what a
    /// joiner's copy works out itself (timers, progress its own Update advances) and send what only
    /// the host knows (stock, deliveries, button results). Pair it with <see cref="LoadFromSync"/>.
    /// </summary>
    protected virtual void SaveForSync(MachineSave save) => Save(save);

    /// <summary>Multiplayer, on a joiner: applies <see cref="SaveForSync"/>'s values. Default: <see cref="Load"/>. Leave alone what wasn't sent.</summary>
    protected virtual void LoadFromSync(MachineSave save) => Load(save);

    /// <summary>For a multiplayer mod, on the host: the machine's state as text (<see cref="SaveForSync"/>, plus TinyLib's).</summary>
    public string ReadSyncState()
    {
      var save = new MachineSave();
      SaveForSync(save);
      save.Set("tinylib.ready", _ready);
      save.Set("tinylib.owed", OwedText());
      return save.ToJson();
    }

    /// <summary>
    /// For a multiplayer mod, on a joiner's copy: applies <see cref="ReadSyncState"/>'s text through
    /// <see cref="LoadFromSync"/>. It asks no workers for anything; the host's machine does that.
    /// </summary>
    public void ApplySyncState(string text)
    {
      MachineSave save = MachineSave.FromJson(text);
      LoadFromSync(save);
      _ready = save.GetBool("tinylib.ready");
      _owed.Clear();
      foreach (var (item, n) in ParseOwed(save.GetString("tinylib.owed"))) _owed[item] = n;
    }

    private string OwedText() => string.Join(";", _owed.Where(p => p.Value > 0).Select(p => p.Key.Id + "=" + p.Value));

    private static IEnumerable<(Item, int)> ParseOwed(string text)
    {
      foreach (string part in (text ?? "").Split(new[] { ';' }, System.StringSplitOptions.RemoveEmptyEntries))
      {
        string[] kv = part.Split('=');
        Item item = kv.Length == 2 ? Content.FindItem(kv[0]) : null;
        if (item != null && int.TryParse(kv[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int n)) yield return (item, n);
      }
    }

    // TinyLib's own saved values, beside the mod's ("tinylib." keys).
    internal void SaveOwn(MachineSave save)
    {
      save.Set("tinylib.ready", _ready);
      save.Set("tinylib.owed", OwedText());
    }

    internal void LoadOwn(MachineSave save)
    {
      foreach (var (item, n) in ParseOwed(save.GetString("tinylib.owed"))) RequestItem(item, n);
      if (save.GetBool("tinylib.ready")) SetReadyToCollect(true);
    }
  }

  /// <summary>A machine's saved values: text keys to numbers, text or flags. Keys starting "tinylib." are TinyLib's.</summary>
  public sealed class MachineSave
  {
    internal readonly Dictionary<string, string> Values;

    public MachineSave() : this(null) { }
    internal MachineSave(Dictionary<string, string> values) => Values = values ?? new Dictionary<string, string>();

    public void Set(string key, string value) => Values[key] = value ?? "";
    public void Set(string key, int value) => Values[key] = value.ToString(CultureInfo.InvariantCulture);
    public void Set(string key, float value) => Values[key] = value.ToString("R", CultureInfo.InvariantCulture);
    public void Set(string key, bool value) => Values[key] = value ? "1" : "0";

    public bool Has(string key) => Values.ContainsKey(key);
    public string GetString(string key, string fallback = "") => Values.TryGetValue(key, out var v) ? v : fallback;

    public int GetInt(string key, int fallback = 0) =>
      Values.TryGetValue(key, out var v) && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? n : fallback;

    public float GetFloat(string key, float fallback = 0f) =>
      Values.TryGetValue(key, out var v) && float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out float n) ? n : fallback;

    public bool GetBool(string key, bool fallback = false) => Values.TryGetValue(key, out var v) ? v == "1" : fallback;

    /// <summary>The values as a JSON object of strings (for ModNet messages, files).</summary>
    public string ToJson() =>
      "{" + string.Join(",", Values.Select(p => Internal.Json.Quote(p.Key) + ":" + Internal.Json.Quote(p.Value))) + "}";

    public static MachineSave FromJson(string json)
    {
      var obj = string.IsNullOrEmpty(json) ? null : Internal.Json.Parse(json) as Dictionary<string, object>;
      return new MachineSave(obj?.ToDictionary(p => p.Key, p => Internal.Json.AsString(p.Value)));
    }
  }
}
