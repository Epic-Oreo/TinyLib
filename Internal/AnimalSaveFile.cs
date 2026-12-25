using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using UnityEngine;

namespace TinyLib.Internal
{
  /// <summary>
  /// UserData/TinyLib/Saves/animals_slot&lt;N&gt;.json: custom animals, kept out of the game's save.
  /// Not JsonUtility: in this game it wrote the seed but dropped both lists, so sheep vanished on reload.
  /// Unity-free (bar Vector3) so the self-test can run it.
  /// </summary>
  internal sealed class AnimalSaveFile
  {
    public string seed;
    public List<SavedAnimal> animals = new List<SavedAnimal>();
    public List<SavedDelivery> deliveries = new List<SavedDelivery>();

    internal string Write()
    {
      string N(float f) => f.ToString("R", CultureInfo.InvariantCulture);
      var sb = new StringBuilder();
      sb.Append("{\n  \"seed\": ").Append(Json.Quote(seed ?? "")).Append(",\n  \"animals\": [");
      for (int i = 0; i < animals.Count; i++)
      {
        SavedAnimal a = animals[i];
        sb.Append(i == 0 ? "\n" : ",\n").Append("    {\"type\": ").Append(Json.Quote(a.type)).Append(", \"name\": ").Append(Json.Quote(a.name ?? ""))
          .Append($", \"x\": {N(a.pos.x)}, \"y\": {N(a.pos.y)}, \"z\": {N(a.pos.z)}, \"growth\": {N(a.growth)}, \"hunger\": {N(a.hunger)}}}");
      }
      sb.Append("\n  ],\n  \"deliveries\": [");
      for (int i = 0; i < deliveries.Count; i++)
      {
        SavedDelivery d = deliveries[i];
        sb.Append(i == 0 ? "\n" : ",\n").Append("    {\"type\": ").Append(Json.Quote(d.type)).Append($", \"timeRemaining\": {N(d.timeRemaining)}}}");
      }
      return sb.Append("\n  ]\n}\n").ToString();
    }

    internal static AnimalSaveFile Read(string text)
    {
      if (!(Json.Parse(text) is Dictionary<string, object> root)) return null;
      var file = new AnimalSaveFile { seed = Json.AsString(Json.Get(root, "seed")) };
      float F(Dictionary<string, object> o, string k) => (float)Json.AsDouble(Json.Get(o, k));
      if (Json.Get(root, "animals") is List<object> animals)
        foreach (var o in animals.OfType<Dictionary<string, object>>())
          file.animals.Add(new SavedAnimal
          {
            type = Json.AsString(Json.Get(o, "type")), name = Json.AsString(Json.Get(o, "name")),
            pos = new Vector3(F(o, "x"), F(o, "y"), F(o, "z")), growth = F(o, "growth"), hunger = F(o, "hunger"),
          });
      if (Json.Get(root, "deliveries") is List<object> deliveries)
        foreach (var o in deliveries.OfType<Dictionary<string, object>>())
          file.deliveries.Add(new SavedDelivery { type = Json.AsString(Json.Get(o, "type")), timeRemaining = F(o, "timeRemaining") });
      return file;
    }
  }

  internal sealed class SavedAnimal
  {
    public string type; // full id
    public string name;
    public Vector3 pos;
    public float growth;
    public float hunger;
  }

  internal sealed class SavedDelivery
  {
    public string type;
    public float timeRemaining;
  }
}
