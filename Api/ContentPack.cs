using System;
using System.IO;
using System.Linq;
using System.Reflection;
using TinyLib.Internal;
using UnityEngine;

namespace TinyLib
{
  /// <summary>
  /// One mod's custom content. Create with <see cref="Content.CreatePack"/>, or put a pack.json in
  /// UserData/TinyLib/Packs/&lt;folder&gt;/ (see docs/json-packs.md).
  /// </summary>
  public sealed class ContentPack
  {
    /// <summary>The pack id, prefixing every save name (e.g. "TinyTExample").</summary>
    public string Id { get; }

    /// <summary>The mod DLL that embedded textures are read from. Null for pack.json packs.</summary>
    public Assembly Assembly { get; }

    /// <summary>Where the pack came from: a DLL name or a pack.json path.</summary>
    public string Source { get; }

    /// <summary>
    /// Optional folder that <see cref="EmbeddedTexture"/> checks first: if
    /// "&lt;SourceFolder&gt;/&lt;path&gt;" exists, that file is used instead of the copy embedded in the DLL.
    /// Point it at your project folder while drawing, and the PNGs you save are what the game
    /// shows. Use DevTools.ReloadTextures (or the menu's auto reload) to see changes without
    /// restarting. Ignored when the folder doesn't exist, so it is safe to ship.
    /// macOS/Linux paths ("/Users/...") work under Wine/CrossOver too (they're read through Z:).
    /// </summary>
    public string SourceFolder
    {
      get => _sourceFolder;
      set
      {
        _sourceFolder = string.IsNullOrEmpty(value) ? null : TextureSources.HostPath(value);
        if (_sourceFolder != null)
        {
          if (Directory.Exists(_sourceFolder))
            Diag.Msg($"Pack '{Id}' reads textures from {_sourceFolder} when they exist there.");
          else
            _sourceFolder = null; // e.g. a player who doesn't have the mod's source code
        }
      }
    }

    private string _sourceFolder;

    internal ContentPack(string id, Assembly assembly, string source)
    {
      Id = id;
      Assembly = assembly;
      Source = source;
    }

    /// <summary>Adds a standalone item (sellable product, ingredient, ...).</summary>
    public ContentPack AddItem(CustomItemDefinition definition)
    {
      ContentRegistry.AddItem(this, definition);
      return this;
    }

    /// <summary>Adds a plant or tree, along with its seed (and crop, unless it drops an existing item).</summary>
    public ContentPack AddPlant(CustomPlantDefinition definition)
    {
      ContentRegistry.AddPlant(this, definition);
      return this;
    }

    /// <summary>
    /// Adds a crafting machine: a copy of one of the game's crafting buildings with its own recipes
    /// (see <see cref="CustomMachineDefinition"/>). Put it in the shop with AddToShop or UnlockAtGoal.
    /// </summary>
    public ContentPack AddMachine(CustomMachineDefinition definition)
    {
      ContentRegistry.AddMachine(this, definition);
      return this;
    }

    /// <summary>Adds a farm animal: a copy of a game animal with its own shop tile (see <see cref="CustomAnimalDefinition"/>).</summary>
    public ContentPack AddAnimal(CustomAnimalDefinition definition)
    {
      ContentRegistry.AddAnimal(this, definition);
      return this;
    }

    /// <summary>Adds a crafting recipe (see <see cref="CustomRecipeDefinition"/>).</summary>
    public ContentPack AddRecipe(CustomRecipeDefinition definition)
    {
      ContentRegistry.AddRecipe(this, definition);
      return this;
    }

    /// <summary>
    /// Shorthand for AddRecipe: e.g. AddRecipe(SpecialBuildingType.CookingPot, "MapleSyrup", "MapleSap", "MapleSap").
    /// </summary>
    public ContentPack AddRecipe(SpecialBuildingType station, string outputItemId, params string[] ingredients)
    {
      return AddRecipe(new CustomRecipeDefinition { Station = station, OutputItemId = outputItemId, Ingredients = ingredients });
    }

    /// <summary>
    /// Puts items (or custom machines, by id) in the shop from the start of every farm, new or loaded. Any item id form: a game
    /// Item.Id, a full custom id, a local id ("Pebble", "Glowberry.seed") or an exact English name.
    /// Items that aren't purchasable are made purchasable; set their cost (Cost / SeedCost).
    /// Once in a farm's shop an item is saved there, so it stays even if the mod stops adding it.
    /// </summary>
    public ContentPack AddToShop(params string[] itemIds)
    {
      ContentRegistry.AddShopUnlock(this, null, itemIds);
      return this;
    }

