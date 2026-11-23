using System;
using UnityEngine;

namespace TinyLib
{
  /// <summary>
  /// Describes a custom plant or tree. Fill one in and pass it to ContentPack.AddPlant.
  /// TinyLib then builds the game's PlantData, the seed Item, the crop Item (unless the plant drops an
  /// existing item) and the drop templates.
  ///
  /// Textures are given as factories (Func&lt;Texture2D&gt;) because they are only built once Unity is
  /// fully running (the first time the game loads its Items/Plants from Resources).
  /// </summary>
  public class CustomPlantDefinition
  {
    /// <summary>
    /// Stable id within the pack, letters and digits only. Used for save data: the plant is saved as
    /// "&lt;Pack&gt;_&lt;Id&gt;" and its items as "&lt;pack&gt;.&lt;id&gt;.seed" / "&lt;pack&gt;.&lt;id&gt;.crop".
    /// Changing it later will drop the plant from existing saves.
    /// </summary>
    public string Id;

    /// <summary>Name shown in game, e.g. "Glowberry". The seed is shown as "&lt;DisplayName&gt; Seed".</summary>
    public string DisplayName;

    /// <summary>Shown in the shop for the crop item (if TinyLib creates one).</summary>
    public string CropDescription = "";

    /// <summary>
    /// The crop can go in the useful barrel to make Vinegar, like most of the game's crops.
    /// Only for a crop TinyLib creates (not CropItemId).
    /// </summary>
    public bool CropUsableForVinegar = false;

    /// <summary>The crop's colour in buildings (barrel, pot). See CustomItemDefinition.UsableColor.</summary>
    public Color32 CropUsableColor = new Color32(255, 255, 255, 255);

    /// <summary>
    /// Stored on the seed item, but the game never shows it: the shop shows a seed's name in the
    /// description box.
    /// </summary>
    public string SeedDescription = "";

    // ---- Sprites -------------------------------------------------------------------------------

    /// <summary>One texture per growth stage, smallest first. The last one is the fully grown look.</summary>
    public Func<Texture2D>[] GrowthTextures;

    /// <summary>The harvested crop item. Not needed if CropItemId is set.</summary>
    public Func<Texture2D> CropTexture;

    /// <summary>The seed item.</summary>
    public Func<Texture2D> SeedTexture;

    /// <summary>
    /// Optional picture of the plant itself (PlantData.displaySprite). If null, plants use the crop's
    /// picture (like the game's berries) and trees use the seed/sapling packet. Trees need this
    /// because their crop is usually the shared Log.
    /// </summary>
    public Func<Texture2D> DisplayTexture;

    // ---- Trees (PollenType = Tree) -------------------------------------------------------------
    // The game draws a tree as canopy (the growth sprite, which sways) + a separate trunk + a ground shadow.
    // Trees only. The trunk is drawn behind the plant and stays put while the chopped tree falls;
    // the shadow is drawn on the ground. They use the same pivot as the growth sprites, so draw them
    // on the same canvas size (TextureSources.OnCanvas helps). Both are optional: if the growth
    // sprites already include everything, leave them null and TinyLib uses transparent placeholders
    // (the game's felling code needs something there).

    public Func<Texture2D> TrunkTexture;
    public Func<Texture2D> ShadowTexture;

    /// <summary>
    /// Growth stage index from which the trunk and shadow are shown. -1 (default) = the last stage.
    /// Every stage from here on should be a canopy-only layer on the trunk's canvas.
    /// The game stores this in the same field as <see cref="ProduceResetStage"/>, so for a producing
    /// tree the two are always the same stage.
    /// </summary>
    public int TrunkFromStage = -1;

    // ---- Using existing items -------------------------------------------------------------------
    // Item ids can be a game Item.Id (e.g. the Log's GUID), a full custom id ("otherpack.leaf"),
    // or the local id of an item in the same pack ("Leaf").

    /// <summary>
    /// If set, harvesting drops this existing item instead of a new crop item, e.g. the game's Log.
    /// No crop item is created and CropTexture/CropValue/CropDescription are ignored.
    /// </summary>
    public string CropItemId;

    /// <summary>If set, a tree tap on this tree produces this item.</summary>
    public string SapItemId;

    /// <summary>"Seed" or "Sapling" — the game uses the word in the item name to pick the label.</summary>
    public string SeedWord = "Seed";

    // ---- Growing -------------------------------------------------------------------------------

    public float GrowthTimeInSeconds = 120f;

    /// <summary>How many times the plant asks to be watered while growing.</summary>
    public int WaterAmount = 1;

    /// <summary>
    /// Extra harvests before the plant is removed (0 = harvest once). For producers, the plant only
    /// regrows after its final harvest if ProduceAmount is at least 2. That's a game rule.
    /// </summary>
    public int RegrowthStages = 0;

    public bool IsWaterPlant = false;

    public Manager.PollenType PollenType = Manager.PollenType.Base;

    public RustleType RustleType = RustleType.Bush;

    /// <summary>
    /// How much the plant sways. -1 (default) picks what the game uses: 0.1 for trees, 0.5 for
    /// bushes (RustleType.Bush), 1 for everything else. Game range: 0.1 to 1.
    /// </summary>
    public float ShakeAmount = -1f;

