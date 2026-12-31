using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TinyLib.Internal
{
  /// <summary>
  /// Custom machines (CustomMachineDefinition): copies of a crafting building's BuildingData and
  /// prefab. The copies join Resources.LoadAll("Buildings") (SaveManager.allLoadedBuildingsFromResources),
  /// so saves find them by name; MachineRecipes keeps their recipes apart from the original's.
  /// </summary>
  internal static partial class ContentRegistry
  {
    private sealed class MachineEntry
    {
      public ContentPack Pack;
      public CustomMachineDefinition Def;
      public string FullId; // BuildingData.name, the save key
    }

    private static readonly List<MachineEntry> MachineEntries = new List<MachineEntry>();
    private static readonly List<BuildingData> _builtMachines = new List<BuildingData>();
    private static readonly Dictionary<string, BuildingData> MachinesById = new Dictionary<string, BuildingData>(StringComparer.OrdinalIgnoreCase);
    private static GameObject _machineHolder; // inactive parent, so the prefab copies never run themselves
    private static HarmonyLib.Harmony _harmony;
    private static readonly Dictionary<BuildingData, BuildingData> CopiedFrom = new Dictionary<BuildingData, BuildingData>();
    private static bool _deliveryPatched;
    private static bool _lookPatched;
    private static bool _menuPatched;
    private static readonly Dictionary<BuildingData, CustomMachineDefinition> MachineDefs = new Dictionary<BuildingData, CustomMachineDefinition>();

    /// <summary>A machine's own pictures for the copied building's sprites, swapped in after the Animator each frame.</summary>
    private sealed class MachineLook
    {
      public readonly Dictionary<string, Sprite> ByName = new Dictionary<string, Sprite>(); // game sprite name -> ours
      public readonly Dictionary<Sprite, Sprite> Resolved = new Dictionary<Sprite, Sprite>(); // shown sprite -> what to show (null = leave)
      public readonly HashSet<string> Reported = new HashSet<string>();
    }

    private static readonly Dictionary<BuildingData, MachineLook> Looks = new Dictionary<BuildingData, MachineLook>();

    public static IReadOnlyList<BuildingData> BuiltMachines => _builtMachines;

    public static void AddMachine(ContentPack pack, CustomMachineDefinition def)
    {
      def.Validate();
      string fullId = pack.ItemId(def.Id);
      EnsureIdFree(fullId);
      string key = BuildingKey(pack, def);
      MachineEntry clash = MachineEntries.FirstOrDefault(m => BuildingKey(m.Pack, m.Def) == key);
      if (clash != null)
        throw new ArgumentException($"Machine '{fullId}' would share its name key with '{clash.FullId}' (the game drops digits); rename one.");
      WarnIfLate(fullId);
      MachineEntries.Add(new MachineEntry { Pack = pack, Def = def, FullId = fullId });
    }

    internal static int MachineCount(ContentPack pack) => MachineEntries.Count(e => e.Pack == pack);

    /// <summary>A built machine by full id or by local id within the pack, or null (no error logged).</summary>
    internal static BuildingData FindMachine(ContentPack pack, string id)
    {
      if (string.IsNullOrEmpty(id)) return null;
      if (MachinesById.TryGetValue(id, out var m)) return m;
      return pack != null && MachinesById.TryGetValue(pack.ItemId(id), out m) ? m : null;
    }

    private static void BuildMachines(Dictionary<SpecialBuildingType, BuildingData> stations)
    {
      _builtMachines.Clear();
      MachinesById.Clear();
      CopiedFrom.Clear();
      Looks.Clear();
      MachineDefs.Clear();
      ClassMachines.Clear();
      if (MachineEntries.Count == 0) return;

      if (_machineHolder != null) Object.Destroy(_machineHolder);
      _machineHolder = new GameObject("TinyLib_MachinePrefabs");
      _machineHolder.SetActive(false);
      Object.DontDestroyOnLoad(_machineHolder);

      foreach (var entry in MachineEntries)
      {
        try
        {
          // A machine with its own class is built from a stripped cooking pot.
          SpecialBuildingType baseType = entry.Def.Class != null ? SpecialBuildingType.CookingPot : entry.Def.BaseStation;
          if (stations == null || !stations.TryGetValue(baseType, out BuildingData original))
          {
            Diag.Error($"Skipped machine '{entry.FullId}': couldn't find the game's {baseType} building.");
            continue;
          }
          BuildingData machine = BuildMachine(entry, original);
          _builtMachines.Add(machine);
          MachinesById[entry.FullId] = machine;
          MachineDefs[machine] = entry.Def;
          if (entry.Def.Class == null) CopiedFrom[machine] = original; // crafting copies only
          Diag.Msg(entry.Def.Class != null
                     ? $"Built machine '{entry.Def.DisplayName}' ({entry.FullId}), class {entry.Def.Class.Name}"
                     : $"Built machine '{entry.Def.DisplayName}' ({entry.FullId}), a copy of '{original.name}'");
        }
        catch (Exception ex)
        {
          Diag.Error($"Failed to build machine '{entry.FullId}': {ex.GetType().Name}: {ex.Message}");
        }
      }

      PatchClassMachines();
      PatchFootprints();
      if (CopiedFrom.Count == 0) return; // the rest is for copies of the crafting buildings
      MachineRecipes.Install(_harmony, stations.Values.Concat(CopiedFrom.Keys));
      if (Looks.Count > 0 && !_lookPatched)
      {
        _lookPatched = true;
        foreach (Type t in new[] { typeof(CookingPot), typeof(Oven), typeof(JuiceBarrel), typeof(Windmill), typeof(FermentationRock) })
        {
          try
          {
            _harmony.Patch(HarmonyLib.AccessTools.Method(t, "LateUpdate"),
                           postfix: new HarmonyLib.HarmonyMethod(typeof(ContentRegistry), nameof(MachineLateUpdatePostfix)));
          }
          catch (Exception ex)
          {
            Diag.Error($"Couldn't patch {t.Name}.LateUpdate, so machine pictures may show the original: {ex.GetType().Name}: {ex.Message}");
          }
        }
      }
      if (!_menuPatched && MachineEntries.Any(m => m.Def.Class == null && (m.Def.OnSpawn != null || m.Def.OnRecipeSelected != null)))
      {
        _menuPatched = true;
        foreach (Type t in new[] { typeof(CookingPot), typeof(Oven), typeof(JuiceBarrel), typeof(Windmill), typeof(FermentationRock) })
        {
          try
          {
            _harmony.Patch(HarmonyLib.AccessTools.Method(t, "Awake"),
                           postfix: new HarmonyLib.HarmonyMethod(typeof(ContentRegistry), nameof(MachineAwakePostfix)));
            _harmony.Patch(HarmonyLib.AccessTools.Method(t, "SelectRecipe", new[] { typeof(int) }),
                           postfix: new HarmonyLib.HarmonyMethod(typeof(ContentRegistry), nameof(MachineSelectRecipePostfix)));
          }
          catch (Exception ex)
          {
            Diag.Error($"Couldn't patch {t.Name} for machine menus (OnSpawn/OnRecipeSelected): {ex.GetType().Name}: {ex.Message}");
          }
        }
      }
      if (_deliveryPatched) return;
      _deliveryPatched = true;
      try
      {
        _harmony.Patch(HarmonyLib.AccessTools.Method(typeof(LittleGuy), "AddMaterials"),
                       prefix: new HarmonyLib.HarmonyMethod(typeof(ContentRegistry), nameof(AddMaterialsPrefix)));
      }
      catch (Exception ex)
      {
        Diag.Error($"Couldn't patch LittleGuy.AddMaterials, so workers can't fill custom machines: {ex.GetType().Name}: {ex.Message}");
      }
      try
      {
        _harmony.Patch(HarmonyLib.AccessTools.Method(typeof(Manager), nameof(Manager.SelectAllProductionBuildings)),
                       postfix: new HarmonyLib.HarmonyMethod(typeof(ContentRegistry), nameof(SelectAllPostfix)));
        _harmony.Patch(HarmonyLib.AccessTools.Method(typeof(Manager), nameof(Manager.SelectProductionBuildingOnThisTile)),
                       prefix: new HarmonyLib.HarmonyMethod(typeof(ContentRegistry), nameof(SelectOnTilePrefix)));
      }
      catch (Exception ex)
      {
        Diag.Error($"Couldn't patch the multi-select, so 'select all' mixes custom machines with their originals: {ex.GetType().Name}: {ex.Message}");
      }
    }

    private static BuildingData DataOf(Component c) => c != null ? c.GetComponent<BuildingRef>()?.dataRef : null;

    /// <summary>The game selects by component class, which a copy shares with its original: keep only the clicked building's kind.</summary>
    private static void SelectAllPostfix(Manager __instance, MonoBehaviour type)
    {
      BuildingData kind = DataOf(type);
      if (kind == null) return;
      __instance.selectProductionBuildings.RemoveAll(b => DataOf(b) != kind);
      __instance.multiSelectedProductionBuildingTilemap.ClearAllTiles();
      foreach (MonoBehaviour b in __instance.selectProductionBuildings)
        __instance.multiSelectedProductionBuildingTilemap.SetTile(
          __instance.farmTilemap.WorldToCell(b.GetComponent<BuildingRef>().currentPos), __instance.highlightTile);
    }

    /// <summary>"Select connected" asks this per tile: a different kind of building stops the spread.</summary>
    private static bool SelectOnTilePrefix(GameObject ob, MonoBehaviour type, ref bool __result)
    {
      BuildingData kind = DataOf(type);
      if (kind == null || ob.GetComponent<BuildingRef>()?.dataRef == kind) return true;
      __result = false;
      return false;
    }

    /// <summary>
    /// The game animates crafting buildings with an Animator that sets the sprite every frame, which
    /// runs before LateUpdate. Swap in the machine's own picture for each frame it shows.
    /// </summary>
    // Every crafting machine's BuildingRef, by instance id: the postfix runs on each one every frame, the game's own included.
    private static readonly Dictionary<int, BuildingRef> LookRefs = new Dictionary<int, BuildingRef>();

    private static void MachineLateUpdatePostfix(Component __instance)
    {
      try
      {
        int id = __instance.GetInstanceID();
        if (!LookRefs.TryGetValue(id, out BuildingRef buildingRef))
        {
          buildingRef = __instance.GetComponent<BuildingRef>();
          if (buildingRef != null) LookRefs[id] = buildingRef;
        }
        BuildingData data = buildingRef != null ? buildingRef.dataRef : null;
        if (data == null || !Looks.TryGetValue(data, out MachineLook look)) return;
        // shortcut: only the first SpriteRenderer (the game's machines have one); handle children if a building ever has more.
        SpriteRenderer r = __instance.GetComponentInChildren<SpriteRenderer>();
        Sprite shown = r != null ? r.sprite : null;
        if (shown == null) return;
        if (!look.Resolved.TryGetValue(shown, out Sprite to))
        {
          if (look.ByName.ContainsValue(shown)) to = shown;
          else if (!look.ByName.TryGetValue(shown.name, out to) && look.Reported.Add(shown.name))
            Diag.Warning($"Machine '{data.name}' shows the game's sprite '{shown.name}', which has no picture of its own " +
                         "(add it to AnimationTextures); showing the original.");
          look.Resolved[shown] = to;
        }
        if (to != null && to != shown) r.sprite = to;
      }
      catch (Exception ex)
      {
        Diag.Error($"Machine picture swap failed: {ex.GetType().Name}: {ex.Message}");
      }
    }

    /// <summary>The menu's elements, for writing EditPrefab: UserData/TinyLib/Machines/&lt;id&gt;.txt (the copied building's menu, before EditPrefab).</summary>
    private static void WriteMenuDump(string fullId, GameObject prefab)
    {
      try
      {
        string dir = System.IO.Path.Combine(MelonLoader.Utils.MelonEnvironment.UserDataDirectory, "TinyLib", "Machines");
        System.IO.Directory.CreateDirectory(dir);
        System.IO.File.WriteAllText(System.IO.Path.Combine(dir, fullId + ".txt"), MachineUi.Describe(prefab));
      }
      catch (Exception ex)
      {
        Diag.Warning($"Couldn't write the menu list for '{fullId}': {ex.Message}");
      }
    }

    private static CustomMachineDefinition DefOf(Component machine)
    {
      BuildingData data = machine != null ? machine.GetComponent<BuildingRef>()?.dataRef : null;
      return data != null && MachineDefs.TryGetValue(data, out var def) ? def : null;
    }

    private static void MachineAwakePostfix(Component __instance)
    {
      CustomMachineDefinition def = DefOf(__instance);
      if (def?.OnSpawn == null) return;
      try
      {
        def.OnSpawn(__instance.gameObject);
      }
      catch (Exception ex)
      {
        Diag.Error($"Machine '{def.Id}': OnSpawn failed: {ex.GetType().Name}: {ex.Message}");
      }
    }

    private static void MachineSelectRecipePostfix(Component __instance)
    {
      CustomMachineDefinition def = DefOf(__instance);
      if (def?.OnRecipeSelected == null) return;
      try
      {
        StoredRecipe shown = HarmonyLib.Traverse.Create(__instance).Field("recipe").GetValue<StoredRecipe>();
        def.OnRecipeSelected(__instance.gameObject, Describe(shown));
      }
      catch (Exception ex)
      {
        Diag.Error($"Machine '{def.Id}': OnRecipeSelected failed: {ex.GetType().Name}: {ex.Message}");
      }
    }

    /// <summary>
    /// Workers hand over ingredients by comparing the building to the game's own (data == manager.cookingPot...),
    /// so a copy matched nothing and the items vanished. Pass the original: the game then calls the
    /// machine component on the copy itself.
    /// </summary>
    private static void AddMaterialsPrefix(ref BuildingData data)
    {
      if (data != null && CopiedFrom.TryGetValue(data, out BuildingData original)) data = original;
    }

    private static BuildingData BuildMachine(MachineEntry entry, BuildingData original)
    {
      var def = entry.Def;
      if (original.prefabBuildingObject == null)
        throw new InvalidOperationException($"'{original.name}' has no prefab to copy.");

      BuildingData machine = Object.Instantiate(original); // copies every field, then we change ours
      machine.name = entry.FullId;
      machine.hideFlags = HideFlags.DontUnloadUnusedAsset;
      machine.buildingName = entry.Pack.Id + " " + def.Id; // only used for its translation keys (BuildingKey)
      machine.description = def.Description ?? "";
      machine.notPurchasable = false;
      if (def.Cost >= 0) machine.cost = def.Cost;

      // Copied under an inactive parent: Awake/Start don't run until the game places a copy of it.
      GameObject prefab = Object.Instantiate(original.prefabBuildingObject, _machineHolder.transform);
      prefab.name = entry.FullId;
      BuildingRef buildingRef = prefab.GetComponent<BuildingRef>()
                                ?? throw new InvalidOperationException($"'{original.name}''s prefab has no BuildingRef.");
      buildingRef.dataRef = machine; // the machine classes find their recipes through this
      machine.prefabBuildingObject = prefab;

      LogPrefab(original, prefab);
      if (def.Class != null) MakeClassPrefab(entry, machine, prefab);
      if (IsBig(def.Size)) AddFootprintCollider(prefab, def.Size);

      Sprite originalSprite = original.sprite;
      var look = new MachineLook();
      if (def.AnimationTextures != null)
      {
        foreach (var pair in def.AnimationTextures)
        {
          if (string.IsNullOrEmpty(pair.Key) || pair.Value == null) continue;
          string frame = pair.Key;
          SpriteSlot slot = SpriteSlots.Create(pair.Value, tex => MakeBuildingSprite(tex, entry.FullId + "_" + frame, originalSprite, def.Size),
                                               SpriteKind.Building, "machine " + entry.FullId, "frame " + frame);
          slot.Users.Add(s => { look.ByName[frame] = s; look.Resolved.Clear(); });
          look.ByName[frame] = slot.Sprite;
        }
      }

      if (def.Texture != null)
      {
        var renderers = prefab.GetComponentsInChildren<SpriteRenderer>(true).Where(r => r.sprite != null && r.sprite == originalSprite).ToList();
        if (renderers.Count == 0 && prefab.GetComponent<SpriteRenderer>() != null)
        {
          renderers.Add(prefab.GetComponent<SpriteRenderer>());
          Diag.Warning($"Machine '{entry.FullId}': the prefab doesn't show the shop picture; replaced its main SpriteRenderer instead.");
        }

        SpriteSlot slot = SpriteSlots.Create(def.Texture, tex => MakeBuildingSprite(tex, entry.FullId, originalSprite, def.Size),
                                             SpriteKind.Building, "machine " + entry.FullId, "picture");
        Action<Sprite> use = s =>
        {
          machine.sprite = s;
          foreach (var r in renderers) if (r != null) r.sprite = s;
          if (originalSprite != null) look.ByName[originalSprite.name] = s; // the Animator's idle frame
          look.Resolved.Clear();
        };
        slot.Users.Add(use);
        use(slot.Sprite);
      }
      if (look.ByName.Count > 0) Looks[machine] = look;

      WriteMenuDump(entry.FullId, prefab); // before EditPrefab: the copied building's own menu, to find elements in
      if (def.EditPrefab != null)
      {
        try
        {
          def.EditPrefab(prefab);
        }
        catch (Exception ex)
        {
          Diag.Error($"Machine '{entry.FullId}': EditPrefab failed: {ex.GetType().Name}: {ex.Message}");
        }
      }
      return machine;
    }

    /// <summary>
    /// The same pixels-per-unit and bottom-centre anchor as the building it copies. A machine wider
    /// than a tile is centred on its footprint instead (the building itself stays on the left tile).
    /// </summary>
    private static Sprite MakeBuildingSprite(Texture2D tex, string name, Sprite original, Vector2Int size = default)
    {
      float ppu = original != null ? original.pixelsPerUnit : _pixelsPerUnit;
      float pivotX = original != null ? original.pivot.x / original.rect.width : 0.5f;
      float pivotYPixels = original != null ? original.pivot.y : 0f;
      float pivotXPixels = Mathf.Round(tex.width * pivotX - (Mathf.Max(size.x, 1) - 1) * ppu * 0.5f);
      var pivot = new Vector2(pivotXPixels / tex.width, Mathf.Clamp01(Mathf.Round(pivotYPixels) / tex.height));
      var sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), pivot, ppu, 0, SpriteMeshType.FullRect);
      sprite.name = name;
      sprite.hideFlags = HideFlags.DontUnloadUnusedAsset;
      return sprite;
    }

    /// <summary>What the copied prefab is made of, for drawing custom art (logged once per machine).</summary>
    private static void LogPrefab(BuildingData original, GameObject prefab)
    {
      var parts = prefab.GetComponentsInChildren<SpriteRenderer>(true)
        .Select(r => $"{r.gameObject.name}: {(r.sprite != null ? $"{r.sprite.name} {r.sprite.rect.width}x{r.sprite.rect.height} pivot {r.sprite.pivot} ppu {r.sprite.pixelsPerUnit}" : "no sprite")}");
      var others = prefab.GetComponentsInChildren<Component>(true)
        .Where(c => c != null && !(c is Transform) && !(c is SpriteRenderer))
        .Select(c => c.GetType().Name).Distinct();
      Sprite shop = original.sprite;
      Diag.Msg($"'{original.name}' prefab: {string.Join("; ", parts)}; other components: {string.Join(", ", others)}; shop picture " +
               (shop != null ? $"{shop.name} {shop.rect.width}x{shop.rect.height} pivot {shop.pivot}" : "none"));
    }

    /// <summary>The game's Manager.BuildingNameToTranslatorString, without needing a Manager.</summary>
    private static string BuildingKey(string buildingName) =>
      "building." + new string(buildingName.Where(c => c != ' ' && c != '_' && !char.IsDigit(c)).ToArray()).ToLower();

    private static string BuildingKey(ContentPack pack, CustomMachineDefinition def) => BuildingKey(pack.Id + " " + def.Id);

    /// <summary>key -> English text for every machine's title and description.</summary>
    private static IEnumerable<KeyValuePair<string, string>> MachineTranslations()
    {
      foreach (var m in MachineEntries)
      {
        string key = BuildingKey(m.Pack, m.Def);
        yield return new KeyValuePair<string, string>(key + ".title", m.Def.DisplayName);
        yield return new KeyValuePair<string, string>(key + ".description", m.Def.Description ?? "");
        // The build menu's placing label keeps digits and underscores (Manager L5956).
        string placing = "building." + (m.Pack.Id + " " + m.Def.Id).Replace(" ", "").ToLower();
        if (placing != key) yield return new KeyValuePair<string, string>(placing + ".title", m.Def.DisplayName);
      }
    }
  }
}
