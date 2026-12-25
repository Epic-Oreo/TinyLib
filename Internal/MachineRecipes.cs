using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace TinyLib.Internal
{
  /// <summary>
  /// Gives every crafting building its own recipe lists, so a custom machine and the building it
  /// copies don't mix recipes.
  ///
  /// Each crafting class (Oven, CookingPot...) keeps four statics shared by every instance:
  /// allItemsWithRecipesOfThisType, availableRecipes, availableRecipesDict, checkedRecipesThisFrame.
  /// We keep one copy of those four per BuildingData and swap the right copy into the statics
  /// around every method that touches them (found by scanning the IL, coroutines included).
  ///
  /// Who "owns" the statics is tracked (Kind.Current), so nothing is copied while the same
  /// building keeps running. A call from outside any machine method leaves its building's lists
  /// in place (no copy back). CheckAllRecipes then also puts the union of every building's
  /// recipes in allItemsWithRecipesOfThisType only (UnionShown): SaveManager.Load reads it right
  /// after to look saved recipes up by output item id, then finds the index in availableRecipes,
  /// which must stay the building's own. Load is async, so it can't be patched around.
  /// SaveManager.NewSave also reads availableRecipes by index for every building in one go, so a
  /// postfix rewrites the two saved recipe ids per machine from its own lists.
  ///
  /// Only installed when a custom machine exists; the game is untouched otherwise.
  /// </summary>
  internal static class MachineRecipes
  {
    private sealed class State
    {
      public List<StoredRecipe> All;
      public List<StoredRecipe> Available;
      public Dictionary<StoredRecipe, bool> Dict = new Dictionary<StoredRecipe, bool>();
      public bool Checked;
    }

    private sealed class Kind
    {
      public Type Type;
      public FieldInfo All, Available, Dict, Checked, MyRef;
      public readonly List<BuildingData> Buildings = new List<BuildingData>();
      public readonly Dictionary<BuildingData, State> States = new Dictionary<BuildingData, State>();
      public readonly State Union = new State();
      public State Current; // whose values the statics hold right now
      public bool UnionShown; // allItemsWithRecipesOfThisType holds Union.All instead of Current's
      public bool Filled;
      public int ResetFrame = -1; // Time.frameCount of the last LateUpdate reset
    }

    private sealed class Token
    {
      public Kind Kind;
      public State Previous; // null = nothing swapped
      public bool ShowUnion;
    }

    private static readonly Type[] MachineTypes = { typeof(CookingPot), typeof(Oven), typeof(JuiceBarrel), typeof(Windmill), typeof(FermentationRock) };
    private static readonly Dictionary<Type, Kind> Kinds = new Dictionary<Type, Kind>();
    private static readonly Dictionary<Type, FieldInfo> OuterThis = new Dictionary<Type, FieldInfo>(); // coroutine -> its <>4__this
    private static bool _installed;
    private static int _depth; // machine calls in progress, so nested ones swap back on exit

    internal static bool Installed => _installed;

    /// <summary>
    /// Sets up the per-building lists for <paramref name="buildings"/> (the game's own crafting
    /// buildings and every custom machine), and patches the machine classes the first time.
    /// </summary>
    internal static void Install(HarmonyLib.Harmony harmony, IEnumerable<BuildingData> buildings)
    {
      foreach (Type type in MachineTypes)
      {
        if (!Kinds.ContainsKey(type)) Kinds[type] = MakeKind(type);
        Kind kind = Kinds[type];
        kind.Buildings.Clear();
        kind.States.Clear();
        kind.Filled = false;
      }
      foreach (BuildingData b in buildings.Where(b => b != null).Distinct())
      {
        Kind kind = KindFor(b.specialBuildingType);
        if (kind != null) kind.Buildings.Add(b);
      }

      if (_installed) return;
      _installed = true;

      var prefix = new HarmonyMethod(typeof(MachineRecipes), nameof(MachinePrefix));
      var finalizer = new HarmonyMethod(typeof(MachineRecipes), nameof(MachineFinalizer));
      var latePrefix = new HarmonyMethod(typeof(MachineRecipes), nameof(LateUpdatePrefix));
      int patched = 0;
      foreach (Kind kind in Kinds.Values)
      {
        var statics = new HashSet<FieldInfo> { kind.All, kind.Available, kind.Dict, kind.Checked };
        foreach (MethodInfo method in MethodsTouching(kind.Type, statics))
        {
          try
          {
            // LateUpdate runs on every machine every frame and only clears checkedRecipesThisFrame: no list swap for it.
            if (method.Name == "LateUpdate" && method.DeclaringType == kind.Type) harmony.Patch(method, prefix: latePrefix);
            else harmony.Patch(method, prefix: prefix, finalizer: finalizer);
            patched++;
          }
          catch (Exception ex)
          {
            Diag.Error($"Machine recipes: couldn't patch {kind.Type.Name}.{method.Name}: {ex.GetType().Name}: {ex.Message}");
          }
        }
      }

      Patch(harmony, AccessTools.Method(typeof(RecipeGridSelector), nameof(RecipeGridSelector.SelectRecipe),
                                        new[] { typeof(Transform), typeof(MonoBehaviour), typeof(Item) }),
            nameof(SelectRecipePrefix), nameof(ScopeFinalizer));
      Patch(harmony, AccessTools.Method(typeof(SaveManager), "Awake"), null, null, nameof(SaveManagerAwakePostfix));
      Patch(harmony, AccessTools.Method(typeof(SaveManager), "NewSave"), null, null, nameof(NewSavePostfix));
      Diag.Msg($"Machine recipes: {patched} machine methods patched; each crafting building has its own recipe lists.");
    }

    // ============================================================================================
    // Public scope (TinyMultiplayer and other mods that read the machine statics directly)
    // ============================================================================================

    /// <summary>While the returned object isn't disposed, the statics hold <paramref name="machine"/>'s lists.</summary>
    internal static IDisposable Scope(Component machine)
    {
      Token token = Enter(machine, false);
      _depth++;
      return new Leaver(token);
    }

    private sealed class Leaver : IDisposable
    {
      private Token _token;
      public Leaver(Token token) { _token = token; }

      public void Dispose()
      {
        if (_depth > 0) _depth--;
        Token t = _token;
        _token = null;
        if (t?.Previous != null) Swap(t.Kind, t.Previous);
      }
    }

    // ============================================================================================
    // Patches
    // ============================================================================================

    private static void MachinePrefix(object __instance, MethodBase __originalMethod, out Token __state)
    {
      __state = null;
      try
      {
        Component machine = MachineOf(__instance);
        __state = Enter(machine, __originalMethod.Name == "CheckAllRecipes");
        if (__state != null && __originalMethod.Name == "StartProductionOfItemAtStart")
          KeepOwnRecipes(machine, __state.Kind);
      }
      catch (Exception ex)
      {
        Diag.Error($"Machine recipes: {__originalMethod.Name}: {ex.GetType().Name}: {ex.Message}");
      }
      _depth++;
    }

    /// <summary>
    /// The game's LateUpdate clears the kind's shared "checked this frame" flag. Do that once a frame for every
    /// building's copy instead of swapping each machine's lists in and out around it.
    /// </summary>
    private static void LateUpdatePrefix(Component __instance)
    {
      if (!Kinds.TryGetValue(__instance.GetType(), out Kind kind)) return;
      int frame = Time.frameCount;
      if (kind.ResetFrame == frame) return;
      kind.ResetFrame = frame;
      foreach (State s in kind.States.Values) s.Checked = false;
      kind.Union.Checked = false;
      kind.Checked.SetValue(null, false); // the statics hold kind.Current's copy
    }

    private static void MachineFinalizer(Token __state)
    {
      if (_depth > 0) _depth--;
      if (__state == null) return;
      try
      {
        if (_depth > 0)
        {
          if (__state.Previous != null) Swap(__state.Kind, __state.Previous); // nested: give the caller its lists back
        }
        else if (__state.ShowUnion)
        {
          __state.Kind.Current.All = (List<StoredRecipe>)__state.Kind.All.GetValue(null);
          __state.Kind.All.SetValue(null, __state.Kind.Union.All);
          __state.Kind.UnionShown = true;
        }
        // Otherwise leave this building's lists in place: the next call is most likely the same building.
      }
      catch (Exception ex)
      {
        Diag.Error($"Machine recipes: swapping back failed: {ex.GetType().Name}: {ex.Message}");
      }
    }

    private static void SelectRecipePrefix(MonoBehaviour building, out Token __state)
    {
      __state = null;
      try
      {
        __state = Enter(building, false);
      }
      catch (Exception ex)
      {
        Diag.Error($"Machine recipes: RecipeGridSelector.SelectRecipe: {ex.GetType().Name}: {ex.Message}");
      }
      _depth++;
    }

    private static void ScopeFinalizer(Token __state)
    {
      if (_depth > 0) _depth--;
      if (__state?.Previous != null) Swap(__state.Kind, __state.Previous);
    }

    /// <summary>A new farm or menu: the game empties the recipe lists it can see, so empty every building's.</summary>
    private static void SaveManagerAwakePostfix()
    {
      try
      {
        foreach (Kind kind in Kinds.Values)
        {
          if (kind.Current == null) continue;
          Flush(kind);
          foreach (State s in kind.States.Values.Concat(new[] { kind.Union }))
          {
            s.Available?.Clear();
            s.Dict?.Clear();
            s.Checked = false;
          }
          Load(kind, kind.Current);
        }
      }
      catch (Exception ex)
      {
        Diag.Error($"Machine recipes: reset failed: {ex.GetType().Name}: {ex.Message}");
      }
    }

    /// <summary>
    /// NewSave saves each machine's chosen recipes as availableRecipes[index].itemHoldingRecipe.Id,
    /// reading the statics for every building in one go. Redo those two ids with each machine's own
    /// lists (same rules as the game: L1910 and L1957).
    /// </summary>
    private static void NewSavePostfix(SaveManager.SaveObject[] __result)
    {
      try
      {
        var infos = __result?.Where(o => o?.saveBuildingInfoDatasList != null).SelectMany(o => o.saveBuildingInfoDatasList).ToList();
        var buildings = Manager.instance?.allBuildings;
        if (infos == null || infos.Count == 0 || buildings == null) return;

        var byTile = new Dictionary<Vector2Int, SaveManager.SaveBuildingInfo>();
        foreach (var info in infos) if (info != null) byTile[info.tilePos] = info;

        foreach (GameObject ob in buildings)
        {
          if (ob == null) continue;
          Component machine = MachineTypes.Select(t => ob.GetComponent(t)).FirstOrDefault(c => c != null);
          if (machine == null) continue;
          Vector3 p = ob.transform.position; // CreateBuilding puts it at the tile + (0.5, 0.5)
          if (!byTile.TryGetValue(new Vector2Int(Mathf.FloorToInt(p.x), Mathf.FloorToInt(p.y)), out var info)) continue;

          Kind kind = Kinds[machine.GetType()];
          using (Scope(machine))
          {
            var available = (List<StoredRecipe>)kind.Available.GetValue(null);
            info.special_lockedItemHoldingRecipe = SavedId(available, Traverse.Create(machine).Field("currentlyLockedRecipe").GetValue<int>());
            info.special_producingItemHoldingRecipe = SavedId(available, Traverse.Create(machine).Field("currentlySelectedRecipe").GetValue<int>());
          }
        }
      }
      catch (Exception ex)
      {
        Diag.Error($"Machine recipes: fixing saved recipes failed: {ex.GetType().Name}: {ex.Message}");
      }
    }

    /// <summary>
    /// After a load, a machine resumes with the recipe Load looked up by output item id among every
    /// building of its kind, so it can get another building's: the cooking pot's Maple Syrup (2 sap)
    /// in an evaporator that makes it from 1, or (saves from before the NewSave fix) Apple Candy.
    /// Swap in this building's own recipe for the same item, or its first recipe if it doesn't make it.
    /// </summary>
    private static void KeepOwnRecipes(Component machine, Kind kind)
    {
      List<StoredRecipe> own = kind.Current?.All;
      var available = (List<StoredRecipe>)kind.Available.GetValue(null);
      if (own == null || own.Count == 0) return;
      var t = Traverse.Create(machine);
      foreach (var (field, index) in new[] { ("recipe", "currentlySelectedRecipe"), ("lockedRecipe", "currentlyLockedRecipe") })
      {
        var current = t.Field(field).GetValue<StoredRecipe>();
        // lockedRecipe is a copy (CreateLockedRecipe), so compare the CraftingRecipe it points at.
        if (current?.itemHoldingRecipe == null || own.Any(r => r.recipeRef == current.recipeRef)) continue;
        StoredRecipe sameItem = own.FirstOrDefault(r => r.itemHoldingRecipe == current.itemHoldingRecipe);
        StoredRecipe fixedRecipe = sameItem ?? own[0];
        t.Field(field).SetValue(fixedRecipe);
        t.Field(index).SetValue(available != null ? Math.Max(0, available.IndexOf(fixedRecipe)) : 0);
        if (sameItem != null) continue; // another building's recipe for the same item: expected, not a problem
        Diag.Warning($"Machine recipes: '{(kind.MyRef.GetValue(machine) as BuildingRef)?.dataRef?.name}' loaded with " +
                     $"'{current.itemHoldingRecipe.itemName}', which it can't make; switched to '{fixedRecipe.itemHoldingRecipe?.itemName}'.");
      }
    }

    private static string SavedId(List<StoredRecipe> available, int index)
    {
      if (available == null || available.Count == 0 || available.Count <= index) return "";
      StoredRecipe r = available[Math.Max(0, index)];
      return r?.itemHoldingRecipe != null ? r.itemHoldingRecipe.Id : "";
    }

    // ============================================================================================
    // Swapping
    // ============================================================================================

    /// <returns>What to swap back to, or null when nothing changed.</returns>
    private static Token Enter(Component machine, bool endOnUnion)
    {
      if (machine == null || !Kinds.TryGetValue(machine.GetType(), out Kind kind)) return null;
      BuildingData building = (kind.MyRef.GetValue(machine) as BuildingRef)?.dataRef
                              ?? machine.GetComponent<BuildingRef>()?.dataRef;
      if (building == null || !EnsureFilled(kind)) return null;

      State mine = StateFor(kind, building);
      State previous;
      if (kind.Current == mine)
      {
        previous = null;
        if (kind.UnionShown) HideUnion(kind);
      }
      else
      {
        previous = Swap(kind, mine);
      }
      return new Token { Kind = kind, Previous = previous, ShowUnion = endOnUnion };
    }

    /// <summary>Puts <paramref name="target"/>'s lists in the statics; returns whose they were.</summary>
    private static State Swap(Kind kind, State target)
    {
      State previous = kind.Current;
      if (previous == target) return previous;
      Flush(kind);
      Load(kind, target);
      return previous;
    }

    private static void HideUnion(Kind kind)
    {
      kind.UnionShown = false;
      kind.All.SetValue(null, kind.Current.All);
    }

    /// <summary>Statics -> their owner (the game may have replaced a list or set the flag).</summary>
    private static void Flush(Kind kind)
    {
      State s = kind.Current;
      if (s == null) return;
      if (kind.UnionShown) HideUnion(kind); // the union list isn't the owner's
      s.All = (List<StoredRecipe>)kind.All.GetValue(null);
      s.Available = (List<StoredRecipe>)kind.Available.GetValue(null);
      s.Dict = (Dictionary<StoredRecipe, bool>)kind.Dict.GetValue(null);
      s.Checked = (bool)kind.Checked.GetValue(null);
    }

    private static void Load(Kind kind, State s)
    {
      kind.All.SetValue(null, s.All);
      kind.Available.SetValue(null, s.Available);
      kind.Dict.SetValue(null, s.Dict ?? (s.Dict = new Dictionary<StoredRecipe, bool>()));
      kind.Checked.SetValue(null, s.Checked);
      kind.Current = s;
      kind.UnionShown = false;
    }

    /// <summary>Builds every building's recipe list (the game's own rule) and the union, once items exist.</summary>
    private static bool EnsureFilled(Kind kind)
    {
      if (kind.Filled) return true;
      if (SaveManager.allLoadedItemsFromResources == null || SaveManager.allLoadedItemsFromResources.Count == 0) return false;

      // The statics were the game's until now: they become the union's.
      if (kind.Current == null) kind.Current = kind.Union;
      Flush(kind);
      kind.Filled = true;
      kind.States.Clear();
      var union = new List<StoredRecipe>();
      foreach (BuildingData b in kind.Buildings)
        union.AddRange(StateFor(kind, b).All);
      kind.Union.All = union;
      if (kind.Union.Available == null) kind.Union.Available = new List<StoredRecipe>();
      Load(kind, kind.Union);
      Diag.Msg($"Machine recipes {kind.Type.Name}: " +
               string.Join(", ", kind.Buildings.Select(b => $"{b.name} {kind.States[b].All.Count}")));
      return true;
    }

    private static State StateFor(Kind kind, BuildingData building)
    {
      if (kind.States.TryGetValue(building, out State s)) return s;
      s = new State { All = new List<StoredRecipe>() };
      // Same as the game's CheckAllRecipes: the first recipe on each item for this building.
      foreach (Item item in SaveManager.allLoadedItemsFromResources)
      {
        Item.CraftingRecipe recipe = item?.recipes?.Find(r => r != null && r.buildingUsedToCraft == building);
        if (recipe != null) s.All.Add(new StoredRecipe { recipeRef = recipe, itemHoldingRecipe = item });
      }
      kind.States[building] = s;
      if (!kind.Buildings.Contains(building))
        Diag.Warning($"Machine recipes: '{building.name}' isn't a known {kind.Type.Name}; saved recipes in it may not load.");
      return s;
    }

    // ============================================================================================
    // Setup helpers
    // ============================================================================================

    private static Kind MakeKind(Type type)
    {
      const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
      FieldInfo Need(string name, BindingFlags f) =>
        type.GetField(name, f) ?? throw new MissingFieldException(type.Name, name);
      return new Kind
      {
        Type = type,
        All = Need("allItemsWithRecipesOfThisType", flags),
        Available = Need("availableRecipes", flags),
        Dict = Need("availableRecipesDict", flags),
        Checked = Need("checkedRecipesThisFrame", flags),
        MyRef = Need("myRef", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic),
      };
    }

    private static Kind KindFor(SpecialBuildingType type)
    {
      switch (type)
      {
        case SpecialBuildingType.CookingPot: return Kinds[typeof(CookingPot)];
        case SpecialBuildingType.Oven: return Kinds[typeof(Oven)];
        case SpecialBuildingType.Keg: return Kinds[typeof(JuiceBarrel)];
        case SpecialBuildingType.Windmill: return Kinds[typeof(Windmill)];
        case SpecialBuildingType.FermentationRock: return Kinds[typeof(FermentationRock)];
        default: return null;
      }
    }

    /// <summary>The machine a patched method runs for: itself, or the machine a coroutine belongs to.</summary>
    private static Component MachineOf(object instance)
    {
      if (instance is Component c) return c;
      if (instance == null) return null;
      Type t = instance.GetType();
      if (!OuterThis.TryGetValue(t, out FieldInfo f))
        OuterThis[t] = f = t.GetField("<>4__this", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
      return f?.GetValue(instance) as Component;
    }

    /// <summary>The class's instance methods (and its coroutines' MoveNext) whose IL reads or writes the statics.</summary>
    private static IEnumerable<MethodInfo> MethodsTouching(Type type, HashSet<FieldInfo> statics)
    {
      const BindingFlags flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
      var candidates = type.GetMethods(flags).Select(m => (Method: m, Owner: type))
        .Concat(type.GetNestedTypes(BindingFlags.NonPublic | BindingFlags.Public)
                    .SelectMany(n => n.GetMethods(flags).Select(m => (Method: m, Owner: n))));

      foreach (var (method, owner) in candidates)
      {
        if (method.IsAbstract || method.ContainsGenericParameters || method.GetMethodBody() == null) continue;
        bool touches;
        try
        {
          touches = PatchProcessor.ReadMethodBody(method).Any(op =>
            (op.Key == OpCodes.Ldsfld || op.Key == OpCodes.Stsfld || op.Key == OpCodes.Ldsflda)
            && op.Value is FieldInfo f && statics.Contains(f));
        }
        catch (Exception ex)
        {
          Diag.Warning($"Machine recipes: couldn't read {owner.Name}.{method.Name}: {ex.Message}");
          continue;
        }
        if (!touches) continue;

        bool onMachine = owner == type && !method.IsStatic;
        bool coroutine = owner != type && !method.IsStatic
                         && owner.GetField("<>4__this", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.FieldType == type;
        if (onMachine || coroutine)
          yield return method;
        else
          Diag.Warning($"Machine recipes: {owner.Name}.{method.Name} uses the recipe lists with no machine to tell whose; left as is.");
      }
    }

    private static void Patch(HarmonyLib.Harmony harmony, MethodInfo target, string prefix, string finalizer, string postfix = null)
    {
      if (target == null)
      {
        Diag.Error($"Machine recipes: a game method to patch is missing ({prefix ?? postfix}); custom machines may mix recipes.");
        return;
      }
      try
      {
        harmony.Patch(target,
                      prefix: prefix != null ? new HarmonyMethod(typeof(MachineRecipes), prefix) : null,
                      postfix: postfix != null ? new HarmonyMethod(typeof(MachineRecipes), postfix) : null,
                      finalizer: finalizer != null ? new HarmonyMethod(typeof(MachineRecipes), finalizer) : null);
      }
      catch (Exception ex)
      {
        Diag.Error($"Machine recipes: couldn't patch {target.DeclaringType?.Name}.{target.Name}: {ex.GetType().Name}: {ex.Message}");
      }
    }
  }
}
