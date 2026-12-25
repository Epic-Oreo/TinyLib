using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using TinyLib.Internal;

namespace TinyLib
{
  /// <summary>
  /// Entry point for content mods. In your mod's OnInitializeMelon:
  /// <code>
  /// var pack = Content.CreatePack("MyMod");
  /// pack.AddItem(new CustomItemDefinition { ... });
  /// pack.AddPlant(new CustomPlantDefinition { ... });
  /// </code>
  /// Register everything before a save is loaded (OnInitializeMelon is the right place). The game reads
  /// its item and plant lists once, when the farm scene starts.
  /// </summary>
  public static class Content
  {
    /// <summary>
    /// Creates a content pack. <paramref name="packId"/> (letters and digits only) prefixes every save
    /// name, so two mods can't clash. Keep it stable: changing it drops the pack's content from saves.
    /// </summary>
    /// <param name="assembly">Where embedded textures are read from. Defaults to the calling mod's DLL.</param>
    [MethodImpl(MethodImplOptions.NoInlining)] // keep GetCallingAssembly accurate
    public static ContentPack CreatePack(string packId, Assembly assembly = null)
    {
      return ContentRegistry.CreatePack(packId, assembly ?? Assembly.GetCallingAssembly());
    }

    /// <summary>
    /// A built item by its full id (e.g. "mymod.glowberry" or a game Item.Id), or null.
    /// Items are built when the game first loads its content, so this is null before that.
    /// </summary>
    public static Item FindItem(string itemId) => ContentRegistry.FindItem(itemId);

    /// <summary>Every item added through TinyLib that has been built so far.</summary>
    public static IReadOnlyList<Item> CustomItems => ContentRegistry.BuiltItems;

    /// <summary>Every plant added through TinyLib that has been built so far.</summary>
    public static IReadOnlyList<PlantData> CustomPlants => ContentRegistry.BuiltPlants;

    /// <summary>
    /// The hidden object a plant spawns to drop <paramref name="item"/>: what PlantData.output_Main,
    /// output_Extra, output_Secondary, output_Sap and output_Produce hold. Use it in ModifyPlant to
    /// change a drop. Only works once the content is built (inside ModifyPlant it always is).
    /// </summary>
    public static UnityEngine.GameObject DropTemplate(Item item) => ContentRegistry.TemplateFor(item);

    /// <summary>Every custom machine (CustomMachineDefinition) that has been built so far.</summary>
    public static IReadOnlyList<BuildingData> CustomMachines => ContentRegistry.BuiltMachines;

    /// <summary>
    /// For mods that read a crafting class's static recipe lists (Oven.availableRecipes...) from
    /// outside the machine: while the returned object isn't disposed, those statics hold
    /// <paramref name="machine"/>'s own lists. Once custom machines exist, every crafting building
    /// has its own lists, so without this you may get another building's. Use with "using".
    /// </summary>
    public static System.IDisposable MachineRecipeScope(UnityEngine.Component machine) =>
      MachineRecipes.Installed ? MachineRecipes.Scope(machine) : NoScope.Instance;

    private sealed class NoScope : System.IDisposable
    {
      public static readonly NoScope Instance = new NoScope();
      public void Dispose() { }
    }

    /// <summary>
    /// Every custom item, plant, machine, animal and recipe as "kind:id", for a multiplayer mod to check
    /// that two players have the same content. Complete once <see cref="IsBuilt"/>.
    /// </summary>
    public static IEnumerable<string> ContentIds() => ContentRegistry.ContentIds();

    /// <summary>True once the custom content has been built (the game has loaded its content).</summary>
    public static bool IsBuilt => ContentRegistry.IsBuilt;
  }
}
