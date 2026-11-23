using System;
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

    /// <summary>Seconds per craft. The game's default is 15.</summary>
    public float ProductionTimeInSeconds = 15f;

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
      if (!CraftingStations.Contains(Station))
        throw new ArgumentException(
          $"Recipe for '{OutputItemId}': {Station} isn't a crafting building. Use one of: {string.Join(", ", CraftingStations)}.");
      if (ProductionTimeInSeconds <= 0f)
        throw new ArgumentException($"Recipe for '{OutputItemId}': ProductionTimeInSeconds must be positive.");
    }

    public override string ToString() => $"{Station}: {string.Join(" + ", Ingredients ?? new string[0])} -> {OutputItemId}";
  }
}