    /// <summary>
    /// Adds items to what a goal unlocks in the shop, like the game's own goal rewards. They show on
    /// the goal-complete screen and join the shop when the goal is finished; farms that already
    /// finished it get them on load. <paramref name="goal"/> is the goal's progressId or its number
    /// (1 = the first goal); /report lists both once a farm is loaded. Item ids as in AddToShop.
    /// </summary>
    public ContentPack UnlockAtGoal(string goal, params string[] itemIds)
    {
      ContentRegistry.AddShopUnlock(this, goal ?? "", itemIds);
      return this;
    }

    /// <summary>
    /// Changes an existing item: one of the game's, another pack's or this pack's. Runs once, when
    /// the content is built, before recipes are attached. Examples:
    /// <code>
    /// pack.ModifyItem("Wheat", item => item.value = 20);                 // Wheat Flour etc. follow
    /// pack.ModifyItem("Wheat Flour", item => item.itemValueMultiplier = 2f); // crafted: change the multiplier
    /// pack.ModifyItem("Blueberry", item => item.usableColor = new Color32(80, 90, 255, 255));
    /// </code>
    /// Crafted items with setValueViaItem (flour, jams, juices...) are priced from their ingredients,
    /// so their own "value" field isn't used; change the ingredient or itemValueMultiplier instead.
    /// <paramref name="itemId"/> is a game Item.Id, a full or local custom id, or an exact English
    /// item name when only one item has it. Crafted items whose price comes from their ingredients
    /// (jams, juices...) are re-priced automatically when an ingredient's value changes.
    /// Changes last until the game closes; nothing is written to the save.
    /// </summary>
    public ContentPack ModifyItem(string itemId, Action<Item> change)
    {
      ContentRegistry.AddItemModification(this, itemId, change, "code");
      return this;
    }

    /// <summary>
    /// Changes an existing plant. <paramref name="plantId"/> is a PlantData name ("p_Carrot", see
    /// plants.csv from the menu's export), "Carrot" (tried as "p_Carrot"), a custom plant id, or a
    /// seed item (changes every plant it can grow). Examples:
    /// <code>
    /// pack.ModifyPlant("p_Carrot", plant => plant.growthTimeInSeconds = 60);
    /// pack.ModifyPlant("p_Carrot", plant => plant.yield_Main_Max = 4);
    /// // Change a drop: Content.DropTemplate turns an item into what the plant spawns.
    /// pack.ModifyPlant("p_Wheat", plant => plant.output_Extra = Content.DropTemplate(Content.FindItem("tinytexample.glowberryfruit")));
    /// </code>
    /// </summary>
    public ContentPack ModifyPlant(string plantId, Action<PlantData> change)
    {
      ContentRegistry.AddPlantModification(this, plantId, change, "code");
      return this;
    }

    /// <summary>
    /// The full item id for one of this pack's items, e.g. ItemId("Glowberry") -> "tinytexample.glowberry".
    /// Plants' seeds are "&lt;plant id&gt;.seed" and their crops "&lt;plant id&gt;.crop".
    /// </summary>
    public string ItemId(string localId) => (Id + "." + localId).ToLowerInvariant();

    /// <summary>
    /// A texture embedded in this pack's DLL. Pass the file path as it appears in the project,
    /// e.g. "Assets/Maple/maple_trunk.png" (add it to the .csproj as an EmbeddedResource).
    /// If <see cref="SourceFolder"/> is set and has the file, that copy is read instead.
    /// </summary>
    public Func<Texture2D> EmbeddedTexture(string path)
    {
      if (Assembly == null)
        throw new InvalidOperationException($"Pack '{Id}' has no DLL to embed textures in; use TextureSources.FromPng.");

      string dotted = path.Replace('/', '.').Replace('\\', '.');
      string[] names = Assembly.GetManifestResourceNames();
      string match = names.FirstOrDefault(n => n.Equals(dotted, StringComparison.OrdinalIgnoreCase))
                     ?? names.FirstOrDefault(n => n.EndsWith("." + dotted, StringComparison.OrdinalIgnoreCase));
      Func<Texture2D> embedded = TextureSources.FromEmbedded(Assembly, match ?? dotted);

      // Checked each time it's called, so a reload picks up files added after startup.
      return () =>
      {
        if (_sourceFolder != null)
        {
          string onDisk = Path.Combine(_sourceFolder, path.Replace('/', Path.DirectorySeparatorChar));
          TextureSources.Watch(onDisk);
          if (File.Exists(onDisk)) return TextureSources.FromPng(onDisk)();
        }
        return embedded();
      };
    }

    public override string ToString() => $"ContentPack({Id})";
  }
}
