# Getting started

## What you need

- Tiny Terraces with **MelonLoader 0.7.3** installed.
- `TinyLib.dll` in the game's `Mods` folder.
- A .NET Framework 4.8 class library project (old-style csproj; build with `msbuild`, Rider or
  Visual Studio).

## Project setup

Set the game folder once (the Windows install, or the CrossOver bottle's copy on a Mac):

```xml
<PropertyGroup>
  <GameDir>C:\Program Files (x86)\Steam\steamapps\common\Tiny Terraces\TinyTerraces</GameDir>
</PropertyGroup>
```

Reference MelonLoader, the game and TinyLib. Everything is `Private=False`: those DLLs are already
in the game, so they must not be copied next to your mod. TinyLib in particular is its own mod and
would otherwise load twice.

```xml
<ItemGroup>
  <Reference Include="MelonLoader">
    <HintPath>$(GameDir)\MelonLoader\net472\MelonLoader.dll</HintPath>
    <Private>False</Private>
  </Reference>
  <Reference Include="Assembly-CSharp">
    <HintPath>$(GameDir)\Tiny Terraces_Data\Managed\Assembly-CSharp.dll</HintPath>
    <Private>False</Private>
  </Reference>
  <Reference Include="UnityEngine.CoreModule">
    <HintPath>$(GameDir)\Tiny Terraces_Data\Managed\UnityEngine.CoreModule.dll</HintPath>
    <Private>False</Private>
  </Reference>
  <Reference Include="TinyLib">
    <HintPath>$(GameDir)\Mods\TinyLib.dll</HintPath>
    <Private>False</Private>
  </Reference>
</ItemGroup>
```

For menus and windows also reference `UnityEngine.IMGUIModule` (from the game's `missingLibs`
folder), `UnityEngine.TextRenderingModule` and, for hotkeys, `UnityEngine.InputLegacyModule`.

The TinyT repos share a `TinyT.Shared.props` that defines `GameDir` and copies the built DLL into
`Mods` after every build. Copy it into your project if you want the same:

```xml
<Import Project="TinyT.Shared.props" />
```

Override the game path without editing it with `msbuild -p:GameDir="/path/to/TinyTerraces"`, and
turn the copy off with `-p:CopyToGameMods=false`.

## The mod class

```csharp
using MelonLoader;
using TinyLib;

[assembly: MelonInfo(typeof(MyMod.MyModMain), "My Mod", "1.0.0", "You")]
[assembly: MelonGame("", "")]

namespace MyMod
{
  public class MyModMain : MelonMod
  {
    public override void OnInitializeMelon()
    {
      var pack = Content.CreatePack("MyMod");
      pack.AddItem(new CustomItemDefinition
      {
        Id = "Pebble",
        DisplayName = "Pebble",
        Description = "A smooth little stone.",
        Texture = pack.EmbeddedTexture("Assets/pebble.png"),
        Value = 3,
      });
    }
  }
}
```

Add the PNG to the csproj so it's embedded in the DLL:

```xml
<ItemGroup>
  <EmbeddedResource Include="Assets\**\*.png" />
</ItemGroup>
```

**Register everything in `OnInitializeMelon`.** TinyLib builds the game objects the first time the
game loads its item list (when a farm starts). Anything registered after that logs a warning and
only appears after a restart.

MelonLoader loads mods in dependency order, so TinyLib is always ready before your mod.

## Trying it

1. Build; the DLL goes to `Mods`.
2. Start the game and load a farm.
3. Open the console with `` ` `` and run `/report`. It lists every pack, what was built, and any
   warnings or errors, including problems with your textures.
4. To get one, use [TinyUtility](https://github.com/Epic-Oreo/TinyUtility)'s Add Item window or
   `/give pebble`. To sell it in the shop, set `Purchasable = true` and a `Cost`; like the game's
   own items, it's listed once the player has owned one.

Everything TinyLib logs also goes to `MelonLoader/Latest.log`, prefixed `[TinyLib]`.

## Next

- [Content](content.md) for plants, trees and recipes.
- [Menu, windows and commands](ui.md) to add your own UI.
- [Gotchas](gotchas.md) before you get too far.