    /// <summary>
    /// Never removed by harvesting. Normal plants regrow forever. Producers produce forever, so
    /// <see cref="ProduceAmount"/> is ignored. The player can still mark it for harvest to clear
    /// it. Wildflowers with this set are only harvested when marked.
    /// </summary>
    public bool InfiniteRegrow = false;

    // ---- Producing (fruit trees, berry bushes...) ------------------------------------------------
    // A producer grows once, then is plucked again and again. Each pluck drops ONE produce item;
    // the game hard-codes that. After a pluck the sprite drops back to ProduceResetStage and works
    // back up to the last stage over ProduceTimeInSeconds. The first pluck is ready as soon as the
    // plant is fully grown. After ProduceAmount plucks, the next one is the final harvest
    // (CropYield, seeds, and felling for trees).

    public bool Producer = false;

    /// <summary>Plucks before the final harvest.</summary>
    public int ProduceAmount = 3;

    /// <summary>Time between plucks, once fully grown.</summary>
    public float ProduceTimeInSeconds = 60f;

    /// <summary>What each pluck drops (any item id form, see below). Null = the crop item.</summary>
    public string ProduceItemId;

    /// <summary>
    /// Growth stage the sprite resets to after a pluck. The stages after it are the "ripening"
    /// look, and the last stage is "ready". -1 (default) = the stage before the last for
    /// plants, and <see cref="TrunkFromStage"/> for trees.
    /// The sprite stays on this stage for most of the cycle and only moves to later stages near
    /// the end, so a two-stage cycle (bare, then fruit) looks best.
    /// </summary>
    public int ProduceResetStage = -1;

    // ---- Harvest -------------------------------------------------------------------------------

    /// <summary>For trees this is per trunk segment (the game drops along the fallen trunk).</summary>
    public int CropYieldMin = 1;
    public int CropYieldMax = 3;

    /// <summary>Seeds returned on the final harvest. For trees this is per trunk segment.</summary>
    public int SeedReturnMin = 1;
    public int SeedReturnMax = 2;

    // ---- Economy -------------------------------------------------------------------------------

    /// <summary>Sell value of one crop.</summary>
    public int CropValue = 10;

    /// <summary>Sell value of one seed.</summary>
    public int SeedValue = 2;

    /// <summary>Shop price of one seed. The seed shows up in the shop once the player has owned one.</summary>
    public int SeedCost = 5;

    public bool SeedPurchasable = true;

    public bool IsTree => PollenType == Manager.PollenType.Tree;

    internal void Validate()
    {
      Ids.ValidateLocalId(Id, "Custom plant");
      if (string.IsNullOrEmpty(DisplayName))
        throw new ArgumentException($"Custom plant '{Id}' needs a DisplayName.");
      if (GrowthTextures == null || GrowthTextures.Length == 0)
        throw new ArgumentException($"Custom plant '{Id}' needs at least one growth texture.");
      if (SeedTexture == null)
        throw new ArgumentException($"Custom plant '{Id}' needs a seed texture.");
      if (CropTexture == null && string.IsNullOrEmpty(CropItemId))
        throw new ArgumentException($"Custom plant '{Id}' needs a CropTexture or a CropItemId.");
      int stages = GrowthTextures.Length;
      if (TrunkFromStage < -1 || TrunkFromStage >= stages)
        throw new ArgumentException($"Custom plant '{Id}' TrunkFromStage must be -1 or a growth stage index (0-{stages - 1}).");
      if (ProduceResetStage < -1 || ProduceResetStage >= stages)
        throw new ArgumentException($"Custom plant '{Id}' ProduceResetStage must be -1 or a growth stage index (0-{stages - 1}).");
      if (Producer)
      {
        if (ProduceAmount < 0)
          throw new ArgumentException($"Custom plant '{Id}' ProduceAmount can't be negative.");
        if (ProduceTimeInSeconds <= 0f)
          throw new ArgumentException($"Custom plant '{Id}' ProduceTimeInSeconds must be positive.");
        if (IsTree && TrunkFromStage >= 0 && ProduceResetStage >= 0 && TrunkFromStage != ProduceResetStage)
          throw new ArgumentException(
            $"Custom tree '{Id}': TrunkFromStage ({TrunkFromStage}) and ProduceResetStage ({ProduceResetStage}) " +
            "must match. The game uses one field for both. Set only one of them.");
      }
    }

    internal float ResolveShakeAmount()
    {
      if (ShakeAmount >= 0f) return ShakeAmount;
      if (IsTree) return 0.1f;
      return RustleType == RustleType.Bush ? 0.5f : 1f;
    }

    /// <summary>The value for PlantData.growthIndexToHopBackToOnProduce (trunk stage and/or pluck reset).</summary>
    internal int ResolveHopBackStage()
    {
      int last = GrowthTextures.Length - 1;
      int trunk = TrunkFromStage < 0 ? last : TrunkFromStage;
      if (!Producer) return trunk;
      if (ProduceResetStage >= 0) return ProduceResetStage;
      return IsTree ? trunk : Math.Max(0, last - 1);
    }
  }
}
