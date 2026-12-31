using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace TinyLib.Internal
{
  /// <summary>
  /// Custom animals (CustomAnimalDefinition): copies of a game animal's AnimalData, AnimalPurchaseData
  /// and prefab, appended to SaveManager.allAnimals / animalPurchaseDatas in SaveManager.Awake.
  ///
  /// The game saves animals and deliveries by index into those lists and stops loading the whole farm
  /// when an index is missing, so custom ones never go in the game's save: a NewSave postfix moves
  /// them to UserData/TinyLib/Saves/animals_slot&lt;N&gt;.json, and a PostStartStuff prefix (after the
  /// game has loaded its own animals) spawns them again. The same prefix clones a shop tile and adds
  /// the goal unlock, before GenerateShopItemsAsync shows the tiles of unlocked animals.
  /// </summary>
  internal static partial class ContentRegistry
  {
    private sealed class AnimalEntry
    {
      public ContentPack Pack;
      public CustomAnimalDefinition Def;
      public string FullId;
      public AnimalData Data;
      public AnimalData BaseData;
      public AnimalPurchaseData Purchase;
      public AnimalPurchaseData BasePurchase;
      public Sprite ShopSprite;
      // Translation keys copied from the base animal's: base key -> ours (filled as tiles are patched).
      public readonly Dictionary<string, string> KeyPairs = new Dictionary<string, string>();
      public string TypeKey => Data != null ? Data.name.Replace("a_", "").ToLower() : null; // as the game does (Manager.AddAnimalSlot)
      public string BaseTypeKey => BaseData != null ? BaseData.name.Replace("a_", "").ToLower() : null;
    }

    private static readonly List<AnimalEntry> AnimalEntries = new List<AnimalEntry>();
    private static readonly Dictionary<AnimalData, MachineLook> AnimalLooks = new Dictionary<AnimalData, MachineLook>();
    private static GameObject _animalHolder;
    private static bool _animalsBuilt;
    private static Manager _animalsLoadedFor;

    public static void AddAnimal(ContentPack pack, CustomAnimalDefinition def)
    {
      def.Validate();
      string fullId = pack.ItemId(def.Id);
      if (AnimalEntries.Any(a => a.FullId == fullId))
        throw new ArgumentException($"Animal '{fullId}' is already registered.");
      if (_animalsBuilt)
        Diag.Warning($"Animal '{fullId}' was registered after the game loaded; it won't appear until the game restarts.");
      AnimalEntries.Add(new AnimalEntry { Pack = pack, Def = def, FullId = fullId });
    }

    internal static int AnimalCount(ContentPack pack) => AnimalEntries.Count(e => e.Pack == pack);

    private static void PatchAnimals(HarmonyLib.Harmony harmony)
    {
      try
      {
        harmony.Patch(AccessTools.Method(typeof(SaveManager), "Awake"),
                      postfix: new HarmonyMethod(typeof(ContentRegistry), nameof(AnimalsSaveManagerAwakePostfix)));
        harmony.Patch(AccessTools.Method(typeof(SaveManager), "NewSave"),
                      postfix: new HarmonyMethod(typeof(ContentRegistry), nameof(AnimalsNewSavePostfix)));
        SaveFiles.Patch(harmony); // last: if it fails, custom animals must still be kept out of the game's save
      }
      catch (Exception ex)
      {
        Diag.Error($"Couldn't patch SaveManager for custom animals: {ex.GetType().Name}: {ex.Message}");
      }
    }

    // ============================================================================================
    // Building (once per game run) and registering (every SaveManager)
    // ============================================================================================

    private static void AnimalsSaveManagerAwakePostfix(SaveManager __instance)
    {
      if (AnimalEntries.Count == 0) return;
      try
      {
        if (!_animalsBuilt) BuildAnimals(__instance);
        foreach (var e in AnimalEntries.Where(e => e.Data != null).OrderBy(e => e.FullId, StringComparer.Ordinal))
        {
          if (!__instance.allAnimals.Contains(e.Data)) __instance.allAnimals.Add(e.Data);
          if (!__instance.animalPurchaseDatas.Contains(e.Purchase)) __instance.animalPurchaseDatas.Add(e.Purchase);
          e.Data.ID = __instance.allAnimals.IndexOf(e.Data);
        }
      }
      catch (Exception ex)
      {
        Diag.Error($"Error adding custom animals: {ex.GetType().Name}: {ex.Message}");
      }
    }

    private static void BuildAnimals(SaveManager save)
    {
      _animalsBuilt = true;
      _animalHolder = new GameObject("TinyLib_AnimalPrefabs");
      _animalHolder.SetActive(false); // the prefab copies never run themselves
      Object.DontDestroyOnLoad(_animalHolder);

      foreach (var e in AnimalEntries)
      {
        try
        {
          BuildAnimal(e, save);
          Diag.Msg($"Built animal '{e.Def.DisplayName}' ({e.FullId}), a copy of '{e.BaseData.name}'");
        }
        catch (Exception ex)
        {
          e.Data = null;
          Diag.Error($"Failed to build animal '{e.FullId}': {ex.GetType().Name}: {ex.Message}");
        }
      }
      if (LanguageHandler.Instance != null) AddAnimalTranslations(LanguageHandler.Instance);
    }

    private static void BuildAnimal(AnimalEntry e, SaveManager save)
    {
      var def = e.Def;
      string wanted = def.BaseAnimal.StartsWith("a_", StringComparison.OrdinalIgnoreCase) ? def.BaseAnimal : "a_" + def.BaseAnimal;
      e.BaseData = save.allAnimals.FirstOrDefault(a => a != null && a.name.Equals(wanted, StringComparison.OrdinalIgnoreCase))
                   ?? throw new InvalidOperationException(
                     $"no game animal '{wanted}'. Animals: {string.Join(", ", save.allAnimals.Where(a => a != null).Select(a => a.name))}");
      e.BasePurchase = save.animalPurchaseDatas.FirstOrDefault(p => p != null && p.prefabAnimal == e.BaseData.prefabAnimal)
                       ?? throw new InvalidOperationException($"no shop data for '{e.BaseData.name}'.");

      // "a_" + pack + id, no underscores: the game's translation keys drop every "a_" (AddAnimalSlot).
      AnimalData data = Object.Instantiate(e.BaseData);
      data.name = "a_" + e.Pack.Id + def.Id;
      data.hideFlags = HideFlags.DontUnloadUnusedAsset;
      if (def.ProduceSeconds > 0) data.produceTime = def.ProduceSeconds;
      if (def.FoodToGrow > 0) data.foodChunksToFullGrown = def.FoodToGrow;
      if (!string.IsNullOrEmpty(def.ProducesItemId))
      {
        Item item = ResolveItem(e.Pack, def.ProducesItemId, $"animal {e.FullId}")
                    ?? throw new InvalidOperationException($"its product '{def.ProducesItemId}' wasn't found.");
        var drop = new[] { TemplateFor(item) };
        data.itemToProduce = drop;
        if (data.produceOnHarvest) data.itemsOnHarvest = drop;
      }

      GameObject prefab = Object.Instantiate(e.BaseData.prefabAnimal, _animalHolder.transform);
      prefab.name = e.FullId;
      Animal animal = prefab.GetComponent<Animal>() ?? throw new InvalidOperationException($"'{e.BaseData.name}''s prefab has no Animal.");
      animal.data = data;
      data.prefabAnimal = prefab;
      e.Data = data;

      AnimalPurchaseData purchase = Object.Instantiate(e.BasePurchase);
      purchase.name = "ap_" + e.Pack.Id + def.Id;
      purchase.hideFlags = HideFlags.DontUnloadUnusedAsset;
      purchase.prefabAnimal = prefab; // the egg hatches this
      if (def.Cost >= 0) purchase.basePurchasePrice = def.Cost;
      e.Purchase = purchase;

      SpriteRenderer renderer = animal.spriteRenderer != null ? animal.spriteRenderer : prefab.GetComponentInChildren<SpriteRenderer>(true);
      Sprite reference = renderer != null ? renderer.sprite : null;
      Diag.Msg($"'{e.BaseData.name}' prefab sprite: " + (reference != null
        ? $"{reference.name} {reference.rect.width}x{reference.rect.height} pivot {reference.pivot} ppu {reference.pixelsPerUnit}" : "none"));
      var look = new MachineLook();
      if (def.AnimationTextures != null)
      {
        foreach (var pair in def.AnimationTextures)
        {
          if (string.IsNullOrEmpty(pair.Key) || pair.Value == null) continue;
          string frame = pair.Key;
          SpriteSlot slot = SpriteSlots.Create(pair.Value, tex => MakeBuildingSprite(tex, e.FullId + "_" + frame, reference),
                                               SpriteKind.Building, "animal " + e.FullId, "frame " + frame);
          // The prefab's own sprite is what the goal-complete popup shows (ProgressUnlockManager).
          bool idle = reference != null && renderer != null && frame == reference.name;
          slot.Users.Add(s => { look.ByName[frame] = s; look.Resolved.Clear(); if (idle) renderer.sprite = s; });
          look.ByName[frame] = slot.Sprite;
          if (idle) renderer.sprite = slot.Sprite;
        }
      }
      AnimalLooks[data] = look; // also with no pictures: logs the frame names to draw
      prefab.AddComponent<AnimalLookSwap>();

      if (def.ShopTexture != null)
      {
        Sprite baseShop = e.BasePurchase.shopDisplaySprite;
        SpriteSlot slot = SpriteSlots.Create(def.ShopTexture, tex => MakeBuildingSprite(tex, e.FullId + "_shop", baseShop),
                                             SpriteKind.Building, "animal " + e.FullId, "shop picture");
        slot.Users.Add(s => { e.ShopSprite = s; purchase.shopDisplaySprite = s; });
        e.ShopSprite = purchase.shopDisplaySprite = slot.Sprite;
      }
    }

    /// <summary>Animals are animated by an Animator that sets the sprite before LateUpdate: swap in ours.</summary>
    internal static void SwapAnimalSprite(Animal animal)
    {
      if (animal == null || animal.data == null || !AnimalLooks.TryGetValue(animal.data, out MachineLook look)) return;
      SpriteRenderer r = animal.spriteRenderer;
      Sprite shown = r != null ? r.sprite : null;
      if (shown == null) return;
      if (!look.Resolved.TryGetValue(shown, out Sprite to))
      {
        if (look.ByName.ContainsValue(shown)) to = shown;
        else if (!look.ByName.TryGetValue(shown.name, out to) && look.Reported.Add(shown.name))
          Diag.Msg($"Animal '{animal.data.name}' shows the game's sprite '{shown.name}' ({shown.rect.width}x{shown.rect.height}), " +
                   "which has no picture of its own (add it to AnimationTextures).");
        look.Resolved[shown] = to;
      }
      if (to != null && to != shown) r.sprite = to;
    }

    // ============================================================================================
    // Each farm: shop tile, unlock, load
    // ============================================================================================

    private static void ApplyAnimals(Manager manager)
    {
      if (AnimalEntries.Count == 0 || manager == null) return;
      var built = AnimalEntries.Where(e => e.Data != null).ToList();
      var unlocked = Traverse.Create(manager).Field("unlockedAnimals").GetValue<List<AnimalData>>();
      foreach (var e in built)
      {
        try
        {
          AddShopTile(manager, e);
        }
        catch (Exception ex)
        {
          Diag.Error($"Animal '{e.FullId}': couldn't add its shop tile: {ex.GetType().Name}: {ex.Message}");
        }

        if (e.Def.UnlockAtGoal == null)
        {
          if (unlocked != null && !unlocked.Contains(e.Data)) unlocked.Add(e.Data);
          continue;
        }
        ProgressLevelData goal = FindGoal(manager.allProgressDatasNew, e.Def.UnlockAtGoal.Trim());
        if (goal == null)
        {
          Diag.Error($"Animal '{e.FullId}': no goal '{e.Def.UnlockAtGoal}'. Goals: {DescribeGoals(manager)}");
          continue;
        }
        if (goal.animalsToUnlock == null) goal.animalsToUnlock = new List<AnimalData>();
        if (!goal.animalsToUnlock.Contains(e.Data)) goal.animalsToUnlock.Add(e.Data); // the goal asset outlives the farm
      }
      if (LanguageHandler.Instance != null) AddAnimalTranslations(LanguageHandler.Instance);

      if (_animalsLoadedFor != manager)
      {
        _animalsLoadedFor = manager;
        LoadAnimals(manager);
      }
    }

    /// <summary>
    /// The animal shop's tiles are scene objects whose button calls Manager.PurchaseAnimal(asset).
    /// Copy the base animal's tile, point the button at ours and swap its picture, price and text keys.
    /// </summary>
    private static void AddShopTile(Manager manager, AnimalEntry e)
    {
      var tiles = Traverse.Create(manager).Field("animalPurchaseTiles").GetValue<List<Manager.UnlockAnimal>>();
      if (tiles == null) throw new InvalidOperationException("Manager.animalPurchaseTiles not found.");
      if (tiles.Any(t => t != null && t.animalToCheck == e.Data)) return; // this scene's Manager has it already
      var baseTile = tiles.FirstOrDefault(t => t != null && t.animalToCheck == e.BaseData && t.animalPurchaseTileToEnable != null)
                     ?? throw new InvalidOperationException($"no shop tile for '{e.BaseData.name}'.");

      GameObject original = baseTile.animalPurchaseTileToEnable;
      Transform parent = original.transform.parent;
      WriteAnimalShopDump(parent != null ? parent.gameObject : original);
      GameObject tile = Object.Instantiate(original, parent);
      tile.name = "TinyLib_" + e.FullId;

      // Below the last tile, one tile-step further, unless a layout group places them.
      var last = tiles.Last(t => t?.animalPurchaseTileToEnable != null).animalPurchaseTileToEnable.GetComponent<RectTransform>();
      var rect = tile.GetComponent<RectTransform>();
      if (rect != null && last != null && parent != null && parent.GetComponent<LayoutGroup>() == null)
      {
        var placed = tiles.Where(t => t?.animalPurchaseTileToEnable != null).Select(t => t.animalPurchaseTileToEnable.GetComponent<RectTransform>())
                          .Where(r => r != null).ToList();
        Vector2 step = placed.Count >= 2 ? placed[placed.Count - 1].anchoredPosition - placed[placed.Count - 2].anchoredPosition
                                         : new Vector2(0f, -last.rect.height);
        rect.anchoredPosition = last.anchoredPosition + step;
      }
      tile.transform.SetAsLastSibling();

      // The game's Unity build strips GetPersistentMethodName, so every button on the tile buys ours.
      // shortcut: assumes the tile's only button is "buy"; the tile list in animal_shop.txt shows if not.
      int buttons = 0;
      foreach (Button b in tile.GetComponentsInChildren<Button>(true))
      {
        b.onClick = new Button.ButtonClickedEvent();
        AnimalPurchaseData purchase = e.Purchase;
        b.onClick.AddListener(() => Manager.instance?.PurchaseAnimal(purchase));
        buttons++;
      }
      if (buttons != 1) Diag.Warning($"Animal '{e.FullId}': its shop tile has {buttons} buttons, expected 1 (buy); check animal_shop.txt.");

      string baseType = e.BaseTypeKey, ourType = e.TypeKey;
      var translators = tile.GetComponentsInChildren<Translator>(true);
      foreach (Translator t in translators)
      {
        t.storeBaseKey = SwapKey(e, t.storeBaseKey, baseType, ourType);
        t.partTwoKey = SwapKey(e, t.partTwoKey, baseType, ourType);
      }

      string[] basePrice = { e.BasePurchase.basePurchasePrice.ToString(), e.BasePurchase.basePurchasePrice.ToString("N0") };
      foreach (TMP_Text text in tile.GetComponentsInChildren<TMP_Text>(true))
      {
        if (text.GetComponent<Translator>() != null || string.IsNullOrEmpty(text.text)) continue;
        string match = basePrice.FirstOrDefault(p => text.text.Contains(p));
        if (match != null) text.SetText(text.text.Replace(match, e.Purchase.basePurchasePrice.ToString(match.Contains(",") ? "N0" : "0")));
      }

      if (e.ShopSprite != null)
      {
        int swapped = 0;
        foreach (Image img in tile.GetComponentsInChildren<Image>(true))
          if (img.sprite != null && img.sprite == e.BasePurchase.shopDisplaySprite) { img.sprite = e.ShopSprite; swapped++; }
        if (swapped == 0) Diag.Warning($"Animal '{e.FullId}': no picture on its shop tile matched '{e.BaseData.name}''s shop picture; it keeps the original.");
      }

      tiles.Add(new Manager.UnlockAnimal { animalToCheck = e.Data, animalPurchaseTileToEnable = tile });
      tile.SetActive(false); // GenerateShopItemsAsync / CheckStuffInUnlockThing show it once unlocked
      if (LanguageHandler.Instance != null) AddAnimalTranslations(LanguageHandler.Instance);
      foreach (Translator t in translators)
      {
        try { t.ReloadKey(); } catch (Exception) { /* not set up yet: it reads the key itself when shown */ }
      }
      Diag.Msg($"Animal '{e.FullId}': shop tile added ({buttons} buy button(s), {translators.Length} translated text(s)).");
    }

    /// <summary>A key with the base animal's name in it ("animal.chicken") gets ours, and is remembered for translations.</summary>
    private static string SwapKey(AnimalEntry e, string key, string baseType, string ourType)
    {
      if (string.IsNullOrEmpty(key) || key.IndexOf(baseType, StringComparison.OrdinalIgnoreCase) < 0) return key;
      string ours = System.Text.RegularExpressions.Regex.Replace(key, System.Text.RegularExpressions.Regex.Escape(baseType), ourType,
                                                                 System.Text.RegularExpressions.RegexOptions.IgnoreCase);
      e.KeyPairs[key.ToLower()] = ours.ToLower();
      return ours;
    }

    private static void WriteAnimalShopDump(GameObject shop)
    {
      try
      {
        string dir = Path.Combine(MelonLoader.Utils.MelonEnvironment.UserDataDirectory, "TinyLib", "Animals");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "animal_shop.txt"), MachineUi.Describe(shop));
      }
      catch (Exception ex)
      {
        Diag.Warning($"Couldn't write the animal shop list: {ex.Message}");
      }
    }

    /// <summary>
    /// The game's animal texts ("animal.chicken", "animal.follow.chicken", the tile's keys) copied to
    /// ours, with the base animal's name replaced by ours. In every language, never over the game's own.
    /// </summary>
    private static void AddAnimalTranslations(LanguageHandler handler)
    {
      if (handler == null || AnimalEntries.Count == 0) return;
      var dict = Traverse.Create(handler).Field("translations").GetValue<Dictionary<string, string>>();
      if (dict == null) return;
      var languages = Enum.GetValues(typeof(LanguageType)).Cast<LanguageType>().Where(l => l != LanguageType.Null).ToArray();
      foreach (var e in AnimalEntries.Where(e => e.Data != null))
      {
        string baseType = e.BaseTypeKey, ourType = e.TypeKey;
        var pairs = new Dictionary<string, string>(e.KeyPairs)
        {
          ["animal." + baseType] = "animal." + ourType,
          ["animal.follow." + baseType] = "animal.follow." + ourType,
        };
        foreach (var lang in languages)
        {
          string n = ((int)lang).ToString();
          dict.TryGetValue(("animal." + baseType + n).ToLower(), out string baseName);
          foreach (var pair in pairs)
          {
            string to = (pair.Value + n).ToLower();
            if (dict.ContainsKey(to) || !dict.TryGetValue((pair.Key + n).ToLower(), out string text)) continue;
            if (pair.Key == "animal." + baseType) dict[to] = e.Def.DisplayName;
            else if (string.IsNullOrEmpty(baseName)) dict[to] = text;
            else dict[to] = System.Text.RegularExpressions.Regex.Replace(text, System.Text.RegularExpressions.Regex.Escape(baseName),
                                                                         e.Def.DisplayName, System.Text.RegularExpressions.RegexOptions.IgnoreCase);
          }
        }
      }
    }

    // ============================================================================================
    // Saving: custom animals live in their own file, never in the game's save
    // ============================================================================================

    private static string AnimalSavePath(int slot) =>
      Path.Combine(MelonLoader.Utils.MelonEnvironment.UserDataDirectory, "TinyLib", "Saves", $"animals_slot{slot}.json");

    private static void AnimalsNewSavePostfix(SaveManager __instance, SaveManager.SaveObject[] __result)
    {
      if (AnimalEntries.Count == 0 || __result == null || __result.Length == 0 || __result[0] == null) return;
      try
      {
        SaveManager.SaveObject save = __result[0];
        var file = new AnimalSaveFile { seed = SaveManager.loadedSeed };
        var byData = AnimalEntries.Where(e => e.Data != null).ToDictionary(e => e.Data, e => e.FullId);
        var byPurchase = AnimalEntries.Where(e => e.Purchase != null).ToDictionary(e => e.Purchase, e => e.FullId);

        save.saveAnimalInfos?.RemoveAll(info =>
        {
          AnimalData data = info != null && info.id >= 0 && info.id < __instance.allAnimals.Count ? __instance.allAnimals[info.id] : null;
          if (data == null || !byData.TryGetValue(data, out string id)) return false;
          file.animals.Add(new SavedAnimal { type = id, name = info.animalName, pos = info.pos, growth = info.growth, hunger = info.hunger });
          return true;
        });
        save.saveDeliveryInfos?.RemoveAll(info =>
        {
          AnimalPurchaseData p = info != null && info.animalIndex >= 0 && info.animalIndex < __instance.animalPurchaseDatas.Count
            ? __instance.animalPurchaseDatas[info.animalIndex] : null;
          if (p == null || !byPurchase.TryGetValue(p, out string id)) return false;
          file.deliveries.Add(new SavedDelivery { type = id, timeRemaining = info.deliveryTimeRemaining });
          return true;
        });

        SaveFiles.Capture(save, AnimalSavePath(__instance.CurrentSaveSlot), file.Write());
      }
      catch (Exception ex)
      {
        Diag.Error($"Couldn't save custom animals: {ex.GetType().Name}: {ex.Message}");
      }
    }

    /// <summary>Runs before PostStartStuff, after the game has loaded its own animals.</summary>
    private static void LoadAnimals(Manager manager)
    {
      SaveManager save = SaveManager.instance;
      if (save == null) return;
      if (Traverse.Create(save).Field("didntHaveLoadFileAtStart").GetValue<bool>()) return; // a new farm
      string path = AnimalSavePath(save.CurrentSaveSlot);
      if (!File.Exists(path)) return;
      try
      {
        var file = AnimalSaveFile.Read(File.ReadAllText(path));
        if (file == null) return;
        if ((file.seed ?? "") != (SaveManager.loadedSeed ?? ""))
        {
          Diag.Warning($"{Path.GetFileName(path)} belongs to another farm (seed '{file.seed}', this farm '{SaveManager.loadedSeed}'); not loading its animals.");
          return;
        }
        int loaded = 0;
        foreach (var a in file.animals ?? new List<SavedAnimal>())
        {
          var e = AnimalEntries.FirstOrDefault(x => x.FullId == a.type && x.Data != null);
          if (e == null) { Diag.Warning($"Saved animal '{a.name}' is a '{a.type}', which no mod adds now; dropped."); continue; }
          Animal animal = Object.Instantiate(e.Data.prefabAnimal, a.pos, Quaternion.identity).GetComponent<Animal>();
          animal.Growth = a.growth;
          animal.HungerBar = a.hunger;
          manager.AddAnimalSlot(animal, a.name);
          loaded++;
        }
        foreach (var d in file.deliveries ?? new List<SavedDelivery>())
        {
          var e = AnimalEntries.FirstOrDefault(x => x.FullId == d.type && x.Purchase != null);
          if (e == null || d.timeRemaining == -1f) continue;
          manager.LoadAnimal(e.Purchase, d.timeRemaining, loadInDeliveries: true);
        }
        Diag.Msg($"Loaded {loaded} custom animal(s) and {file.deliveries?.Count ?? 0} delivery(ies) from {Path.GetFileName(path)}.");
      }
      catch (Exception ex)
      {
        Diag.Error($"Couldn't load custom animals from {Path.GetFileName(path)}: {ex.GetType().Name}: {ex.Message}");
      }
    }
  }

  /// <summary>On each custom animal: swaps its pictures in after the Animator.</summary>
  internal sealed class AnimalLookSwap : MonoBehaviour
  {
    private Animal _animal;

    private void LateUpdate()
    {
      try
      {
        if (_animal == null) _animal = GetComponent<Animal>();
        ContentRegistry.SwapAnimalSprite(_animal);
      }
      catch (Exception ex)
      {
        enabled = false;
        Diag.Error($"Animal picture swap failed: {ex.GetType().Name}: {ex.Message}");
      }
    }
  }
}
