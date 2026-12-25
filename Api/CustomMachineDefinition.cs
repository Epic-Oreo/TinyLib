using System;
using System.Collections.Generic;
using UnityEngine;

namespace TinyLib
{
  /// <summary>
  /// A custom crafting machine: a copy of one of the game's crafting buildings (cooking pot, oven,
  /// juice barrel, windmill, fermentation rock) with its own name, picture, price and recipes.
  /// It behaves exactly like the building it copies; only the recipes differ.
  /// Give it recipes with CustomRecipeDefinition.Machine, and put it in the shop with
  /// ContentPack.AddToShop / UnlockAtGoal (same id forms as items).
  /// Its full id is "&lt;pack id&gt;.&lt;Id&gt;" in lower case, which is also its save key.
  /// </summary>
  public class CustomMachineDefinition
  {
    /// <summary>Stable id within the pack: letters and digits only. Changing it drops placed machines from saves.</summary>
    public string Id;

    /// <summary>Name shown in game.</summary>
    public string DisplayName;

    public string Description = "";

    /// <summary>The building it copies: CookingPot, Oven, Keg (the juice barrel), Windmill or FermentationRock.</summary>
    public SpecialBuildingType BaseStation = SpecialBuildingType.CookingPot;

    /// <summary>
    /// Its picture, in the world and in the shop. Null keeps the copied building's picture.
    /// Drawn with its bottom at the same height as the copied building's.
    /// </summary>
    public Func<Texture2D> Texture;

    /// <summary>
    /// Pictures for the copied building's animation frames, keyed by the game sprite's name, e.g.
    /// {"cookingPot_0_0", ...}. The game animates the building by swapping its sprite; each frame
    /// listed here is shown as your picture instead. A frame that isn't listed shows the original,
    /// and is named once in the log, so the first run tells you the names. <see cref="Texture"/>
    /// already covers the idle frame (the shop picture).
    /// </summary>
    public Dictionary<string, Func<Texture2D>> AnimationTextures;

    /// <summary>
    /// Edits the machine's own menu once, on the copied prefab, when the content is built: restyle,
    /// add elements (MachineUi.Clone) or hide them (SetActive(false)). See <see cref="MachineUi"/> and
    /// UserData/TinyLib/Machines/&lt;full id&gt;.txt for the elements. Every placed machine copies the result.
    /// </summary>
    public Action<GameObject> EditPrefab;

    /// <summary>
    /// Runs for each machine the game creates (placed or loaded), in its Awake. For what a prefab
    /// can't hold, like button actions (onClick.AddListener). The argument is the machine's GameObject.
    /// </summary>
    public Action<GameObject> OnSpawn;

    /// <summary>
    /// Runs each time a placed machine shows a recipe (picking one, the arrows, loading), with what
    /// the recipe takes and makes (null if none). For menu content that depends on the recipe, such
    /// as how many items a craft makes, which the game's menu doesn't show.
    /// </summary>
    public Action<GameObject, MachineRecipe> OnRecipeSelected;

    /// <summary>
    /// Your own machine class (a subclass of <see cref="CustomMachineClass"/>), for a machine with its
    /// own behaviour and menu instead of a copy of a crafting building. Then BaseStation, OnSpawn,
    /// OnRecipeSelected and recipes don't apply, and AnimationTextures keys are names you choose, shown
    /// with CustomMachineClass.ShowFrame. The building looks like a cooking pot unless you give a
    /// <see cref="Texture"/>, and costs what a pot does unless you give a Cost.
    /// </summary>
    public Type Class;

    /// <summary>Shop price. Below 0 = the copied building's price.</summary>
    public int Cost = -1;

    /// <summary>
    /// Tiles it takes up, e.g. (2, 1): the tile it's placed on plus tiles to the right (x) and up (y).
    /// Every tile must be free to place it; crops and buildings can't go on them while it stands.
    /// Draw <see cref="Texture"/> to the footprint (16 px a tile): it's centred on it. Workers walk
    /// around all of it, but click, sell and move it on the tile it was placed on (the left one), and
    /// the placement preview shows only that tile (the game's stripped Physics2D can't resize colliders).
    /// </summary>
    public Vector2Int Size = Vector2Int.one;

    internal void Validate()
    {
      Ids.ValidateLocalId(Id, "Custom machine");
      if (string.IsNullOrEmpty(DisplayName))
        throw new ArgumentException($"Custom machine '{Id}' needs a DisplayName.");
      if (Size.x < 1 || Size.y < 1 || Size.x > 4 || Size.y > 4)
        throw new ArgumentException($"Custom machine '{Id}': Size must be 1 to 4 tiles each way, not {Size}.");
      if (Class != null && (!typeof(CustomMachineClass).IsAssignableFrom(Class) || Class.IsAbstract))
        throw new ArgumentException($"Custom machine '{Id}': Class {Class.Name} must be a non-abstract subclass of CustomMachineClass.");
      if (Class == null && Array.IndexOf(CustomRecipeDefinition.CraftingStations, BaseStation) < 0)
        throw new ArgumentException(
          $"Custom machine '{Id}': {BaseStation} isn't a crafting building. Use one of: {string.Join(", ", CustomRecipeDefinition.CraftingStations)}.");
    }
  }
}
