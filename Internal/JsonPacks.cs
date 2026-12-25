using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MelonLoader.Utils;

namespace TinyLib.Internal
{
  /// <summary>
  /// Loads content packs written as JSON: UserData/TinyLib/Packs/&lt;folder&gt;/pack.json, with its PNGs
  /// next to it. Keys match the C# definition classes (CustomItemDefinition...), case-insensitive.
  /// Comments and trailing commas are allowed. See docs/json-packs.md and notes/notes.md, "JSON content packs".
  /// </summary>
  internal static class JsonPacks
  {
    internal static string Root => Path.Combine(MelonEnvironment.UserDataDirectory, "TinyLib", "Packs");

    internal static void LoadAll()
    {
      try
      {
        Directory.CreateDirectory(Root);
        WriteReadme();
      }
      catch (Exception ex)
      {
        Diag.Warning($"Couldn't create {Root}: {ex.Message}");
        return;
      }

      foreach (string dir in Directory.GetDirectories(Root).OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
      {
        string file = Path.Combine(dir, "pack.json");
        if (!File.Exists(file)) continue;
        try
        {
          Load(file);
        }
        catch (JsonSyntaxException ex)
        {
          Diag.Error($"{file} isn't valid JSON: {ex.Message}");
        }
        catch (Exception ex)
        {
          Diag.Error($"Couldn't load {file}: {ex.Message}");
        }
      }
    }

    private static void Load(string file)
    {
      string folder = Path.GetDirectoryName(file);
      // Our own reader, not Newtonsoft: see Json.cs for why.
      var json = Json.Parse(File.ReadAllText(file)) as Dictionary<string, object>
                 ?? throw new ArgumentException("the file must be one object { ... }.");

      string id = Json.AsString(Json.Get(json, "id"));
      if (string.IsNullOrEmpty(id))
        id = new string(Path.GetFileName(folder).Where(char.IsLetterOrDigit).ToArray());
      string shortPath = "UserData/TinyLib/Packs/" + Path.GetFileName(folder) + "/pack.json";
      ContentPack pack = ContentRegistry.CreatePack(id, null, shortPath);

      var defs = new JsonFields { Folder = folder };

      foreach (var (obj, where) in Entries(json, "items", shortPath))
        Try(where, () =>
        {
          var def = new CustomItemDefinition();
          defs.Fill(def, obj, where);
          pack.AddItem(def);
        });

      foreach (var (obj, where) in Entries(json, "plants", shortPath))
        Try(where, () =>
        {
          var def = new CustomPlantDefinition();
          defs.Fill(def, obj, where);
          pack.AddPlant(def);
        });

      // Before recipes only for readability: recipes find machines by id when the content is built.
      foreach (var (obj, where) in Entries(json, "machines", shortPath))
        Try(where, () =>
        {
          var def = new CustomMachineDefinition();
          defs.Fill(def, obj, where);
          pack.AddMachine(def);
        });

      foreach (var (obj, where) in Entries(json, "recipes", shortPath))
        Try(where, () =>
        {
          var def = new CustomRecipeDefinition();
          defs.Fill(def, obj, where);
          pack.AddRecipe(def);
        });

      // {"item": "Wheat", "set": {"value": 20}}: fields of the game's Item, converted when applied
      // (so item references in them can point at anything, including other packs' items).
      foreach (var (obj, where) in Entries(json, "modifyItems", shortPath))
        Try(where, () =>
        {
          string target = Json.AsString(Json.Get(obj, "item"));
          var set = Json.Get(obj, "set") as Dictionary<string, object> ?? throw new ArgumentException("needs \"item\" and a \"set\" object.");
          var fields = new JsonFields { Folder = folder, ResolveItem = s => ContentRegistry.ResolveItem(pack, s, where) };
          ContentRegistry.AddItemModification(pack, target, item => fields.Fill(item, set, where),
                                              string.Join(", ", set.Keys));
        });

      foreach (var (obj, where) in Entries(json, "modifyPlants", shortPath))
        Try(where, () =>
        {
          string target = Json.AsString(Json.Get(obj, "plant"));
          var set = Json.Get(obj, "set") as Dictionary<string, object> ?? throw new ArgumentException("needs \"plant\" and a \"set\" object.");
          var fields = new JsonFields { Folder = folder, ResolveItem = s => ContentRegistry.ResolveItem(pack, s, where) };
          ContentRegistry.AddPlantModification(pack, target, plant => fields.Fill(plant, set, where),
                                               string.Join(", ", set.Keys));
        });

      // "shop": ["Pebble", "Glowberry.seed"]: in the shop from the start.
      object shop = json.FirstOrDefault(p => p.Key.Equals("shop", StringComparison.OrdinalIgnoreCase)).Value;
      if (shop != null)
        Try(shortPath + " shop", () => pack.AddToShop(ItemList(shop)));

      // {"goal": 3, "items": ["Pebble"]}: goal is a progressId or a goal number.
      foreach (var (obj, where) in Entries(json, "goalUnlocks", shortPath))
        Try(where, () => pack.UnlockAtGoal(Json.AsString(Json.Get(obj, "goal")) ?? throw new ArgumentException("needs a \"goal\"."),
                                           ItemList(Json.Get(obj, "items") ?? Json.Get(obj, "item"))));

      foreach (string key in json.Keys)
      {
        string[] known = { "id", "items", "plants", "machines", "recipes", "modifyItems", "modifyPlants", "shop", "goalUnlocks" };
        if (!known.Contains(key, StringComparer.OrdinalIgnoreCase) && !key.StartsWith("_"))
          Diag.Warning($"{shortPath}: unknown section '{key}' ignored. Sections: {string.Join(", ", known)}.");
      }
    }

    private static IEnumerable<(Dictionary<string, object>, string)> Entries(Dictionary<string, object> json, string key, string file)
    {
      object section = json.FirstOrDefault(p => p.Key.Equals(key, StringComparison.OrdinalIgnoreCase)).Value;
      if (section == null) yield break;
      if (!(section is List<object> array))
      {
        Diag.Error($"{file}: \"{key}\" must be a list [ ... ].");
        yield break;
      }
      for (int i = 0; i < array.Count; i++)
      {
        if (array[i] is Dictionary<string, object> obj)
        {
          string label = new[] { "id", "output", "outputItemId", "item", "plant" }
                           .Select(k => Json.Get(obj, k) as string).FirstOrDefault(l => l != null) ?? i.ToString();
          yield return (obj, $"{file} {key}[{label}]");
        }
        else
        {
          Diag.Error($"{file}: {key}[{i}] must be an object {{ ... }}.");
        }
      }
    }

    /// <summary>"Pebble" or ["Pebble", "Wheat"] as item ids.</summary>
    private static string[] ItemList(object token)
    {
      if (token == null) throw new ArgumentException("needs \"items\": [\"id\", ...].");
      return (token as List<object> ?? new List<object> { token }).Select(Json.AsString).ToArray();
    }

    private static void Try(string where, Action action)
    {
      try
      {
        action();
      }
      catch (Exception ex)
      {
        Diag.Error($"{where}: {ex.Message}");
      }
    }

    private static void WriteReadme()
    {
      string readme = Path.Combine(Root, "README.txt");
      if (File.Exists(readme)) return;
      File.WriteAllText(readme,
        "TinyLib content packs\r\n" +
        "=====================\r\n\r\n" +
        "Each folder in here with a pack.json is a content pack. PNG paths in pack.json are relative to its folder.\r\n" +
        "Sections: id, items, plants, machines, recipes, modifyItems, modifyPlants, shop, goalUnlocks. Keys are the field names of TinyLib's\r\n" +
        "CustomItemDefinition / CustomPlantDefinition / CustomMachineDefinition / CustomRecipeDefinition (any case). // comments are allowed.\r\n\r\n" +
        "{\r\n" +
        "  \"id\": \"MyPack\",\r\n" +
        "  \"items\": [ { \"id\": \"Pebble\", \"name\": \"Pebble\", \"texture\": \"pebble.png\", \"value\": 3 } ],\r\n" +
        "  \"machines\": [ { \"id\": \"Mill\", \"name\": \"Stone Mill\", \"base\": \"Windmill\", \"cost\": 200 } ],\r\n" +
        "  \"recipes\": [ { \"output\": \"Pebble\", \"ingredients\": [\"Wheat\"], \"station\": \"Windmill\", \"time\": 20 } ],\r\n" +
        "  \"modifyItems\": [ { \"item\": \"Wheat\", \"set\": { \"value\": 20 } } ],\r\n" +
        "  \"modifyPlants\": [ { \"plant\": \"p_Carrot\", \"set\": { \"growthTimeInSeconds\": 60 } } ],\r\n" +
        "  \"goalUnlocks\": [ { \"goal\": 2, \"items\": [ \"Pebble\" ] } ]\r\n" +
        "}\r\n\r\n" +
        "Problems are listed by /report in the in-game console (press ` to open it) and in MelonLoader/Latest.log.\r\n");
    }
  }
}
