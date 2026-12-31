using System.Collections.Generic;
using System.Linq;
using MelonLoader;
using TinyLib.Internal;
using UnityEngine;

namespace TinyLib.UI
{
  /// <summary>
  /// Every loaded mod (MelonLoader's list) with its version and author, and what its TinyLib content
  /// packs add; JSON packs, which have no DLL, are listed after. Opened from Settings and the
  /// "Mods" button on the title screen (VersionDisplay).
  /// </summary>
  internal sealed class ModsWindow : TinyWindow
  {
    private readonly ScrollList _list = new ScrollList();

    public ModsWindow() : base("Mods", new Rect(320, 10, 380, 420))
    {
      StaysWhenMenuHidden = true; // the title-screen button opens it on its own
      ShowInMainMenu = false;     // its button is in Settings
    }

    public override string MenuButtonLabel => $"Mods ({MelonBase.RegisteredMelons.Count})";

    protected override void DrawContent()
    {
      var packs = ContentRegistry.AllPacks.ToList();
      _list.Begin();
      foreach (MelonBase melon in MelonBase.RegisteredMelons.OrderBy(m => m.Info.Name))
      {
        GUILayout.Label($"{melon.Info.Name}  v{melon.Info.Version}", TinyUI.HeaderLabel);
        if (!string.IsNullOrEmpty(melon.Info.Author)) GUILayout.Label("by " + melon.Info.Author, TinyUI.SmallLabel);
        var assembly = melon.MelonAssembly?.Assembly;
        foreach (ContentPack pack in packs.Where(p => p.Assembly != null && p.Assembly == assembly))
          GUILayout.Label(Describe(pack), TinyUI.SmallLabel);
        GUILayout.Space(4);
      }

      var jsonPacks = packs.Where(p => p.Assembly == null || !MelonBase.RegisteredMelons.Any(m => m.MelonAssembly?.Assembly == p.Assembly)).ToList();
      if (jsonPacks.Count > 0)
      {
        GUILayout.Space(4);
        GUILayout.Label("Content packs", TinyUI.HeaderLabel);
        foreach (ContentPack pack in jsonPacks)
        {
          GUILayout.Label($"{pack.Id}  ({pack.Source})");
          GUILayout.Label(Describe(pack), TinyUI.SmallLabel);
        }
      }
      _list.End();
    }

    /// <summary>"Pack TinyTExample: 4 items, 2 plants, 6 recipes, 2 machines" (the non-zero ones).</summary>
    private static string Describe(ContentPack pack)
    {
      var c = ContentRegistry.CountsFor(pack);
      var parts = new List<string>();
      void Add(int n, string what) { if (n > 0) parts.Add($"{n} {what}{(n == 1 ? "" : "s")}"); }
      Add(c.Items, "item");
      Add(c.Plants, "plant");
      Add(c.Recipes, "recipe");
      Add(ContentRegistry.MachineCount(pack), "machine");
      Add(ContentRegistry.ModificationCount(pack), "change");
      return $"Pack {pack.Id}: " + (parts.Count > 0 ? string.Join(", ", parts) : "nothing yet");
    }
  }
}
