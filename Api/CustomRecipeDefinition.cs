using System;
using System.Collections.Generic;
using System.Linq;

namespace TinyLib
{
  /// <summary>
  /// A crafting recipe for one of the game's crafting buildings. Add it with ContentPack.AddRecipe.
  ///
  /// The game stores recipes on the output item (Item.recipes), so this works for custom outputs and
  /// for the game's own items. Recipes are attached once all items and plants are built, so they
  /// can use any custom item, including plant crops and seeds.
  ///
  /// The building only lists the recipe once the player has unlocked (owned) every ingredient,
  /// and the recipe book shows it as "???" until then.
  /// </summary>
  public class CustomRecipeDefinition
  {
    /// <summary>
    /// The item this recipe makes. Any item id form: a game Item.Id (GUID), a full custom id
    /// ("otherpack.leaf"), or the local id of an item in the same pack ("MapleSyrup").
    /// </summary>
    public string OutputItemId;

    /// <summary>
    /// The ingredients, same id forms as OutputItemId. The first one is the main ingredient.
    /// List an item more than once to need several of it. One craft makes one output item.
    /// </summary>
    public string[] Ingredients;

    /// <summary>
    /// The building that crafts it: CookingPot, Oven, Keg (the juice barrel), Windmill or
    /// FermentationRock. The useful barrel (vinegar) doesn't use recipes; see Item.usableForVinegar.
    /// </summary>
    public SpecialBuildingType Station = SpecialBuildingType.CookingPot;

    /// <summary>
    /// A custom machine (CustomMachineDefinition) that crafts it instead of <see cref="Station"/>:
    /// its local id ("SapEvaporator") or full id ("otherpack.sapevaporator").
    /// </summary>
    public string Machine;

    /// <summary>Seconds per craft. The game's default is 15.</summary>
    public float ProductionTimeInSeconds = 15f;

    /// <summary>
    /// How many of the output one craft makes (the game always makes 1). The building's menus still
    /// show one item, and its "x5" counter counts crafts, not items.
    /// </summary>
    public int OutputCount = 1;

    /// <summary>
    /// More items dropped with each craft: other items, or bonus copies of the output, each with a
    /// chance. Not shown in the game's menus; mention them in the machine's description.
    /// </summary>
    public List<RecipeOutput> ExtraOutputs;

    internal static readonly SpecialBuildingType[] CraftingStations =
    {
      SpecialBuildingType.CookingPot,
      SpecialBuildingType.Oven,
      SpecialBuildingType.Keg,
      SpecialBuildingType.Windmill,
      SpecialBuildingType.FermentationRock,
    };

    internal void Validate()
    {
      if (string.IsNullOrEmpty(OutputItemId))
        throw new ArgumentException("A custom recipe needs an OutputItemId.");
      if (Ingredients == null || Ingredients.Length == 0 || Ingredients.Any(string.IsNullOrEmpty))
        throw new ArgumentException($"Recipe for '{OutputItemId}' needs at least one ingredient, and no empty ids.");
      if (string.IsNullOrEmpty(Machine) && !CraftingStations.Contains(Station))
        throw new ArgumentException(
          $"Recipe for '{OutputItemId}': {Station} isn't a crafting building. Use one of: {string.Join(", ", CraftingStations)}.");
      if (ProductionTimeInSeconds <= 0f)
        throw new ArgumentException($"Recipe for '{OutputItemId}': ProductionTimeInSeconds must be positive.");
      if (OutputCount < 1)
        throw new ArgumentException($"Recipe for '{OutputItemId}': OutputCount must be at least 1.");
      foreach (RecipeOutput extra in ExtraOutputs ?? new List<RecipeOutput>())
      {
        if (extra == null || string.IsNullOrEmpty(extra.ItemId) || extra.Count < 1 || extra.Chance <= 0f || extra.Chance > 1f)
          throw new ArgumentException($"Recipe for '{OutputItemId}': each extra output needs an ItemId, a Count of at least 1 and a Chance above 0 and at most 1.");
      }
    }

    public override string ToString() => $"{(string.IsNullOrEmpty(Machine) ? Station.ToString() : Machine)}: {string.Join(" + ", Ingredients ?? new string[0])} -> {OutputItemId}";
  }

  /// <summary>An extra item a recipe drops (CustomRecipeDefinition.ExtraOutputs).</summary>
  public class RecipeOutput
  {
    /// <summary>Same id forms as CustomRecipeDefinition.OutputItemId.</summary>
    public string ItemId;

    public int Count = 1;

    /// <summary>0 to 1: the chance per craft (0.25 = one craft in four). 1 = every time.</summary>
    public float Chance = 1f;
  }
}
