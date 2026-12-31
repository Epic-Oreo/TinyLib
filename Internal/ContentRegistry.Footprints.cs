using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace TinyLib.Internal
{
  /// <summary>
  /// Machines bigger than one tile (CustomMachineDefinition.Size). The game knows one tile per
  /// building, so the building stays on that tile (its "anchor", bottom-left: the game's move and save
  /// code find it there) and TinyLib marks the other tiles of its footprint occupied:
  /// - CanPlaceBuilding: every footprint tile must pass the game's own check.
  /// - InteractWithBuilding (run on placing, loading, moving and snapping back) and CreateBuilding:
  ///   mark the extra tiles (isOccupied + the building's buildingData, but no buildRef, so the save
  ///   doesn't write the building twice), freeing the ones from its last spot.
  /// - RemoveBuildingObj (selling): free them.
  /// - SaveManager.NewSave: unmarked while saving (an occupied tile without a building would drop its
  ///   flooring from the save) and marked again after.
  /// The picture and the click/walk area are offset in BuildMachine instead of moving the building.
  /// </summary>
  internal static partial class ContentRegistry
  {
    private static bool _footprintsPatched;
    private static bool _inFootprintCheck;
    private static readonly Dictionary<BuildingRef, List<Manager.FarmTileData>> Extras = new Dictionary<BuildingRef, List<Manager.FarmTileData>>();

    private static Vector2Int SizeOf(BuildingData data) =>
      data != null && MachineDefs.TryGetValue(data, out var def) ? def.Size : Vector2Int.one;

    private static bool IsBig(Vector2Int size) => size.x > 1 || size.y > 1;

    /// <summary>The footprint's tiles other than the anchor, bottom-left first.</summary>
    private static IEnumerable<Vector2Int> ExtraCells(Vector2Int anchor, Vector2Int size)
    {
      for (int y = 0; y < size.y; y++)
        for (int x = 0; x < size.x; x++)
          if (x != 0 || y != 0) yield return anchor + new Vector2Int(x, y);
    }

    private static void PatchFootprints()
    {
      if (_footprintsPatched || !MachineDefs.Values.Any(d => IsBig(d.Size))) return;
      _footprintsPatched = true;
      void Patch(string what, Action patch)
      {
        try { patch(); }
        catch (Exception ex) { Diag.Error($"Couldn't patch {what} for big machines: {ex.GetType().Name}: {ex.Message}"); }
      }
      Type m = typeof(Manager), self = typeof(ContentRegistry);
      Patch("Manager.CanPlaceBuilding", () => _harmony.Patch(HarmonyLib.AccessTools.Method(m, "CanPlaceBuilding"),
        postfix: new HarmonyLib.HarmonyMethod(self, nameof(CanPlaceFootprintPostfix))));
      Patch("Manager.InteractWithBuilding", () => _harmony.Patch(HarmonyLib.AccessTools.Method(m, nameof(Manager.InteractWithBuilding)),
        postfix: new HarmonyLib.HarmonyMethod(self, nameof(MarkFootprintPostfix))));
      Patch("Manager.CreateBuilding", () => _harmony.Patch(HarmonyLib.AccessTools.Method(m, nameof(Manager.CreateBuilding)),
        postfix: new HarmonyLib.HarmonyMethod(self, nameof(CreatedFootprintPostfix))));
      Patch("Manager.RemoveBuildingObj", () => _harmony.Patch(HarmonyLib.AccessTools.Method(m, "RemoveBuildingObj"),
        postfix: new HarmonyLib.HarmonyMethod(self, nameof(RemovedFootprintPostfix))));
      Patch("SaveManager.NewSave", () => _harmony.Patch(HarmonyLib.AccessTools.Method(typeof(SaveManager), "NewSave"),
        prefix: new HarmonyLib.HarmonyMethod(self, nameof(UnmarkAllForSave)),
        finalizer: new HarmonyLib.HarmonyMethod(self, nameof(RemarkAllAfterSave))));
    }

    private static void CanPlaceFootprintPostfix(Manager __instance, Manager.FarmTileData tile, BuildingData building, ref bool __result)
    {
      if (!__result || _inFootprintCheck || tile == null) return;
      Vector2Int size = SizeOf(building);
      if (!IsBig(size)) return;
      _inFootprintCheck = true; // the calls below come back through this postfix
      try
      {
        var check = HarmonyLib.Traverse.Create(__instance).Method("CanPlaceBuilding", new[] { typeof(Manager.FarmTileData), typeof(BuildingData) });
        foreach (Vector2Int cell in ExtraCells(tile.tilePos, size))
        {
          Manager.FarmTileData t = __instance.GetFarmTileAt(cell.x, cell.y);
          if (t == null || !check.GetValue<bool>(t, building)) { __result = false; return; }
        }
      }
      finally { _inFootprintCheck = false; }
    }

    private static void MarkFootprintPostfix(BuildingRef building) => Mark(building);

    private static void CreatedFootprintPostfix(GameObject __result)
    {
      if (__result != null) Mark(__result.GetComponent<BuildingRef>()); // again: buildingData is set after InteractWithBuilding
    }

    private static void RemovedFootprintPostfix(BuildingRef reff) => Unmark(reff);

    /// <summary>Marks the extra tiles of a big machine at its current anchor tile; frees the ones from where it was.</summary>
    private static void Mark(BuildingRef building)
    {
      if (building == null) return;
      Vector2Int size = SizeOf(building.dataRef);
      if (!IsBig(size)) return;
      Manager manager = Manager.instance;
      if (manager == null) return;
      Vector3 p = building.transform.position;
      Manager.FarmTileData anchor = manager.GetFarmTileAt(Mathf.FloorToInt(p.x), Mathf.FloorToInt(p.y));
      if (anchor == null || anchor.buildRef != building.transform) return; // mid-move, or not placed on a tile

      Unmark(building);
      var marked = new List<Manager.FarmTileData>();
      foreach (Vector2Int cell in ExtraCells(anchor.tilePos, size))
      {
        Manager.FarmTileData t = manager.GetFarmTileAt(cell.x, cell.y);
        if (t == null) continue;
        t.isOccupied = true;
        t.buildingData = anchor.buildingData;
        marked.Add(t);
        ReScanTile(manager, t); // workers walk around it
      }
      Extras[building] = marked;
    }

    private static void Unmark(BuildingRef building)
    {
      if (building == null || !Extras.TryGetValue(building, out var tiles)) return;
      Extras.Remove(building);
      Manager manager = Manager.instance;
      foreach (var t in tiles)
      {
        if (t == null || t.buildRef != null) continue; // something else is there now
        t.isOccupied = false;
        t.buildingData = null;
        // The game's own rescan reaches one tile around the anchor's corner, so it can miss these.
        if (manager != null) ReScanTile(manager, t);
      }
    }

    // Delayed by the game past this frame, so a building sold just now is gone when the paths are redone.
    private static void ReScanTile(Manager manager, Manager.FarmTileData t) =>
      manager.ReScan(new Vector3(t.tilePos.x + 0.5f, t.tilePos.y + 0.5f, 0f));

    private static readonly List<(Manager.FarmTileData tile, Manager.BuildingRefInTile data)> UnmarkedForSave =
      new List<(Manager.FarmTileData, Manager.BuildingRefInTile)>();

    private static void UnmarkAllForSave()
    {
      foreach (var key in Extras.Keys.Where(k => k == null).ToList()) Extras.Remove(key); // destroyed (scene change)
      UnmarkedForSave.Clear();
      foreach (var t in Extras.Values.SelectMany(tiles => tiles))
      {
        if (t == null || t.buildRef != null || !t.isOccupied) continue;
        UnmarkedForSave.Add((t, t.buildingData));
        t.isOccupied = false;
        t.buildingData = null;
      }
    }

    private static Exception RemarkAllAfterSave(Exception __exception)
    {
      // The same tiles put back as they were, not through Mark: that skips a machine being moved right now, and rescans.
      foreach (var (tile, data) in UnmarkedForSave)
      {
        tile.isOccupied = true;
        tile.buildingData = data;
      }
      UnmarkedForSave.Clear();
      return __exception;
    }

    /// <summary>
    /// For BuildMachine: a solid 1x1 box on each extra tile so workers walk around the whole footprint.
    /// The game's stripped Physics2D has no collider size/offset setters, so these are child objects
    /// placed by their transform (a new BoxCollider2D is 1x1). They're untagged: the game opens a
    /// building's menu from the collider it hits, so only the placed (left) tile's own collider clicks.
    /// </summary>
    private static void AddFootprintCollider(GameObject prefab, Vector2Int size)
    {
      foreach (Vector2Int cell in ExtraCells(Vector2Int.zero, size))
      {
        var part = new GameObject("TinyLib footprint " + cell.x + "," + cell.y);
        part.layer = prefab.layer;
        part.transform.SetParent(prefab.transform, false);
        part.transform.localPosition = new Vector3(cell.x, cell.y, 0f);
        part.transform.localScale = new Vector3(0.9f, 0.9f, 1f);
        part.AddComponent<BoxCollider2D>();
      }
    }
  }
}
