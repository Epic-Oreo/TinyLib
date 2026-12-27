using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace TinyLib.Internal
{
  /// <summary>
  /// Custom hats (CustomItemDefinition.HatTexture). Each hat item gets a CosmeticData linked both ways,
  /// added to Resources.LoadAll("Cosmetics") so the game finds it in its list (Manager.allCosmeticDatas)
  /// and when loading a worker's saved hatID. The wardrobe only lists unlocked cosmetics, so a custom
  /// hat is unlocked the first time the wardrobe opens while the player owns one; its unlock never
  /// adds a shop slot (the game's UnlockCosmetic would make it buyable).
  /// </summary>
  internal static partial class ContentRegistry
  {
    private static readonly List<CosmeticData> _builtHats = new List<CosmeticData>();
    // The game's hats are 16x16 with the pivot at pixel (8, 6) (crown, top hat).
    private static readonly Vector2 HatPivot = new Vector2(0.5f, 0.375f);

    private static void BuildHat(string fullId, CustomItemDefinition d, Item item)
    {
      SpriteSlot slot = SpriteSlots.Create(d.HatTexture, tex => MakeSprite(tex, fullId + "_hat", HatPivot),
                                           SpriteKind.Item, "item " + fullId, "hat");
      var hat = ScriptableObject.CreateInstance<CosmeticData>();
      hat.name = fullId;
      hat.idNum = HatId(fullId);
      hat.cosmeticType = Manager.CosmeticType.Hat;
      hat.cosmeticName = d.DisplayName;
      hat.cosmeticDescription = d.Description ?? "";
      hat.mainSprite = slot.Sprite;
      hat.linkedItem = item;
      hat.hideFlags = HideFlags.DontUnloadUnusedAsset;
      slot.Users.Add(s => hat.mainSprite = s);
      item.linkedCosmetic = hat;

      CosmeticData clash = _builtHats.Find(h => h.idNum == hat.idNum);
      if (clash != null)
        Diag.Error($"Hat '{fullId}' has the same save number as '{clash.name}'; rename one of them.");
      _builtHats.Add(hat);
    }

    /// <summary>The number a worker's hat is saved as: stable (from the id), far above the game's own.</summary>
    internal static int HatId(string fullId)
    {
      uint h = 2166136261; // FNV-1a
      foreach (char c in fullId.ToLowerInvariant()) { h ^= c; h *= 16777619; }
      return 1000000 + (int)(h % 1000000000u);
    }

    private static bool IsCustomHat(Manager.CosmeticType type, int id) =>
      _builtHats.Exists(h => h.cosmeticType == type && h.idNum == id);

    private static void ApplyCosmeticPatches(HarmonyLib.Harmony harmony)
    {
      try
      {
        harmony.Patch(AccessTools.Method(typeof(Manager), nameof(Manager.UnlockCosmetic)),
          prefix: new HarmonyMethod(typeof(ContentRegistry), nameof(UnlockCosmeticPrefix)));
        harmony.Patch(AccessTools.Method(typeof(Manager), nameof(Manager.LittleGuy_OpenCosmeticsSelectionMenu)),
          prefix: new HarmonyMethod(typeof(ContentRegistry), nameof(OpenWardrobePrefix)));
        harmony.Patch(AccessTools.Method(typeof(Manager), nameof(Manager.LittleGuy_EquipCosmetic)),
          prefix: new HarmonyMethod(typeof(ContentRegistry), nameof(EquipHatPrefix)),
          postfix: new HarmonyMethod(typeof(ContentRegistry), nameof(EquipHatPostfix)));
      }
      catch (Exception ex)
      {
        Diag.Error("Failed to patch the wardrobe; custom hats can't be worn: " + ex.Message);
      }
    }

    /// <summary>Custom hats (e.g. from a loaded save) are unlocked without a shop slot.</summary>
    private static bool UnlockCosmeticPrefix(Manager __instance, Manager.CosmeticType type, int id)
    {
      if (!IsCustomHat(type, id)) return true;
      Unlock(__instance, _builtHats.Find(h => h.cosmeticType == type && h.idNum == id));
      return false;
    }

    private static void OpenWardrobePrefix(Manager __instance)
    {
      try
      {
        foreach (CosmeticData hat in _builtHats)
        {
          var owned = __instance.inventory.Find(x => x.itemRef == hat.linkedItem);
          if (owned != null && owned.amountInStack > 0) Unlock(__instance, hat);
        }
      }
      catch (Exception ex)
      {
        Diag.Error("Error unlocking custom hats: " + ex.Message);
      }
    }

    /// <summary>
    /// The game puts a hat that's taken off back only if storage or the shop still lists it, and custom hats
    /// aren't in the shop: the last one would be lost. Remembers such a hat for the postfix.
    /// </summary>
    private static void EquipHatPrefix(Manager __instance, LittleGuy guy, out CosmeticData __state)
    {
      CosmeticData worn = guy != null ? guy.CosmeticHat : null;
      __state = worn != null && worn.linkedItem != null && _builtHats.Contains(worn)
                && !__instance.inventory.Exists(x => x != null && x.itemRef == worn.linkedItem)
                && !__instance.availableItemsForShop.Contains(worn.linkedItem) ? worn : null;
    }

    private static void EquipHatPostfix(Manager __instance, LittleGuy guy, CosmeticData __state)
    {
      if (__state == null || guy.CosmeticHat == __state) return;
      __instance.AddItems(new List<LittleGuy.ItemHeld> { new LittleGuy.ItemHeld { item = __state.linkedItem } });
      __instance.LittleGuy_OpenCosmeticsSelectionMenu(0, guy); // list it again, as the game's own equip ends
      __instance.littleGuyCosmetic_PopulatedMenu.gameObject.SetActive(true);
    }

    private static void Unlock(Manager manager, CosmeticData hat)
    {
      if (hat == null || manager.unlockedCosmeticDatas.Exists(x => x.dataRef == hat)) return;
      manager.unlockedCosmeticDatas.Add(new Manager.CosmeticUnlock { dataRef = hat, unlocked = true });
    }
  }
}
