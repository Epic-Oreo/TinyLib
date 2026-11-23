using System;
using UnityEngine;

namespace TinyLib
{
  /// <summary>
  /// A standalone custom item, e.g. a product a custom plant drops or something to sell.
  /// Its full id is "&lt;pack id&gt;.&lt;Id&gt;" in lower case (see ContentPack.ItemId).
  /// </summary>
  public class CustomItemDefinition
  {
    /// <summary>Stable id within the pack: letters and digits only. Changing it drops the item from saves.</summary>
    public string Id;

    /// <summary>Name shown in game.</summary>
    public string DisplayName;

    public string Description = "";

    /// <summary>The item's image (inventory, shop and on the ground).</summary>
    public Func<Texture2D> Texture;

    /// <summary>Inventory tab: products, items, seeds...</summary>
    public InventorySlots ItemType = InventorySlots.products;

    /// <summary>Sell value.</summary>
    public int Value = 1;

    /// <summary>
    /// If true, the item appears in the shop (at <see cref="Cost"/>) once the player has owned one.
    /// </summary>
    public bool Purchasable = false;

    public int Cost = 0;

    /// <summary>
    /// If above 0, the sell value is worked out the way the game prices jams and juices:
    /// (sum of the ingredient values of the item's recipes) x this multiplier (the game uses 1 to 3).
    /// Only has an effect if the item has a recipe. <see cref="Value"/> is the fallback.
    /// </summary>
    public float ValueFromIngredients = 0f;

    /// <summary>
    /// The item's colour when used in a building (Item.usableColor), e.g. the liquid in the cooking
    /// pot. The game gives every jam, jelly, juice and sap one; plain items are white.
    /// </summary>
    public Color32 UsableColor = new Color32(255, 255, 255, 255);

    /// <summary>
    /// If true, the useful barrel accepts this item and turns it into the game's Vinegar.
    /// The game does this for most fruit, vegetables and grains (69 items). There is no
    /// recipe for it; the barrel lists every unlocked item with this flag.
    /// </summary>
    public bool UsableForVinegar = false;

    internal void Validate()
    {
      Ids.ValidateLocalId(Id, "Custom item");
      if (string.IsNullOrEmpty(DisplayName))
        throw new ArgumentException($"Custom item '{Id}' needs a DisplayName.");
      if (Texture == null)
        throw new ArgumentException($"Custom item '{Id}' needs a Texture.");
      if (ValueFromIngredients < 0f)
        throw new ArgumentException($"Custom item '{Id}': ValueFromIngredients can't be negative.");
    }
  }

  internal static class Ids
  {
    internal static void ValidateLocalId(string id, string what)
    {
      if (string.IsNullOrEmpty(id))
        throw new ArgumentException($"{what} needs an Id.");
      foreach (char c in id)
      {
        if (!char.IsLetterOrDigit(c))
          throw new ArgumentException($"{what} Id '{id}' must be letters/digits only.");
      }
    }
  }
}
