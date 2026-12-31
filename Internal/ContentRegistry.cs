using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using MelonLoader;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TinyLib.Internal
{
  /// <summary>
  /// Turns registered definitions into real game objects and makes the game "see" them.
  ///
  /// How it hooks in:
  ///  * The game loads its content with Resources.LoadAll&lt;T&gt;("Items"/"Plants"), which ends up in the
  ///    virtual UnityEngine.ResourcesAPI.LoadAll(string, Type). A Harmony postfix there appends our
  ///    Items/PlantData. That covers SaveManager.allLoadedItemsFromResources (inventory, shop,
  ///    save/load by Item.Id) and the plant-name dictionary used when loading saved crops.
  ///  * A postfix on LanguageHandler.ReadTextFile adds translations so the names aren't blank.
  ///
  /// Everything is built lazily on the first LoadAll("Items"/"Plants"), when Unity is fully up.
  /// At that point we also sample real game sprites to copy their pixels-per-unit and pivots.
  /// </summary>
  internal static partial class ContentRegistry
  {
    private class ItemEntry
    {
      public ContentPack Pack;
      public CustomItemDefinition Def;
      public string FullId;
    }

    private class RecipeEntry
    {
      public ContentPack Pack;
      public CustomRecipeDefinition Def;
    }

    private class PlantEntry
    {
      public ContentPack Pack;
      public CustomPlantDefinition Def;
      public string AssetName; // PlantData.name, the save key for planted crops
      public string SeedId;
      public string CropId;
    }

    private static readonly Dictionary<string, ContentPack> Packs = new Dictionary<string, ContentPack>(StringComparer.OrdinalIgnoreCase);
    private static readonly List<ItemEntry> ItemEntries = new List<ItemEntry>();
    private static readonly List<PlantEntry> PlantEntries = new List<PlantEntry>();
    private static readonly List<RecipeEntry> RecipeEntries = new List<RecipeEntry>();

    // Recipes we attached, so a rebuild can take them off the (possibly game-owned) items again.
    private static readonly List<KeyValuePair<Item, Item.CraftingRecipe>> _addedRecipes = new List<KeyValuePair<Item, Item.CraftingRecipe>>();

    // Built objects
    private static readonly List<Item> _builtItems = new List<Item>();
    private static readonly List<PlantData> _builtPlants = new List<PlantData>();
    private static readonly Dictionary<Item, GameObject> Templates = new Dictionary<Item, GameObject>();
    private static readonly List<PlantData> _gamePlants = new List<PlantData>();
    private static readonly Dictionary<string, SpriteSlots.TreeParts> _treeParts = new Dictionary<string, SpriteSlots.TreeParts>();
    private static readonly Dictionary<string, Item> ItemsById = new Dictionary<string, Item>(StringComparer.OrdinalIgnoreCase);

    private static bool _built;
    private static bool _insideOwnLoad; // stops our own Resources.LoadAll calls from re-entering the patch
    private static bool _jsonPacksLoaded;

    // Values sampled from the game's own sprites (defaults are guesses used if sampling fails).
    private static float _pixelsPerUnit = 16f;
    private static float _plantPivotXNormalized = 0.5f;
    private static float _plantPivotYPixels = 0f;
    private static float _treePivotXNormalized = 0.5f;
    private static float _treePivotYPixels = 0f;
    private static Vector2 _itemPivotNormalized = new Vector2(0.5f, 0.5f);

    public static bool IsBuilt => _built;
    public static IReadOnlyList<PlantData> BuiltPlants => _builtPlants;
    public static IReadOnlyList<Item> BuiltItems => _builtItems;

    /// <summary>For Content.ContentIds: "kind:id" of everything registered.</summary>
    internal static IEnumerable<string> ContentIds() =>
      _builtItems.Where(i => i != null).Select(i => "item:" + i.Id)
        .Concat(_builtPlants.Where(p => p != null).Select(p => "plant:" + p.name))
        .Concat(MachineEntries.Select(m => "machine:" + m.FullId))
        .Concat(AnimalEntries.Select(a => "animal:" + a.FullId))
        .Concat(RecipeEntries.Select(r => $"recipe:{r.Pack.Id}: {r.Def}"));

    // ============================================================================================
    // Registration
    // ============================================================================================

    /// <param name="source">What made the pack, for the report: a DLL name or a pack.json path.</param>
    public static ContentPack CreatePack(string packId, Assembly assembly, string source = null)
    {
      Ids.ValidateLocalId(packId, "Content pack");
      if (Packs.ContainsKey(packId))
        throw new ArgumentException($"A content pack with id '{packId}' already exists (from {Packs[packId].Source}).");
      source = source ?? (assembly != null ? assembly.GetName().Name + ".dll" : "unknown");
      var pack = new ContentPack(packId, assembly, source);
      Packs.Add(packId, pack);
      Diag.Msg($"Content pack '{packId}' created by {source}");
      return pack;
    }

    public static IEnumerable<ContentPack> AllPacks => Packs.Values;

    public static void AddItem(ContentPack pack, CustomItemDefinition def)
    {
      def.Validate();
      string fullId = pack.ItemId(def.Id);
      EnsureIdFree(fullId);
      WarnIfLate(fullId);
      ItemEntries.Add(new ItemEntry { Pack = pack, Def = def, FullId = fullId });
    }

    public static void AddPlant(ContentPack pack, CustomPlantDefinition def)
    {
      def.Validate();
      var entry = new PlantEntry
      {
        Pack = pack,
        Def = def,
        // "<Pack>_<Id>": the game's GetCropNameID reads the part after the first '_' as the crop name.
        AssetName = pack.Id + "_" + def.Id,
        SeedId = pack.ItemId(def.Id) + ".seed",
        CropId = string.IsNullOrEmpty(def.CropItemId) ? pack.ItemId(def.Id) + ".crop" : null,
      };
      if (PlantEntries.Any(p => p.AssetName.Equals(entry.AssetName, StringComparison.OrdinalIgnoreCase)))
        throw new ArgumentException($"Plant '{def.Id}' is already registered in pack '{pack.Id}'.");
      EnsureIdFree(entry.SeedId);
      if (entry.CropId != null) EnsureIdFree(entry.CropId);
      WarnIfLate(entry.AssetName);
      PlantEntries.Add(entry);
    }

    public static void AddRecipe(ContentPack pack, CustomRecipeDefinition def)
    {
      def.Validate();
      WarnIfLate("recipe " + def);
      RecipeEntries.Add(new RecipeEntry { Pack = pack, Def = def });
    }

    private static void EnsureIdFree(string fullId)
    {
      bool taken = ItemEntries.Any(e => e.FullId.Equals(fullId, StringComparison.OrdinalIgnoreCase))
                   || PlantEntries.Any(p => fullId.Equals(p.SeedId, StringComparison.OrdinalIgnoreCase)
                                            || fullId.Equals(p.CropId, StringComparison.OrdinalIgnoreCase))
                   || MachineEntries.Any(m => m.FullId.Equals(fullId, StringComparison.OrdinalIgnoreCase));
      if (taken)
        throw new ArgumentException($"Item id '{fullId}' is already registered.");
    }

    private static void WarnIfLate(string what)
    {
      if (_built)
        Diag.Warning($"'{what}' was registered after the game loaded its content; it won't appear until the game restarts.");
    }

    public static (int Items, int Plants, int Recipes) CountsFor(ContentPack pack) =>
      (ItemEntries.Count(e => e.Pack == pack), PlantEntries.Count(e => e.Pack == pack), RecipeEntries.Count(e => e.Pack == pack));

    /// <summary>Re-reads every texture (see DevTools.ReloadTextures) and runs the sprite lint again.</summary>
    public static int ReloadTextures()
    {
      int changed = SpriteSlots.ReloadAll(RefreshTemplates);
      SpriteSlots.Lint(_treeParts);
      return changed;
    }

    public static Item FindItem(string id)
    {
      if (string.IsNullOrEmpty(id)) return null;
      return ItemsById.TryGetValue(id, out var item) ? item : null;
    }

    // ============================================================================================
    // Harmony patches
    // ============================================================================================

    public static void ApplyPatches(HarmonyLib.Harmony harmony)
    {
      _harmony = harmony; // custom machines patch more later, only if any are registered
      try
      {
        var loadAll = AccessTools.Method(typeof(ResourcesAPI), "LoadAll", new[] { typeof(string), typeof(Type) });
        harmony.Patch(loadAll, postfix: new HarmonyMethod(typeof(ContentRegistry), nameof(LoadAllPostfix)));
        Diag.Msg("Patched ResourcesAPI.LoadAll");
      }
      catch (Exception ex)
      {
        Diag.Error("Failed to patch ResourcesAPI.LoadAll — custom content will not load: " + Commands.Describe(ex));
      }

      try
      {
        var readText = AccessTools.Method(typeof(LanguageHandler), "ReadTextFile");
        harmony.Patch(readText, postfix: new HarmonyMethod(typeof(ContentRegistry), nameof(ReadTextFilePostfix)));
        Diag.Msg("Patched LanguageHandler.ReadTextFile");
      }
      catch (Exception ex)
      {
        Diag.Error("Failed to patch LanguageHandler.ReadTextFile — custom names will be blank: " + Commands.Describe(ex));
      }

      PatchAnimals(harmony);

      try
      {
        ApplyCosmeticPatches(harmony);
        var postStart = AccessTools.Method(typeof(Manager), nameof(Manager.PostStartStuff));
        harmony.Patch(postStart, prefix: new HarmonyMethod(typeof(ContentRegistry), nameof(PostStartStuffPrefix)));
        Diag.Msg("Patched Manager.PostStartStuff");
      }
      catch (Exception ex)
      {
        Diag.Error("Failed to patch Manager.PostStartStuff — shop unlocks won't work: " + ex.Message);
      }
    }

    private static void LoadAllPostfix(string path, Type systemTypeInstance, ref Object[] __result)
    {
      if (_insideOwnLoad || path == null || systemTypeInstance == null)
        return;

      string folder = path.Trim('/', '\\');
      bool wantsItems = folder.Equals("Items", StringComparison.OrdinalIgnoreCase)
                        && systemTypeInstance.IsAssignableFrom(typeof(Item));
      bool wantsPlants = folder.Equals("Plants", StringComparison.OrdinalIgnoreCase)
                         && systemTypeInstance.IsAssignableFrom(typeof(PlantData));
      bool wantsBuildings = folder.Equals("Buildings", StringComparison.OrdinalIgnoreCase)
                            && systemTypeInstance.IsAssignableFrom(typeof(BuildingData));
      bool wantsCosmetics = folder.Equals("Cosmetics", StringComparison.OrdinalIgnoreCase)
                            && systemTypeInstance.IsAssignableFrom(typeof(CosmeticData));
      if (!wantsItems && !wantsPlants && !wantsBuildings && !wantsCosmetics)
        return;

      // Loaded here, after every mod's OnInitializeMelon, so a C# pack keeps its id when a pack.json
      // uses the same one (the pack.json gets the "already exists" error instead).
      if (!_jsonPacksLoaded)
      {
        _jsonPacksLoaded = true;
        JsonPacks.LoadAll();
      }
      if (!HasAnyContent)
        return;

      try
      {
        EnsureBuilt();

        IEnumerable<Object> extra = wantsItems ? _builtItems.Cast<Object>()
                                    : wantsPlants ? _builtPlants.Cast<Object>()
                                    : wantsCosmetics ? _builtHats.Cast<Object>()
                                    : _builtMachines.Cast<Object>();
        var original = __result ?? new Object[0];
        var have = new HashSet<Object>(original);
        var toAdd = extra.Where(o => o != null && !have.Contains(o)).ToArray();
        if (toAdd.Length > 0)
          __result = original.Concat(toAdd).ToArray();
      }
      catch (Exception ex)
      {
        Diag.Error($"Error adding custom content to Resources.LoadAll(\"{path}\"): {Commands.Describe(ex)}");
      }
    }

    private static bool HasAnyContent =>
      ItemEntries.Count > 0 || PlantEntries.Count > 0 || RecipeEntries.Count > 0 || ModEntries.Count > 0 || ShopEntries.Count > 0 || MachineEntries.Count > 0 || AnimalEntries.Count > 0;

    private static void ReadTextFilePostfix(LanguageHandler __instance)
    {
      try
      {
        AddTranslations(__instance);
        AddAnimalTranslations(__instance);
      }
      catch (Exception ex)
      {
        Diag.Error("Error adding custom translations: " + Commands.Describe(ex));
      }
    }

    // ============================================================================================
    // Building
    // ============================================================================================

    private static void EnsureBuilt()
    {
      if (_built && _builtItems.All(i => i != null) && _builtPlants.All(p => p != null) && Templates.Values.All(t => t != null)
          && _builtMachines.All(m => m != null && m.prefabBuildingObject != null))
        return;

      if (_built)
        Diag.Warning("Some custom objects were destroyed; rebuilding.");

      _built = true;
      _builtItems.Clear();
      _builtPlants.Clear();
      _builtHats.Clear();
      _treeParts.Clear();
      Templates.Clear();
      ItemsById.Clear();
      SpriteSlots.Clear();

      SampleGameContent(); // also fills ItemsById with the game's items

      // Standalone items first, so plants can drop them.
      foreach (var entry in ItemEntries)
      {
        try
        {
          var d = entry.Def;
          SpriteSlot icon = ItemSlot(d.Texture, entry.FullId, "item " + entry.FullId, "icon");
          Item item = CreateItem(entry.FullId, entry.FullId, d.DisplayName, d.Description, d.ItemType, d.Value, icon);
          item.purchasable = d.Purchasable;
          item.cost = d.Cost;
          item.usableColor = d.UsableColor;
          item.usableForVinegar = d.UsableForVinegar;
          Register(item);
          if (d.HatTexture != null) BuildHat(entry.FullId, d, item);
          Diag.Msg($"Built item '{d.DisplayName}' ({entry.FullId})");
        }
        catch (Exception ex)
        {
          Diag.Error($"Failed to build item '{entry.FullId}': {Commands.Describe(ex)}");
        }
      }

      foreach (var entry in PlantEntries)
      {
        try
        {
          BuildPlant(entry);
          Diag.Msg($"Built plant '{entry.Def.DisplayName}' ({entry.AssetName})");
        }
        catch (Exception ex)
        {
          Diag.Error($"Failed to build plant '{entry.AssetName}': {Commands.Describe(ex)}");
        }
      }

      ApplyModifications(); // before recipes, so recipe values see the changed prices
      var stations = RecipeEntries.Count > 0 || MachineEntries.Count > 0 ? FindCraftingStations() : null;
      BuildMachines(stations); // before recipes, which can name a machine
      BuildRecipes(stations);
      RefreshDependentValues();
      PriceFromItems(); // after every other price, which they copy
      SpriteSlots.Lint(_treeParts);

      // If the language file was read before we were built, add the names now.
      if (LanguageHandler.Instance != null)
        AddTranslations(LanguageHandler.Instance);
    }

    private static void BuildPlant(PlantEntry entry)
    {
      var def = entry.Def;
      string owner = "plant " + entry.AssetName;

      PlantData plant = ScriptableObject.CreateInstance<PlantData>();
      plant.name = entry.AssetName;

      var stageSlots = new SpriteSlot[def.GrowthTextures.Length];
      plant.growthSprites = new Sprite[stageSlots.Length];
      for (int i = 0; i < stageSlots.Length; i++)
      {
        int index = i;
        stageSlots[i] = PlantSlot(def.GrowthTextures[i], $"{entry.AssetName}_{i}", def.IsTree,
                                  def.IsTree ? SpriteKind.Tree : SpriteKind.Plant, owner, "stage " + i);
        stageSlots[i].Users.Add(s => plant.growthSprites[index] = s);
        plant.growthSprites[i] = stageSlots[i].Sprite;
      }

      // --- Seed ---
      SpriteSlot seedIcon = ItemSlot(def.SeedTexture, entry.SeedId, "item " + entry.SeedId, "icon");
      Item seed = CreateItem(entry.SeedId, entry.SeedId, def.DisplayName + " " + def.SeedWord, def.SeedDescription,
                             InventorySlots.seeds, def.SeedValue, seedIcon);
      seed.purchasable = def.SeedPurchasable;
      seed.cost = def.SeedCost;
      seed.forPlanting = true;
      seed.usable = true; // the inventory only lets you pick a seed to plant when usable && forPlanting

      // --- Crop: our own, or an existing item (e.g. the game's Log) ---
      Item crop;
      SpriteSlot cropIcon = null;
      if (entry.CropId != null)
      {
        cropIcon = ItemSlot(def.CropTexture, entry.CropId, "item " + entry.CropId, "icon");
        crop = CreateItem(entry.CropId, entry.CropId, def.DisplayName, def.CropDescription,
                          InventorySlots.products, def.CropValue, cropIcon);
        crop.usableForVinegar = def.CropUsableForVinegar;
        crop.usableColor = def.CropUsableColor;
        Register(crop);
      }
      else
      {
        crop = ResolveItem(entry.Pack, def.CropItemId, entry.AssetName + " crop");
      }

      Item sap = string.IsNullOrEmpty(def.SapItemId) ? null : ResolveItem(entry.Pack, def.SapItemId, entry.AssetName + " sap");
      Item produce = def.Producer && !string.IsNullOrEmpty(def.ProduceItemId)
        ? ResolveItem(entry.Pack, def.ProduceItemId, entry.AssetName + " produce")
        : null;

      // --- Plant ---
      plant.pollenType = def.PollenType;
      plant.rustleType = def.RustleType;
      plant.shakeAmount = def.ResolveShakeAmount();
      plant.particleSpritesToUse = new Sprite[0];
      plant.particleColorsToUse = new[] { Color.white };
      plant.isWaterPlant = def.IsWaterPlant;
      plant.infiniteRegrow = def.InfiniteRegrow;
      plant.regrowthStages = Mathf.Max(0, def.RegrowthStages);
      plant.growthSpriteLength = plant.growthSprites.Length; // normally set by OnValidate, which only runs in the editor
      plant.output_Main = TemplateFor(crop);
      plant.output_Secondary = TemplateFor(seed);
      plant.output_Sap = TemplateFor(sap); // what a tree tap produces
      plant.waterAmount = Mathf.Max(0, def.WaterAmount);
      plant.yield_Main_Min = def.CropYieldMin;
      plant.yield_Main_Max = Mathf.Max(def.CropYieldMin, def.CropYieldMax);
      plant.yield_Secondary_Min = def.SeedReturnMin;
      plant.yield_Secondary_Max = Mathf.Max(def.SeedReturnMin, def.SeedReturnMax);
      plant.growthTimeInSeconds = Mathf.Max(1f, def.GrowthTimeInSeconds);
      // Producer (pluck repeatedly). output_Produce null = the game drops output_Main.
      plant.producer = def.Producer;
      plant.produceAmount = Mathf.Max(0, def.ProduceAmount);
      plant.produceTimeInSeconds = Mathf.Max(1f, def.ProduceTimeInSeconds);
      plant.output_Produce = TemplateFor(produce);
      if (def.Producer && !def.InfiniteRegrow && def.RegrowthStages > 0 && def.ProduceAmount < 2)
        Diag.Warning($"Plant '{entry.AssetName}': producers only regrow after the final harvest when " +
                    "ProduceAmount >= 2 (game rule), so RegrowthStages has no effect.");

      // The plant's own picture. Game trees have their own; the shared Log sprite would look wrong.
      if (def.DisplayTexture != null)
      {
        SpriteSlot display = ItemSlot(def.DisplayTexture, entry.AssetName + "_Display", owner, "display");
        display.Users.Add(s => plant.displaySprite = s);
        plant.displaySprite = display.Sprite;
      }
      else if (def.IsTree || crop == null)
      {
        seedIcon.Users.Add(s => plant.displaySprite = s);
        plant.displaySprite = seedIcon.Sprite;
      }
      else
      {
        cropIcon?.Users.Add(s => plant.displaySprite = s);
        plant.displaySprite = crop.displaySprite;
      }

      // One game field does two jobs: trees show their trunk/shadow from this stage on, and
      // producers reset their sprite to this stage after each pluck.
      plant.growthIndexToHopBackToOnProduce = def.ResolveHopBackStage();
      if (def.IsTree)
      {
        plant.hasTrunk = true;
        plant.hasShadow = true;
        // HarvestTree doesn't null-check these, so a tree without its own trunk/shadow art gets blanks.
        SpriteSlot trunk = PlantSlot(def.TrunkTexture ?? TextureSources.Blank, entry.AssetName + "_Trunk", true, SpriteKind.Tree, owner, "trunk");
        SpriteSlot shadow = PlantSlot(def.ShadowTexture ?? TextureSources.Blank, entry.AssetName + "_Shadow", true, SpriteKind.TreeShadow, owner, "shadow");
        trunk.Users.Add(s => plant.treeTrunkSprite = s);
        shadow.Users.Add(s => plant.treeShadowSprite = s);
        plant.treeTrunkSprite = trunk.Sprite;
        plant.treeShadowSprite = shadow.Sprite;

        var parts = new SpriteSlots.TreeParts { Trunk = trunk, Shadow = shadow };
        for (int i = Math.Max(0, plant.growthIndexToHopBackToOnProduce); i < stageSlots.Length; i++)
          parts.StagesWithTrunk.Add(stageSlots[i]);
        _treeParts[entry.AssetName] = parts;
      }
      plant.hideFlags = HideFlags.DontUnloadUnusedAsset;

      seed.linkedPlant = new[] { plant };
      Register(seed);
      _builtPlants.Add(plant);
    }

    // ============================================================================================
    // Recipes
    // ============================================================================================

    /// <summary>
    /// Attaches recipes to their output items. The crafting buildings and the recipe book collect
    /// recipes from SaveManager.allLoadedItemsFromResources the first time they need them, which is
    /// after this runs, so nothing else needs refreshing.
    /// </summary>
    private static void BuildRecipes(Dictionary<SpecialBuildingType, BuildingData> stations)
    {
      foreach (var pair in _addedRecipes)
        pair.Key?.recipes?.Remove(pair.Value);
      _addedRecipes.Clear();
      RecipeExtras.Clear();
      RecipeYields.Clear();

      if (RecipeEntries.Count == 0) return;

      var customItems = new HashSet<Item>(_builtItems);

      foreach (var entry in RecipeEntries)
      {
        var def = entry.Def;
        try
        {
          Item output = ResolveItem(entry.Pack, def.OutputItemId, "recipe output");
          Item[] ingredients = def.Ingredients.Select(id => ResolveItem(entry.Pack, id, $"recipe for {def.OutputItemId}")).ToArray();
          if (output == null || ingredients.Any(i => i == null))
          {
            Diag.Error($"Skipped recipe {def}: an item was not found.");
            continue;
          }
          BuildingData building;
          if (!string.IsNullOrEmpty(def.Machine))
          {
            building = FindMachine(entry.Pack, def.Machine);
            if (building == null)
            {
              Diag.Error($"Skipped recipe {def}: no custom machine '{def.Machine}'.");
              continue;
            }
            if (ClassMachines.ContainsKey(building))
            {
              Diag.Error($"Skipped recipe {def}: '{def.Machine}' has its own class, so it doesn't use recipes.");
              continue;
            }
          }
          else if (!stations.TryGetValue(def.Station, out building))
          {
            Diag.Error($"Skipped recipe {def}: couldn't find the game's {def.Station} building.");
            continue;
          }

          if (output.recipes == null) output.recipes = new List<Item.CraftingRecipe>();
          // Most buildings use the first recipe they find on an item for themselves (List.Find).
          if (output.recipes.Any(r => r != null && r.buildingUsedToCraft == building))
            Diag.Warning($"'{output.itemName}' already has a {def.Station} recipe; the building will only use the first one, so {def} won't appear there.");

          var recipe = new Item.CraftingRecipe
          {
            requiredItem = ingredients[0],
            requiredItems_Additional = ingredients.Skip(1).ToList(),
            productionTime = def.ProductionTimeInSeconds,
            buildingUsedToCraft = building,
          };
          output.recipes.Add(recipe);
          _addedRecipes.Add(new KeyValuePair<Item, Item.CraftingRecipe>(output, recipe));
          AddRecipeExtras(entry.Pack, def, recipe, output);

          // The game marks crafted products this way (recipe book hints, value from ingredients).
          if (customItems.Contains(output)) output.forCrafting = true;

          Diag.Msg($"Added recipe {string.Join(" + ", ingredients.Select(i => i.itemName))} -> {output.itemName} ({building.name}, {def.ProductionTimeInSeconds}s)");
        }
        catch (Exception ex)
        {
          Diag.Error($"Failed to add recipe {def}: {Commands.Describe(ex)}");
        }
      }

      // Values that depend on recipes (Item.UpdateSetValue sums the ingredient values).
      foreach (var entry in ItemEntries)
      {
        if (entry.Def.ValueFromIngredients <= 0f) continue;
        Item item = FindItem(entry.FullId);
        if (item == null || item.recipes == null || item.recipes.Count == 0)
        {
          Diag.Warning($"Item '{entry.FullId}' sets ValueFromIngredients but has no recipe; using Value.");
          continue;
        }
        item.setValueViaItem = true;
        item.itemValueMultiplier = entry.Def.ValueFromIngredients;
        item.UpdateSetValue();
        Diag.Msg($"'{item.itemName}' value from ingredients: {item.itemSetValue}");
      }

      PriceFromFirstRecipe();
      if (RecipeExtras.Count > 0) PatchHarvest();
    }

    /// <summary>
    /// The BuildingData of each crafting building. Recipes are matched to a building by reference,
    /// so we use the exact objects the game's own recipes point at, falling back to the
    /// Resources "Buildings" folder.
    /// </summary>
    private static Dictionary<SpecialBuildingType, BuildingData> FindCraftingStations()
    {
      var result = new Dictionary<SpecialBuildingType, BuildingData>();

      var fromGameRecipes = ItemsById.Values
        .Where(i => i != null && i.recipes != null)
        .SelectMany(i => i.recipes)
        .Where(r => r != null && r.buildingUsedToCraft != null)
        .GroupBy(r => r.buildingUsedToCraft)
        .Select(g => new { Building = g.Key, Count = g.Count() })
        .OrderByDescending(x => x.Count);
      foreach (var x in fromGameRecipes)
      {
        if (!result.ContainsKey(x.Building.specialBuildingType))
          result[x.Building.specialBuildingType] = x.Building;
      }

      bool missing = CustomRecipeDefinition.CraftingStations.Any(t => !result.ContainsKey(t));
      if (missing)
      {
        bool wasInside = _insideOwnLoad;
        _insideOwnLoad = true;
        try
        {
          foreach (var b in Resources.LoadAll<BuildingData>("Buildings").Where(b => b != null).OrderBy(b => b.lvlOfUpgrade))
          {
            if (CustomRecipeDefinition.CraftingStations.Contains(b.specialBuildingType) && !result.ContainsKey(b.specialBuildingType))
              result[b.specialBuildingType] = b;
          }
        }
        finally
        {
          _insideOwnLoad = wasInside;
        }
      }

      foreach (var pair in result.Where(p => CustomRecipeDefinition.CraftingStations.Contains(p.Key)))
        Diag.Msg($"Crafting station {pair.Key}: '{pair.Value.name}'");
      return result;
    }

    private static Item CreateItem(string assetName, string id, string displayName, string description,
                                   InventorySlots type, int value, SpriteSlot icon)
    {
      Sprite sprite = icon.Sprite;
      Item item = ScriptableObject.CreateInstance<Item>();
      item.name = assetName;
      // Item.Id has a private setter. Item equality/hash is based only on Id, so it must be unique.
      AccessTools.PropertySetter(typeof(Item), nameof(Item.Id)).Invoke(item, new object[] { id });
      item.itemName = displayName;
      item.itemDescription = description ?? "";
      item.itemType = type;
      item.value = Mathf.Max(1, value);
      item.displaySprite = sprite;
      item.displaySpriteUI = sprite;
      item.linkedPlant = new PlantData[0];
      item.hideFlags = HideFlags.DontUnloadUnusedAsset;
      icon.Users.Add(s => { item.displaySprite = s; item.displaySpriteUI = s; });
      return item;
    }

    private static void Register(Item item)
    {
      _builtItems.Add(item);
      ItemsById[item.Id] = item;
    }

    /// <summary>A game Item.Id, a full custom id, or a local id within the pack.</summary>
    /// <remarks>
    /// Falls back to the English item name ("Wheat Flour") when it matches exactly one item, which is
    /// easier to write in a pack.json than a GUID. Ambiguous names (the game has two "Log"s) need the Id.
    /// </remarks>
    internal static Item ResolveItem(ContentPack pack, string id, string usedFor)
    {
      if (string.IsNullOrEmpty(id)) return null;
      Item item = FindItem(id) ?? (pack != null ? FindItem(pack.ItemId(id)) : null);
      if (item != null) return item;

      var byName = ItemsById.Values.Where(i => i != null && string.Equals(i.itemName, id, StringComparison.OrdinalIgnoreCase))
                            .Distinct().ToList();
      if (byName.Count == 1) return byName[0];
      if (byName.Count > 1)
        Diag.Error($"Item '{id}' (for {usedFor}) matches {byName.Count} items by name; use one of their Ids: " +
                   string.Join(", ", byName.Select(i => $"{i.Id} ({i.name})")));
      else
        Diag.Error($"Item '{id}' (for {usedFor}) was not found.");
      return null;
    }

    /// <summary>The hidden GameObject the game spawns drops from (it needs an ItemRef + SpriteRenderer).</summary>
    internal static GameObject TemplateFor(Item item)
    {
      if (item == null) return null;
      if (Templates.TryGetValue(item, out var existing) && existing != null) return existing;

      var go = new GameObject(item.name + "_Template");
      go.SetActive(false);
      Object.DontDestroyOnLoad(go);

      var renderer = go.AddComponent<SpriteRenderer>();
      renderer.sprite = item.displaySprite;

      var itemRef = go.AddComponent<ItemRef>();
      itemRef.itemRef = item;
      itemRef.renderRef = renderer;
      itemRef.transRef = go.transform;
      itemRef.obRef = go;

      Templates[item] = go;
      return go;
    }

    private static SpriteSlot ItemSlot(Func<Texture2D> source, string name, string owner, string part) =>
      SpriteSlots.Create(source, tex => MakeItemSprite(tex, name), SpriteKind.Item, owner, part);

    private static SpriteSlot PlantSlot(Func<Texture2D> source, string name, bool tree, SpriteKind kind, string owner, string part) =>
      SpriteSlots.Create(source, tex => MakePlantSprite(tex, name, tree), kind, owner, part);

    /// <summary>After sprites were swapped by a reload: point the drop templates at the new item sprites.</summary>
    private static void RefreshTemplates()
    {
      foreach (var pair in Templates)
      {
        if (pair.Key == null || pair.Value == null) continue;
        var renderer = pair.Value.GetComponent<SpriteRenderer>();
        if (renderer != null) renderer.sprite = pair.Key.displaySprite;
      }
    }

    private static Sprite MakePlantSprite(Texture2D tex, string name, bool tree)
    {
      // Keep the base at the same pixel height as the game's own plants/trees, whatever the texture height.
      float pivotX = tree ? _treePivotXNormalized : _plantPivotXNormalized;
      float pivotYPixels = tree ? _treePivotYPixels : _plantPivotYPixels;
      // Whole pixels, like every game sprite. Odd widths would otherwise give half-pixel pivots.
      float pivotXPixels = Mathf.Round(tex.width * pivotX);
      var pivot = new Vector2(pivotXPixels / tex.width, Mathf.Clamp01(Mathf.Round(pivotYPixels) / tex.height));
      return MakeSprite(tex, name, pivot);
    }

    private static Sprite MakeItemSprite(Texture2D tex, string name)
    {
      var pivot = new Vector2(Mathf.Round(tex.width * _itemPivotNormalized.x) / tex.width,
                              Mathf.Round(tex.height * _itemPivotNormalized.y) / tex.height);
      return MakeSprite(tex, name, pivot);
    }

    private static Sprite MakeSprite(Texture2D tex, string name, Vector2 pivot)
    {
      var sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), pivot, _pixelsPerUnit, 0, SpriteMeshType.FullRect);
      sprite.name = name;
      sprite.hideFlags = HideFlags.DontUnloadUnusedAsset;
      return sprite;
    }

    /// <summary>
    /// Indexes the game's items by Id, and copies pixels-per-unit and pivots from the game's own
    /// sprites so ours line up.
    /// </summary>
    private static void SampleGameContent()
    {
      _insideOwnLoad = true;
      try
      {
        Item[] gameItems = Resources.LoadAll<Item>("Items");
        foreach (var item in gameItems)
        {
          if (item != null && !string.IsNullOrEmpty(item.Id) && !ItemsById.ContainsKey(item.Id))
            ItemsById.Add(item.Id, item);
        }

        PlantData[] gamePlants = Resources.LoadAll<PlantData>("Plants");
        _gamePlants.Clear();
        _gamePlants.AddRange(gamePlants.Where(p => p != null));
        Sprite plantRef = gamePlants
          .Where(p => p != null && p.pollenType != Manager.PollenType.Tree && p.growthSprites != null && p.growthSprites.Length > 0)
          .Select(p => p.growthSprites[p.growthSprites.Length - 1])
          .FirstOrDefault(s => s != null);

        PlantData treeRef = gamePlants.FirstOrDefault(p => p != null && p.pollenType == Manager.PollenType.Tree && p.hasTrunk
                                                           && p.growthSprites != null && p.growthSprites.Length > 0
                                                           && p.growthSprites[p.growthSprites.Length - 1] != null);

        if (plantRef != null)
        {
          _pixelsPerUnit = plantRef.pixelsPerUnit;
          _plantPivotXNormalized = plantRef.pivot.x / plantRef.rect.width;
          _plantPivotYPixels = plantRef.pivot.y;
          Diag.Msg($"Reference plant sprite '{plantRef.name}': ppu={plantRef.pixelsPerUnit}, rect={plantRef.rect}, pivot(px)={plantRef.pivot}");
        }
        else
        {
          Diag.Warning($"Couldn't find a game plant sprite to copy; using ppu={_pixelsPerUnit}");
        }

        if (treeRef != null)
        {
          Sprite t = treeRef.growthSprites[treeRef.growthSprites.Length - 1];
          _treePivotXNormalized = t.pivot.x / t.rect.width;
          _treePivotYPixels = t.pivot.y;
          Diag.Msg($"Reference tree '{treeRef.name}': canopy rect={t.rect} pivot(px)={t.pivot} ppu={t.pixelsPerUnit}; " +
                  $"trunk rect={treeRef.treeTrunkSprite?.rect} pivot={treeRef.treeTrunkSprite?.pivot}; " +
                  $"shadow rect={treeRef.treeShadowSprite?.rect} pivot={treeRef.treeShadowSprite?.pivot}; " +
                  $"trunk from stage {treeRef.growthIndexToHopBackToOnProduce} of {treeRef.growthSprites.Length}");
        }
        else
        {
          _treePivotXNormalized = _plantPivotXNormalized;
          _treePivotYPixels = _plantPivotYPixels;
          Diag.Warning("Couldn't find a game tree to copy; custom trees use the plant pivot.");
        }

        // Only logged, so the producer defaults can be compared with the game's own.
        foreach (PlantData p in gamePlants.Where(p => p != null && p.producer))
        {
          Diag.Msg($"Game producer '{p.name}' ({p.pollenType}): produceAmount={p.produceAmount}, " +
                  $"produceTime={p.produceTimeInSeconds}s, growTime={p.growthTimeInSeconds}s, " +
                  $"reset stage {p.growthIndexToHopBackToOnProduce} of {p.growthSprites?.Length}, " +
                  $"infinite={p.infiniteRegrow}, regrowths={p.regrowthStages}, " +
                  $"produce={(p.output_Produce != null ? p.output_Produce.name : "(crop)")}");
        }

        Sprite itemRef = gameItems.Where(i => i != null && i.displaySprite != null).Select(i => i.displaySprite).FirstOrDefault();
        if (itemRef != null)
        {
          _itemPivotNormalized = new Vector2(itemRef.pivot.x / itemRef.rect.width, itemRef.pivot.y / itemRef.rect.height);
          Diag.Msg($"Reference item sprite '{itemRef.name}': ppu={itemRef.pixelsPerUnit}, rect={itemRef.rect}, pivot(px)={itemRef.pivot}");
          if (plantRef == null) _pixelsPerUnit = itemRef.pixelsPerUnit;
        }
      }
      catch (Exception ex)
      {
        Diag.Warning("Sampling game content failed, using defaults: " + ex.Message);
      }
      finally
      {
        _insideOwnLoad = false;
      }
    }

    // ============================================================================================
    // Translations
    // ============================================================================================

    private static void AddTranslations(LanguageHandler handler)
    {
      if (handler == null || (ItemEntries.Count == 0 && PlantEntries.Count == 0 && MachineEntries.Count == 0)) return;

      var dict = Traverse.Create(handler).Field("translations").GetValue<Dictionary<string, string>>();
      if (dict == null) return;

      // key -> English text.
      var names = new Dictionary<string, string>();
      if (_built)
      {
        // Ask the game for the exact keys it will look up (Manager.ReturnBaseNSecondaryTranslateKeys).
        // It removes words like seed/sapling/jam/juice/candy from the name key and, for seeds and
        // crafted items, shows the matching label ("label.seed", "label.jam"...) after the name.
        foreach (Item item in _builtItems)
        {
          if (item == null) continue;
          Manager.ReturnBaseNSecondaryTranslateKeys(item, out string baseKey, out string labelKey);
          if (string.IsNullOrEmpty(baseKey)) continue;

          names[baseKey] = string.IsNullOrEmpty(labelKey) ? item.itemName : WithoutLabelWords(item.itemName);

          // The shop shows "<key>.description" for non-seed items whose itemDescription isn't empty.
          if (!item.forPlanting && !string.IsNullOrEmpty(item.itemDescription))
            names[baseKey + ".description"] = item.itemDescription;
        }
      }
      else
      {
        // Language file read before our items exist: best guess now, exact keys once built.
        foreach (var e in ItemEntries)
          names[ItemNameKey(e.Def.DisplayName)] = e.Def.DisplayName;
        foreach (var p in PlantEntries)
          names[ItemNameKey(p.Def.DisplayName)] = p.Def.DisplayName;
      }

      // Crop names: LanguageHandler.GetCropNameID uses "item." + the plant name after '_'.
      foreach (var p in PlantEntries)
        names["item." + p.Def.Id.ToLower()] = p.Def.DisplayName;
      foreach (var pair in MachineTranslations())
        names[pair.Key] = pair.Value;

      var languages = Enum.GetValues(typeof(LanguageType)).Cast<LanguageType>().Where(l => l != LanguageType.Null).ToArray();
      foreach (var pair in names)
      {
        foreach (var lang in languages)
        {
          string full = (pair.Key + (int)lang).ToLower();
          if (!dict.ContainsKey(full)) // never overwrite the game's own text
            dict[full] = pair.Value;
        }
      }
    }

    private static string ItemNameKey(string displayName) =>
      "item." + displayName.ToLower().Replace("seed", "").Replace("sapling", "").Replace(" ", "");

    /// <summary>"Glowberry Jam" -> "Glowberry": the game adds the label word itself.</summary>
    private static string WithoutLabelWords(string name)
    {
      string stripped = System.Text.RegularExpressions.Regex.Replace(name,
        @"\b(seeds?|sapling|jelly|jam(?!\s*tart)|juice|ale|candy|soda|cider)\b", "",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase);
      stripped = System.Text.RegularExpressions.Regex.Replace(stripped, @"\s+", " ").Trim();
      return stripped.Length > 0 ? stripped : name;
    }
  }
}
