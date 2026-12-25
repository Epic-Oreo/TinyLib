using System;
using System.Collections.Generic;
using UnityEngine;

namespace TinyLib
{
  /// <summary>
  /// A custom farm animal: a copy of one of the game's animals (chicken, duck or quail) with its own
  /// name, pictures, price and product. It behaves like the animal it copies (delivered as an egg,
  /// hatches, eats, grows, lives in coops and pastures) and gets its own tile in the animal shop.
  /// Add it with ContentPack.AddAnimal.
  ///
  /// Saving: custom animals are kept out of the game's save, in UserData/TinyLib/Saves, so removing
  /// the mod loses only them and never the farm.
  /// </summary>
  public class CustomAnimalDefinition
  {
    /// <summary>Stable id within the pack: letters and digits only. Changing it drops this animal from saves.</summary>
    public string Id;

    /// <summary>Name shown in game, e.g. "Sheep".</summary>
    public string DisplayName;

    /// <summary>The animal it copies: "Chicken", "Duck" or "Quail" (or the game's name, "a_Chicken").</summary>
    public string BaseAnimal = "Chicken";

    /// <summary>
    /// Pictures for the copied animal's animation frames, keyed by the game sprite's name. A frame that
    /// isn't listed shows the original and is named once in the log, so the first run tells you the
    /// names. Null: looks like the copied animal.
    /// </summary>
    public Dictionary<string, Func<Texture2D>> AnimationTextures;

    /// <summary>Picture on its shop tile. Null keeps the copied animal's.</summary>
    public Func<Texture2D> ShopTexture;

    /// <summary>Shop price. Below 0 = the copied animal's price.</summary>
    public int Cost = -1;

    /// <summary>What an adult makes (any item id form, as in AddToShop). Null = the copied animal's product.</summary>
    public string ProducesItemId;

    /// <summary>Seconds between products for a fed adult. 0 or less = the copied animal's.</summary>
    public float ProduceSeconds;

    /// <summary>Meals from baby to adult. 0 or less = the copied animal's.</summary>
    public int FoodToGrow;

    /// <summary>
    /// The goal that unlocks it in the animal shop: a progressId or a goal number (1 = the first goal),
    /// as /goals lists them. Null = unlocked from the start.
    /// </summary>
    public string UnlockAtGoal;

    internal void Validate()
    {
      Ids.ValidateLocalId(Id, "Custom animal");
      if (string.IsNullOrEmpty(DisplayName))
        throw new ArgumentException($"Custom animal '{Id}' needs a DisplayName.");
      if (string.IsNullOrEmpty(BaseAnimal))
        throw new ArgumentException($"Custom animal '{Id}' needs a BaseAnimal (Chicken, Duck or Quail).");
      if (UnlockAtGoal != null && UnlockAtGoal.Trim().Length == 0)
        throw new ArgumentException($"Custom animal '{Id}': UnlockAtGoal is empty; use null to unlock it from the start.");
    }
  }
}
