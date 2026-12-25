using System;
using HarmonyLib;
using UnityEngine;

namespace TinyLib.Internal
{
  /// <summary>
  /// Beehives sometimes keep their hover display (range outline and pollen popup) after the mouse
  /// has left, until each was stacked on screen (seen 2026-12-10, cause not found: the game's
  /// SelectNGrab unhovers before it hovers a new one). Switch off any hive showing it that isn't the
  /// one the game says is hovered.
  /// </summary>
  internal static class HoverGuard
  {
    private static readonly AccessTools.FieldRef<Beehive, bool> Hovered = Field<Beehive, bool>("hovered");
    private static readonly AccessTools.FieldRef<Manager, Component> StoredHover = Field<Manager, Component>("storedHoverOb");

    private static AccessTools.FieldRef<T, F> Field<T, F>(string name)
    {
      try { return AccessTools.FieldRefAccess<T, F>(name); }
      catch (Exception) { return null; } // renamed in a game update: no guard
    }

    public static void Update()
    {
      Manager m = Manager.instance;
      if (m == null || m.allBeehives == null || Hovered == null || StoredHover == null) return;
      Component stored = StoredHover(m);
      Beehive current = stored != null ? stored.GetComponent<Beehive>() : null;
      foreach (Beehive hive in m.allBeehives)
      {
        if (hive == null || hive == current || !Hovered(hive)) continue;
        try { hive.CheckBeehiveUIStuff(enable: false); }
        catch (Exception ex) { Diag.Warning($"Couldn't hide a beehive's hover display: {ex.GetType().Name}: {ex.Message}"); }
      }
    }
  }
}
