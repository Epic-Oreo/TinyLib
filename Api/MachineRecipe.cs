using System.Collections.Generic;
using System.Linq;

namespace TinyLib
{
  /// <summary>
  /// What a crafting recipe takes and makes, as CustomMachineDefinition.OnRecipeSelected gets it:
  /// including TinyLib's OutputCount and ExtraOutputs, which the game's menus don't show.
  /// </summary>
  public sealed class MachineRecipe
  {
    /// <summary>An extra drop: <see cref="Count"/> of <see cref="Item"/>, with <see cref="Chance"/> (0 to 1) per craft.</summary>
    public sealed class Drop
    {
      public Item Item { get; internal set; }
      public int Count { get; internal set; }
      public float Chance { get; internal set; }
    }

    /// <summary>The game's recipe (ingredients, production time, building).</summary>
    public Item.CraftingRecipe Recipe { get; internal set; }

    /// <summary>The item it makes.</summary>
    public Item Output { get; internal set; }

    /// <summary>How many of <see cref="Output"/> one craft makes (1 for the game's own recipes).</summary>
    public int OutputCount { get; internal set; } = 1;

    /// <summary>Extra drops (CustomRecipeDefinition.ExtraOutputs). Empty for the game's own recipes.</summary>
    public IReadOnlyList<Drop> Extras { get; internal set; } = new Drop[0];

    /// <summary>Seconds per craft.</summary>
    public float Seconds => Recipe != null ? Recipe.productionTime : 0f;

    /// <summary>Every ingredient, the main one first, repeats included (2 sap = sap twice).</summary>
    public IReadOnlyList<Item> Ingredients =>
      Recipe == null ? new List<Item>()
        : new[] { Recipe.requiredItem }.Concat(Recipe.requiredItems_Additional ?? new List<Item>()).Where(i => i != null).ToList();
  }
}
