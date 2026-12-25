using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace TinyLib.Internal
{
  /// <summary>
  /// Fills public fields from JSON by name (case-insensitive), converting values to the field's type.
  /// Used for pack.json definitions (CustomItemDefinition...) and for "set" blocks that change game
  /// Items and PlantData, so every public field works without TinyLib listing them.
  /// </summary>
  internal sealed class JsonFields
  {
    /// <summary>The pack.json folder; texture paths are relative to it.</summary>
    public string Folder;

    /// <summary>Resolves item references. Null while reading definitions (they hold ids as strings).</summary>
    public Func<string, Item> ResolveItem;

    /// <summary>Shorter names allowed in JSON, per type: alias -> field name.</summary>
    private static readonly Dictionary<Type, Dictionary<string, string>> Aliases = new Dictionary<Type, Dictionary<string, string>>
    {
      [typeof(CustomItemDefinition)] = Map(("name", "DisplayName"), ("image", "Texture"), ("color", "UsableColor")),
      [typeof(CustomPlantDefinition)] = Map(("name", "DisplayName"), ("stages", "GrowthTextures"), ("seed", "SeedTexture"),
                                            ("crop", "CropTexture"), ("trunk", "TrunkTexture"), ("shadow", "ShadowTexture")),
      [typeof(CustomMachineDefinition)] = Map(("name", "DisplayName"), ("image", "Texture"), ("base", "BaseStation"), ("copies", "BaseStation"),
                                              ("frames", "AnimationTextures")),
      [typeof(CustomRecipeDefinition)] = Map(("output", "OutputItemId"), ("time", "ProductionTimeInSeconds"), ("building", "Station"),
                                             ("count", "OutputCount"), ("extras", "ExtraOutputs")),
      [typeof(RecipeOutput)] = Map(("item", "ItemId")),
    };

    private static Dictionary<string, string> Map(params (string, string)[] pairs) =>
      pairs.ToDictionary(p => p.Item1, p => p.Item2, StringComparer.OrdinalIgnoreCase);

    /// <summary>Sets every key of <paramref name="json"/> on <paramref name="target"/>. Unknown keys are reported.</summary>
    public void Fill(object target, Dictionary<string, object> json, string where, params string[] ignoreKeys)
    {
      Type type = target.GetType();
      FieldInfo[] fields = type.GetFields(BindingFlags.Public | BindingFlags.Instance);
      Aliases.TryGetValue(type, out var aliases);

      foreach (var prop in json)
      {
        if (prop.Key.StartsWith("_") || ignoreKeys.Contains(prop.Key, StringComparer.OrdinalIgnoreCase)) continue;
        string name = aliases != null && aliases.TryGetValue(prop.Key, out var real) ? real : prop.Key;
        FieldInfo field = fields.FirstOrDefault(f => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (field == null)
        {
          Diag.Warning($"{where}: '{type.Name}' has no field '{prop.Key}', ignored. Close matches: " +
                       string.Join(", ", Suggest(prop.Key, fields.Select(f => f.Name))));
          continue;
        }
        try
        {
          field.SetValue(target, Convert(prop.Value, field.FieldType, $"{where}.{prop.Key}"));
        }
        catch (Exception ex)
        {
          Diag.Error($"{where}.{prop.Key}: {ex.Message}");
        }
      }
    }

    /// <summary>Converts a value from <see cref="Json.Parse"/> to <paramref name="type"/>.</summary>
    public object Convert(object token, Type type, string where)
    {
      if (token == null)
        return type.IsValueType ? Activator.CreateInstance(type) : null;

      if (type == typeof(string)) return Json.AsString(token);
      if (type == typeof(int)) return Json.AsInt(token);
      if (type == typeof(float)) return (float)Json.AsDouble(token);
      if (type == typeof(double)) return Json.AsDouble(token);
      if (type == typeof(bool)) return Json.AsBool(token);
      if (type.IsEnum) return ParseEnum(token, type);
      if (type == typeof(Color32)) return TextureSources.Hex(Json.AsString(token));
      if (type == typeof(Color)) return (Color)TextureSources.Hex(Json.AsString(token));
      if (type == typeof(Func<Texture2D>)) return Texture(token, where);

      if (type == typeof(Item)) return RequireItem(Json.AsString(token), where);
      if (type == typeof(GameObject))
      {
        // Plant outputs (output_Main...) are drop templates; give the item they should drop.
        Item item = RequireItem(Json.AsString(token), where);
        return ContentRegistry.TemplateFor(item);
      }

      if (type.IsArray)
      {
        Type element = type.GetElementType();
        var values = AsArray(token).Select((t, i) => Convert(t, element, $"{where}[{i}]")).ToArray();
        Array array = Array.CreateInstance(element, values.Length);
        for (int i = 0; i < values.Length; i++) array.SetValue(values[i], i);
        return array;
      }
      if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Dictionary<,>) && type.GetGenericArguments()[0] == typeof(string))
      {
        if (!(token is Dictionary<string, object> obj)) throw new ArgumentException("needs an object { \"name\": value, ... }.");
        Type element = type.GetGenericArguments()[1];
        var dict = (IDictionary)Activator.CreateInstance(type);
        foreach (var pair in obj) dict[pair.Key] = Convert(pair.Value, element, $"{where}.{pair.Key}");
        return dict;
      }
      if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>))
      {
        Type element = type.GetGenericArguments()[0];
        var list = (IList)Activator.CreateInstance(type);
        int i = 0;
        foreach (var t in AsArray(token)) list.Add(Convert(t, element, $"{where}[{i++}]"));
        return list;
      }

      // A small definition class (RecipeOutput...): {"item": "MapleSyrup", "chance": 0.25}.
      if (type.IsClass && type.Namespace == "TinyLib" && type.GetConstructor(Type.EmptyTypes) != null && token is Dictionary<string, object> fields)
      {
        object value = Activator.CreateInstance(type);
        Fill(value, fields, where);
        return value;
      }

      throw new ArgumentException($"can't set a {type.Name} from JSON (use ModifyItem/ModifyPlant in C# for this field).");
    }

    /// <summary>A list, or a single value as a list of one.</summary>
    private static List<object> AsArray(object token) => token as List<object> ?? new List<object> { token };

    private Item RequireItem(string id, string where)
    {
      if (ResolveItem == null) throw new ArgumentException("item references aren't allowed here.");
      Item item = ResolveItem(id);
      if (item == null) throw new ArgumentException($"no item '{id}'.");
      return item;
    }

    private static object ParseEnum(object token, Type type)
    {
      if (token is double) return Enum.ToObject(type, Json.AsInt(token));
      string text = Json.AsString(token);
      foreach (string name in Enum.GetNames(type))
        if (name.Equals(text, StringComparison.OrdinalIgnoreCase)) return Enum.Parse(type, name);
      throw new ArgumentException($"'{text}' isn't a {type.Name}. Use one of: {string.Join(", ", Enum.GetNames(type))}.");
    }

    /// <summary>
    /// A texture: "file.png" (relative to the pack folder),
    /// {"file": "top.png", "canvas": [27, 53], "at": [0, 0]} to pad it onto a canvas (TextureSources.OnCanvas),
    /// or {"palette": {"g": "2d935a"}, "rows": ["..g..", ".ggg."]} to draw it in text (TextureSources.FromAscii).
    /// </summary>
    private Func<Texture2D> Texture(object token, string where)
    {
      if (token is string path)
        return TextureSources.FromPng(PathInPack(path));

      if (token is Dictionary<string, object> obj)
      {
        if (Json.Get(obj, "rows") != null)
        {
          var palette = new Dictionary<char, Color32>();
          object paletteJson = Json.Get(obj, "palette");
          if (paletteJson != null && !(paletteJson is Dictionary<string, object>)) throw new ArgumentException($"palette must be an object {{...}}, not {Json.Describe(paletteJson)}.");
          foreach (var p in (Dictionary<string, object>)paletteJson ?? new Dictionary<string, object>())
          {
            if (p.Key.Length != 1) throw new ArgumentException($"palette keys must be one character, not '{p.Key}'.");
            palette[p.Key[0]] = TextureSources.Hex(Json.AsString(p.Value));
          }
          string[] rows = AsArray(Json.Get(obj, "rows")).Select(Json.AsString).ToArray();
          return TextureSources.FromAscii(where, palette, rows);
        }

        if (Json.Get(obj, "file") != null)
        {
          Func<Texture2D> file = TextureSources.FromPng(PathInPack(Json.AsString(Json.Get(obj, "file"))));
          if (Json.Get(obj, "canvas") == null) return file;
          int[] canvas = AsArray(Json.Get(obj, "canvas")).Select(Json.AsInt).ToArray();
          object atJson = Json.Get(obj, "at");
          int[] at = atJson != null ? AsArray(atJson).Select(Json.AsInt).ToArray() : new[] { 0, 0 };
          if (canvas.Length != 2 || at.Length != 2) throw new ArgumentException("canvas and at need two numbers: [width, height], [x, y].");
          return TextureSources.OnCanvas(file, canvas[0], canvas[1], at[0], at[1]);
        }
      }
      throw new ArgumentException("a texture is \"file.png\", {\"file\": ..., \"canvas\": [w, h], \"at\": [x, y]} or {\"palette\": ..., \"rows\": [...]}.");
    }

    private string PathInPack(string relative)
    {
      if (Folder == null || Path.IsPathRooted(relative)) return relative;
      return Path.Combine(Folder, relative.Replace('/', Path.DirectorySeparatorChar));
    }

    private static IEnumerable<string> Suggest(string wanted, IEnumerable<string> names)
    {
      string w = wanted.ToLowerInvariant();
      return names.OrderBy(n => Distance(w, n.ToLowerInvariant())).Take(3);
    }

    private static int Distance(string a, string b)
    {
      var d = new int[a.Length + 1, b.Length + 1];
      for (int i = 0; i <= a.Length; i++) d[i, 0] = i;
      for (int j = 0; j <= b.Length; j++) d[0, j] = j;
      for (int i = 1; i <= a.Length; i++)
      for (int j = 1; j <= b.Length; j++)
        d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
      return d[a.Length, b.Length];
    }
  }
}
