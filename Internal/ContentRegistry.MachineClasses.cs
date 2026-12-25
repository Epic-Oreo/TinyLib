using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace TinyLib.Internal
{
  /// <summary>
  /// Machines with their own class (CustomMachineDefinition.Class): a cooking pot copy with the
  /// pot's behaviour, animation and menu contents removed, a plain building to the game
  /// (SpecialBuildingType.None, so it's placed, moved, sold and saved by name like a decoration).
  /// TinyLib adds the click, the menu, workers and saving (in the building's entry of the game's save).
  /// </summary>
  internal static partial class ContentRegistry
  {
    private const string WindowTemplates = "TinyLib_Templates";
    private const string WindowContent = "TinyLib_Content";
    private const string HoverText = "TinyLib_HoverText";

    private sealed class ClassMachine
    {
      public CustomMachineDefinition Def;
      public string FullId;
      public string WindowPath; // the pot's ShowUI, from the building's root
      public string HoverPath;  // the pot's hover card, or null
    }

    private static readonly Dictionary<BuildingData, ClassMachine> ClassMachines = new Dictionary<BuildingData, ClassMachine>();
    private static readonly Dictionary<(string, Vector2Int), Dictionary<string, string>> PendingLoads =
      new Dictionary<(string, Vector2Int), Dictionary<string, string>>();
    private static bool _classPatched;

    /// <summary>Strips the pot copy down to a plain building with an empty menu, and adds the mod's class.</summary>
    private static void MakeClassPrefab(MachineEntry entry, BuildingData machine, GameObject prefab)
    {
      CookingPot pot = prefab.GetComponent<CookingPot>()
                       ?? throw new InvalidOperationException("the cooking pot prefab has no CookingPot");
      GameObject window = pot.recipeSelectUI;
      Transform w = window.transform;

      // The pot's own pieces, kept hidden as styles to copy (Translators would rewrite their text).
      var templates = new GameObject(WindowTemplates, typeof(RectTransform));
      templates.transform.SetParent(w, false);
      templates.SetActive(false);
      foreach (var (path, name) in new[]
               {
                 ("SelectSection/SelectionTextImage/Text (TMP)", "Text"),
                 ("SelectSection/SelectAllHolder/SelectAllButton", "Button"),
                 ("NonLocked/Requirement", "Slot"),
               })
      {
        Transform t = w.Find(path) ?? throw new InvalidOperationException($"the pot's menu has no '{path}'");
        GameObject copy = Object.Instantiate(t.gameObject, templates.transform, false);
        copy.name = name;
        foreach (var tr in copy.GetComponentsInChildren<Translator>(true)) Object.DestroyImmediate(tr);
        foreach (var b in copy.GetComponentsInChildren<Button>(true)) b.onClick = new Button.ButtonClickedEvent();
      }

      // Empty the window: keep its background and close button.
      Transform panel = w.Find("Background") ?? throw new InvalidOperationException("the pot's menu has no 'Background'");
      LightPanel(panel, w.Find("NonLocked/Background"), "menu");
      foreach (Transform child in w)
        if (child != panel && child.name != "CloseUIXButton" && child != templates.transform) child.gameObject.SetActive(false);
      Button close = w.Find("CloseUIXButton")?.GetComponent<Button>();
      if (close != null) close.onClick = new Button.ButtonClickedEvent();
      var content = new GameObject(WindowContent, typeof(RectTransform)).GetComponent<RectTransform>();
      content.SetParent(w, false);
      var pr = (RectTransform)panel;
      content.anchorMin = pr.anchorMin;
      content.anchorMax = pr.anchorMax;
      content.pivot = new Vector2(0.5f, 0.5f);
      content.anchoredPosition = pr.anchoredPosition + Vector2.Scale(new Vector2(0.5f, 0.5f) - pr.pivot, pr.rect.size);
      content.sizeDelta = pr.rect.size;
      pr.pivot = new Vector2(0.5f, 0.5f); // so MachineMenu.Size grows it from its centre
      pr.anchoredPosition = content.anchoredPosition;

      // The hover card: its background and one line of text (CustomMachineClass.SetHoverText).
      string hoverPath = null;
      GameObject hover = pot.hoverUI;
      if (hover != null)
      {
        hover.SetActive(false);
        foreach (var tracker in hover.GetComponents<CurrentlyProducing>()) Object.DestroyImmediate(tracker);
        Transform card = hover.transform.Find("Background");
        foreach (Transform child in hover.transform) if (child != card) child.gameObject.SetActive(false);
        if (card != null)
        {
          LightPanel(card, hover.transform.Find("NonLocked/Background"), "hover card");
          GameObject text = Object.Instantiate(templates.transform.Find("Text").gameObject, card, false);
          text.name = HoverText;
          text.SetActive(true);
          var rt = (RectTransform)text.transform;
          rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
          rt.anchoredPosition = Vector2.zero;
          var tmp = text.GetComponent<TMPro.TMP_Text>();
          tmp.enableAutoSizing = false;
          tmp.fontSize = 4f / Mathf.Max(0.0001f, rt.localScale.y);
          tmp.textWrappingMode = TMPro.TextWrappingModes.NoWrap;
          hoverPath = PathFrom(prefab.transform, hover.transform);
        }
      }

      // No crafting animation, effects or crafting behaviour.
      string windowPath = PathFrom(prefab.transform, w);
      // By name: TinyLib doesn't reference Unity's animation module.
      Component animator = prefab.GetComponents<Component>().FirstOrDefault(c => c != null && c.GetType().Name == "Animator");
      Object.DestroyImmediate(pot);
      if (animator != null) Object.DestroyImmediate(animator);
      InteractHolder holder = prefab.GetComponent<InteractHolder>();
      if (holder != null)
      {
        holder.interactEvent = new UnityEvent();
        holder.hoverEvent = new UnityEvent();
        holder.unHoverEvent = new UnityEvent();
      }

      // The click handler picks by tag: "CookingPot" wants a CookingPot; "Building" runs InteractHolder's event.
      prefab.tag = "Building";
      machine.specialBuildingType = SpecialBuildingType.None;
      prefab.AddComponent<MachineAntiScale>();
      prefab.AddComponent(entry.Def.Class);
      ClassMachines[machine] = new ClassMachine { Def = entry.Def, FullId = entry.FullId, WindowPath = windowPath, HoverPath = hoverPath };
    }

    /// <summary>
    /// The game's windows are a light panel (NonLocked/Background) over a dark one (Background) that
    /// sits a little lower and shows as a shadow along the bottom. We keep only the dark one, since
    /// it's what MachineMenu.Size resizes, so put a copy of the light panel inside it, raised by the
    /// game's own shadow offset, to stretch with it.
    /// </summary>
    private static void LightPanel(Transform dark, Transform light, string what)
    {
      if (light == null || light.GetComponent<Image>() == null)
      {
        Diag.Warning($"Machine {what}: the pot's light panel wasn't found; it will look dark.");
        return;
      }
      var darkRt = (RectTransform)dark;
      var corners = new Vector3[4];
      ((RectTransform)light).GetWorldCorners(corners);
      float shadow = dark.InverseTransformPoint(corners[0]).y - darkRt.rect.yMin; // light bottom above dark bottom
      if (shadow <= 0f || shadow > 6f) shadow = 2f; // shortcut: odd layouts get a plain 2-unit shadow

      GameObject copy = Object.Instantiate(light.gameObject, dark, false);
      copy.name = "TinyLib_Panel";
      for (int i = copy.transform.childCount - 1; i >= 0; i--) Object.DestroyImmediate(copy.transform.GetChild(i).gameObject);
      copy.SetActive(true);
      copy.transform.SetAsFirstSibling(); // under the hover text
      var rt = (RectTransform)copy.transform;
      rt.localScale = Vector3.one;
      rt.localRotation = Quaternion.identity;
      rt.anchorMin = Vector2.zero;
      rt.anchorMax = Vector2.one;
      rt.pivot = new Vector2(0.5f, 0.5f);
      rt.offsetMin = new Vector2(0f, shadow);
      rt.offsetMax = new Vector2(0f, shadow);
    }

    private static string PathFrom(Transform root, Transform t)
    {
      var names = new List<string>();
      for (; t != null && t != root; t = t.parent) names.Insert(0, t.name);
      return string.Join("/", names);
    }

    private static void PatchClassMachines()
    {
      if (_classPatched || ClassMachines.Count == 0) return;
      _classPatched = true;
      ModNet.Listen(ButtonChannel, OnMachineButton);
      void Try(string what, Action patch)
      {
        try { patch(); }
        catch (Exception ex) { Diag.Error($"Couldn't patch {what} for custom machine classes: {ex.GetType().Name}: {ex.Message}"); }
      }
      Try("Manager.CreateBuilding", () => _harmony.Patch(HarmonyLib.AccessTools.Method(typeof(Manager), nameof(Manager.CreateBuilding)),
        prefix: new HarmonyLib.HarmonyMethod(typeof(ContentRegistry), nameof(CreateBuildingPrefix)),
        postfix: new HarmonyLib.HarmonyMethod(typeof(ContentRegistry), nameof(CreateBuildingPostfix))));
      Try("Manager.CheckCloseAnyProductionBuildingMenu (Escape)", () => _harmony.Patch(
        HarmonyLib.AccessTools.Method(typeof(Manager), "CheckCloseAnyProductionBuildingMenu"),
        prefix: new HarmonyLib.HarmonyMethod(typeof(ContentRegistry), nameof(CloseMenuPrefix))));
      Try("Manager.ProductionBuildingMenuOpen (one menu at a time)", () => _harmony.Patch(
        HarmonyLib.AccessTools.Method(typeof(Manager), nameof(Manager.ProductionBuildingMenuOpen)),
        prefix: new HarmonyLib.HarmonyMethod(typeof(ContentRegistry), nameof(MenuOpenPrefix))));
      Try("LittleGuy.AddMaterials (worker deliveries)", () => _harmony.Patch(HarmonyLib.AccessTools.Method(typeof(LittleGuy), "AddMaterials"),
        prefix: new HarmonyLib.HarmonyMethod(typeof(ContentRegistry), nameof(ClassAddMaterialsPrefix))));
      Try("LittleGuy.CompleteTask (worker collecting)", () => _harmony.Patch(HarmonyLib.AccessTools.Method(typeof(LittleGuy), "CompleteTask"),
        prefix: new HarmonyLib.HarmonyMethod(typeof(ContentRegistry), nameof(CompleteTaskPrefix)),
        finalizer: new HarmonyLib.HarmonyMethod(typeof(ContentRegistry), nameof(CompleteTaskFinalizer)),
        transpiler: new HarmonyLib.HarmonyMethod(typeof(ContentRegistry), nameof(CompleteTaskTranspiler))));
      Try("RecipeGridSelector (item picker)", () =>
      {
        var clear = new HarmonyLib.HarmonyMethod(typeof(ContentRegistry), nameof(ClearPickerPatch));
        _harmony.Patch(HarmonyLib.AccessTools.Method(typeof(RecipeGridSelector), nameof(RecipeGridSelector.DisableRecipeGrid)), postfix: clear);
        _harmony.Patch(HarmonyLib.AccessTools.Method(typeof(RecipeGridSelector), nameof(RecipeGridSelector.EnableRecipeGrid)), prefix: clear);
      });
      Try("Manager.RemoveBuildingObj (selling)", () => _harmony.Patch(HarmonyLib.AccessTools.Method(typeof(Manager), "RemoveBuildingObj"),
        prefix: new HarmonyLib.HarmonyMethod(typeof(ContentRegistry), nameof(RemoveBuildingPrefix))));
      Try("SaveManager.NewSave (saving)", () => _harmony.Patch(HarmonyLib.AccessTools.Method(typeof(SaveManager), "NewSave"),
        postfix: new HarmonyLib.HarmonyMethod(typeof(ContentRegistry), nameof(ClassSavePostfix))));
      Try("SaveSystem.Load/LoadAsync (loading)", () =>
      {
        _harmony.Patch(HarmonyLib.AccessTools.Method(typeof(SaveSystem), nameof(SaveSystem.Load)),
          postfix: new HarmonyLib.HarmonyMethod(typeof(ContentRegistry), nameof(SaveLoadedPostfix)));
        _harmony.Patch(HarmonyLib.AccessTools.Method(typeof(SaveSystem), nameof(SaveSystem.LoadAsync)),
          postfix: new HarmonyLib.HarmonyMethod(typeof(ContentRegistry), nameof(SaveLoadedAsyncPostfix)));
      });
      // Older saves are JSON (JsonUtility.FromJson<T> calls this one). By name: no JSON module reference.
      Try("JsonUtility.FromJson (loading old saves)", () => _harmony.Patch(
        HarmonyLib.AccessTools.Method("UnityEngine.JsonUtility:FromJson", new[] { typeof(string), typeof(Type) }),
        postfix: new HarmonyLib.HarmonyMethod(typeof(ContentRegistry), nameof(JsonLoadedPostfix))));
      Try("SaveManager.Load (loading)", () => _harmony.Patch(HarmonyLib.AccessTools.Method(typeof(SaveManager), nameof(SaveManager.Load)),
        prefix: new HarmonyLib.HarmonyMethod(typeof(ContentRegistry), nameof(ClassLoadPrefix))));
    }

    /// <summary>
    /// SaveManager.Load hides every "Building"-tagged object it finds on layer 6 (scene leftovers),
    /// our prefab copies included, and copies of a hidden prefab are hidden too. Show it again; its
    /// inactive parent still keeps it from running.
    /// </summary>
    private static void CreateBuildingPrefix(BuildingData buildingData)
    {
      GameObject prefab = buildingData != null && ClassMachines.ContainsKey(buildingData) ? buildingData.prefabBuildingObject : null;
      if (prefab != null && !prefab.activeSelf) prefab.SetActive(true);
    }

    private static void CreateBuildingPostfix(Manager.FarmTileData tile, BuildingData buildingData, bool fromSave, GameObject __result)
    {
      if (buildingData == null || __result == null || !ClassMachines.TryGetValue(buildingData, out ClassMachine rec)) return;
      CustomMachineClass machine = __result.GetComponent<CustomMachineClass>();
      if (machine == null) return;
      try
      {
        Transform w = __result.transform.Find(rec.WindowPath);
        Transform templates = w.Find(WindowTemplates);
        var menu = new MachineMenu(machine, w.gameObject, (RectTransform)w.Find("Background"), (RectTransform)w.Find(WindowContent),
                                   templates.Find("Text").gameObject, templates.Find("Button").gameObject, templates.Find("Slot").gameObject);
        w.Find("CloseUIXButton")?.GetComponent<Button>()?.onClick.AddListener(menu.Close);
        __result.GetComponent<InteractHolder>()?.interactEvent.AddListener(() => Guard(rec, "OnClicked", machine.Clicked));
        Transform hover = rec.HoverPath != null ? __result.transform.Find(rec.HoverPath) : null;
        machine.SetHoverUi(hover?.gameObject, hover != null ? hover.Find("Background/" + HoverText)?.gameObject : null);
        Guard(rec, "BuildMenu", () => machine.Init(rec.Def, menu));
      }
      catch (Exception ex)
      {
        Diag.Error($"Machine '{rec.FullId}': setting up its menu failed: {ex.GetType().Name}: {ex.Message}");
      }
      Vector2Int at = tile != null ? tile.tilePos : machine.Tile;
      if (fromSave && PendingLoads.TryGetValue((rec.FullId, at), out var values))
      {
        var save = new MachineSave(values);
        Guard(rec, "Load", () => machine.Load(save));
        Guard(rec, "restoring worker requests", () => machine.LoadOwn(save));
      }
      Guard(rec, "OnPlaced", () => machine.Placed(fromSave));
    }

    private static void Guard(ClassMachine rec, string what, Action run)
    {
      try { run(); }
      catch (Exception ex) { Diag.Error($"Machine '{rec.FullId}': {what} failed: {ex.GetType().Name}: {ex.Message}"); }
    }

    // ---------- workers ----------

    // Compiled field access: these run on every worker delivery and task, Traverse looked the field up each time.
    // Own class, so a game update that renames one breaks only these hooks, not ContentRegistry's static setup.
    private static class GuyFields
    {
      internal static readonly HarmonyLib.AccessTools.FieldRef<LittleGuy, BuildingRef> Building =
        HarmonyLib.AccessTools.FieldRefAccess<LittleGuy, BuildingRef>("buildingToInteractWith");
      internal static readonly HarmonyLib.AccessTools.FieldRef<LittleGuy, List<LittleGuy.ItemHeld>> Held =
        HarmonyLib.AccessTools.FieldRefAccess<LittleGuy, List<LittleGuy.ItemHeld>>("objectsHeld");
      internal static readonly HarmonyLib.AccessTools.FieldRef<LittleGuy, GameObject> Object =
        HarmonyLib.AccessTools.FieldRefAccess<LittleGuy, GameObject>("objectRef");
      internal static readonly HarmonyLib.AccessTools.FieldRef<Manager, MonoBehaviour> OpenBuilding =
        HarmonyLib.AccessTools.FieldRefAccess<Manager, MonoBehaviour>("productionBuildingOpen");
    }

    /// <summary>Workers hand items over by building type; a class machine gets them in OnItemsDelivered.</summary>
    private static bool ClassAddMaterialsPrefix(LittleGuy __instance)
    {
      var target = GuyFields.Building(__instance);
      CustomMachineClass machine = target != null ? target.GetComponent<CustomMachineClass>() : null;
      if (machine == null) return true;
      var held = GuyFields.Held(__instance);
      try { machine.Delivered((held ?? new List<LittleGuy.ItemHeld>()).Select(h => h?.item)); }
      catch (Exception ex) { Diag.Error($"Machine '{machine.Definition?.Id}': OnItemsDelivered failed: {ex.GetType().Name}: {ex.Message}"); }
      return false;
    }

    private static CustomMachineClass _collecting;

    /// <summary>A worker finishing an Interact task at a class machine: collect from it. The game's own
    /// type switch then finds no type and would log an error, which the transpiler silences.</summary>
    private static void CompleteTaskPrefix(LittleGuy __instance, bool cancelledTask)
    {
      _collecting = null;
      if (cancelledTask || __instance.GetTask != TasksToAccomplish.Interact) return;
      GameObject target = GuyFields.Object(__instance);
      var list = Manager.instance?.brain_HarvestableObjects;
      var entry = target != null && list != null ? list.Find(x => x.objectRef == target) : null;
      if (!(entry?.scriptToAccess is CustomMachineClass machine)) return;
      _collecting = machine;
      try { machine.Collected(); }
      catch (Exception ex) { Diag.Error($"Machine '{machine.Definition?.Id}': OnCollected failed: {ex.GetType().Name}: {ex.Message}"); }
    }

    private static void CompleteTaskFinalizer() => _collecting = null;

    private static IEnumerable<HarmonyLib.CodeInstruction> CompleteTaskTranspiler(IEnumerable<HarmonyLib.CodeInstruction> instructions)
    {
      var codes = instructions.ToList();
      int at = codes.FindIndex(c => c.opcode == System.Reflection.Emit.OpCodes.Ldstr && c.operand is string s && s.StartsWith("Missing Type of Building To Interact"));
      int call = at < 0 ? -1 : codes.FindIndex(at, c => c.operand is System.Reflection.MethodInfo m && m.DeclaringType == typeof(Debug) && m.Name == "LogError");
      if (call < 0)
      {
        Diag.Warning("LittleGuy.CompleteTask changed: a worker collecting from a custom machine class will log a harmless 'Missing Type' error.");
        return codes;
      }
      codes[call].operand = HarmonyLib.AccessTools.Method(typeof(ContentRegistry), nameof(MissingInteractType));
      return codes;
    }

    private static void MissingInteractType(object message)
    {
      if (_collecting == null) Debug.LogError(message);
    }

    private static void RemoveBuildingPrefix(Manager.FarmTileData data)
    {
      CustomMachineClass machine = data?.buildRef != null ? data.buildRef.GetComponent<CustomMachineClass>() : null;
      if (machine == null) return;
      try { machine.Removed(); }
      catch (Exception ex) { Diag.Error($"Machine '{machine.Definition?.Id}': OnRemoved failed: {ex.GetType().Name}: {ex.Message}"); }
    }

    // ---------- multiplayer: a joiner's menu buttons run on the host ----------

    private const string ButtonChannel = "tinylib.machine.button";

    private static void ClearPickerPatch() => MachineMenu.ClearPicker();

    internal static void SendMachineButton(CustomMachineClass machine, int index)
    {
      var data = new byte[9];
      Vector2Int t = machine.Tile;
      BitConverter.GetBytes(t.x).CopyTo(data, 0);
      BitConverter.GetBytes(t.y).CopyTo(data, 4);
      data[8] = (byte)index;
      ModNet.Send(ButtonChannel, data);
    }

    private static void OnMachineButton(byte from, byte[] data)
    {
      if (ModNet.IsJoiner || data == null || data.Length < 9) return; // only the host acts
      int x = BitConverter.ToInt32(data, 0), y = BitConverter.ToInt32(data, 4);
      Transform b = Manager.instance?.GetFarmTileAt(x, y)?.buildRef;
      CustomMachineClass machine = b != null ? b.GetComponent<CustomMachineClass>() : null;
      if (machine?.Menu == null)
      {
        Diag.Warning($"{ModNet.NameOf(from)} pressed a machine button at ({x}, {y}), but there's no custom machine there.");
        return;
      }
      machine.Menu.Press(data[8]);
    }

    /// <summary>A class machine's AnimationTextures picture by key, or null.</summary>
    internal static Sprite MachineFrame(BuildingData data, string name) =>
      Looks.TryGetValue(data, out MachineLook look) && look.ByName.TryGetValue(name, out Sprite s) ? s : null;

    private static void CloseMenuPrefix(Manager __instance)
    {
      if (GuyFields.OpenBuilding(__instance) is CustomMachineClass m)
        m.Menu?.Close();
    }

    private static MelonLoader.MelonPreferences_Entry<bool> _oneMenu;

    /// <summary>Opening a building's menu closes the one open before, custom machines included (as the game's own do). Saved.</summary>
    internal static bool OneMenuAtATime
    {
      get => OneMenuEntry.Value;
      set => OneMenuEntry.Value = value;
    }

    private static MelonLoader.MelonPreferences_Entry<bool> OneMenuEntry =>
      _oneMenu ?? (_oneMenu = MelonLoader.MelonPreferences.CreateCategory("TinyLib", "TinyLib")
        .CreateEntry("OneMenuAtATime", true, "One building menu at a time", "Opening a building's menu closes the open one, custom machines included."));

    /// <summary>The game closes its own menus; this covers a custom machine on either side.</summary>
    private static void MenuOpenPrefix(Manager __instance, MonoBehaviour building, bool open)
    {
      if (!open || !OneMenuAtATime) return;
      MonoBehaviour previous = GuyFields.OpenBuilding(__instance);
      if (previous == null || previous == building) return;
      if (previous is CustomMachineClass m) m.Menu?.Close();
      else if (building is CustomMachineClass) CloseGameMenu(__instance);
    }

    private static readonly System.Reflection.MethodInfo CloseAnyMenu =
      HarmonyLib.AccessTools.Method(typeof(Manager), "CheckCloseAnyProductionBuildingMenu");

    private static void CloseGameMenu(Manager manager)
    {
      try { CloseAnyMenu?.Invoke(manager, null); }
      catch (Exception ex) { Diag.Error($"Couldn't close the open building menu: {ex.GetType().Name}: {ex.Message}"); }
    }

    // ---------- saving: inside the game's save, in the machine's building entry ----------
    // A machine class is a plain building (SpecialBuildingType.None), whose entry never uses
    // internalItemID (the load only reads it for auto seeders), so its state goes there as
    // "tinylib:" + a JSON object. It's in the save file itself, so cloud saves carry it too.

    private const string StateMarker = "tinylib:";

    private static void ClassSavePostfix(SaveManager.SaveObject[] __result)
    {
      try
      {
        var infos = __result?.Where(o => o?.saveBuildingInfoDatasList != null).SelectMany(o => o.saveBuildingInfoDatasList)
          .Where(i => i != null).GroupBy(i => i.tilePos).ToDictionary(g => g.Key, g => g.Last());
        if (infos == null || infos.Count == 0) return;
        foreach (GameObject ob in Manager.instance?.allBuildings ?? new List<GameObject>())
        {
          CustomMachineClass m = ob != null ? ob.GetComponent<CustomMachineClass>() : null;
          BuildingData data = m != null ? m.GetComponent<BuildingRef>()?.dataRef : null;
          if (data == null || !ClassMachines.TryGetValue(data, out var rec)) continue;
          if (!infos.TryGetValue(m.Tile, out var info) || info.b_Name != rec.FullId)
          {
            Diag.Warning($"Machine '{rec.FullId}' at {m.Tile}: no save entry found, so its state isn't saved.");
            continue;
          }
          var save = new MachineSave();
          Guard(rec, "Save", () => m.Save(save));
          Guard(rec, "saving worker requests", () => m.SaveOwn(save));
          info.internalItemID = StateMarker + save.ToJson();
        }
      }
      catch (Exception ex)
      {
        Diag.Error($"Saving custom machines failed: {ex.GetType().Name}: {ex.Message}");
      }
    }

    /// <summary>Every parsed save (both formats, sync and async): pick up the machines' states.</summary>
    private static void ReadStates(SaveManager.SaveObject save)
    {
      if (save == null) return;
      try
      {
        foreach (var info in new[] { save.saveBuildingInfoDatasList, save.saveBuildingInfoDatas?.ToList() }
                   .Where(l => l != null).SelectMany(l => l))
        {
          string state = info?.internalItemID;
          if (state == null || !state.StartsWith(StateMarker, StringComparison.Ordinal)) continue;
          PendingLoads[(info.b_Name, info.tilePos)] = MachineSave.FromJson(state.Substring(StateMarker.Length)).Values;
        }
      }
      catch (Exception ex)
      {
        Diag.Error($"Reading custom machines' saved state failed, they start empty: {ex.GetType().Name}: {ex.Message}");
      }
    }

    private static void SaveLoadedPostfix(SaveManager.SaveObject __result) => ReadStates(__result);

    private static void JsonLoadedPostfix(object __result) => ReadStates(__result as SaveManager.SaveObject);

    private static void SaveLoadedAsyncPostfix(ref System.Threading.Tasks.Task<SaveManager.SaveObject> __result) =>
      __result = ReadStatesWhenLoaded(__result);

    // Awaited on the game's thread (the caller's context), like the game's own continuation.
    private static async System.Threading.Tasks.Task<SaveManager.SaveObject> ReadStatesWhenLoaded(System.Threading.Tasks.Task<SaveManager.SaveObject> load)
    {
      SaveManager.SaveObject save = await load;
      ReadStates(save);
      return save;
    }

    // Saves from before the state moved into the save file kept it in "<save>.tinylib" beside it.
    private static string OldStatePath(SaveManager save, int slot) =>
      Application.persistentDataPath + "/" + (slot == 0 ? "" : $"{slot}_") + save.currentSaveTxt + ".tinylib";

    private static void ClassLoadPrefix(SaveManager __instance, int currentFile)
    {
      PendingLoads.Clear();
      string path = OldStatePath(__instance, currentFile); // the save's own states, read as it's parsed, replace these
      if (!File.Exists(path)) return;
      try
      {
        var root = (Dictionary<string, object>)Json.Parse(File.ReadAllText(path));
        foreach (object o in (List<object>)Json.Get(root, "machines") ?? new List<object>())
        {
          var m = (Dictionary<string, object>)o;
          var values = ((Dictionary<string, object>)Json.Get(m, "data") ?? new Dictionary<string, object>())
            .ToDictionary(p => p.Key, p => Json.AsString(p.Value));
          PendingLoads[(Json.AsString(Json.Get(m, "id")), new Vector2Int(Json.AsInt(Json.Get(m, "x")), Json.AsInt(Json.Get(m, "y"))))] = values;
        }
      }
      catch (Exception ex)
      {
        Diag.Error($"Reading custom machines' saved state failed, they start empty: {ex.GetType().Name}: {ex.Message}");
      }
    }
  }

  /// <summary>
  /// Keeps the menu its normal size while the building wobbles (the pot's LateUpdate did this), and
  /// tells the machine when the mouse is over it (the game's hover code only knows its own types).
  /// </summary>
  internal sealed class MachineAntiScale : MonoBehaviour
  {
    private static readonly HarmonyLib.AccessTools.FieldRef<Manager, Component> Hovered = HoveredField();

    private static HarmonyLib.AccessTools.FieldRef<Manager, Component> HoveredField()
    {
      try { return HarmonyLib.AccessTools.FieldRefAccess<Manager, Component>("storedHoverOb"); }
      catch (Exception) { return null; } // the game renamed it: no hover, rather than an error every frame
    }
    private Transform _anti;
    private CustomMachineClass _machine;

    private void Awake()
    {
      _anti = transform.Find("AntiScale");
      _machine = GetComponent<CustomMachineClass>();
    }

    private void LateUpdate()
    {
      Manager manager = Manager.instance;
      if (_machine != null && manager != null && Hovered != null)
      {
        Component hovered = Hovered(manager); // a Collider2D (no Physics2D reference here)
        _machine.HoverCheck(hovered != null && hovered.gameObject == gameObject);
      }
      if (_anti == null) return;
      Vector3 s = transform.localScale;
      var want = new Vector3(1f / s.x, 1f / s.y, 1f);
      if (_anti.localScale != want) _anti.localScale = want; // a write marks the menu's whole hierarchy changed
    }
  }
}
