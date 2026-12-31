// Checks for TinyLib's parsers, run outside the game with mono: see run.sh.
// Not part of TinyLib.csproj (it lists its files), so it never ships in the mod.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using TinyLib;
using UnityEngine;

public static class SelfTest
{
  /// <summary>Controls.TryParse (internal) as "Key|Alt", or null when refused.</summary>
  private static string Keys(string text)
  {
    var m = typeof(Controls).GetMethod("TryParse", BindingFlags.NonPublic | BindingFlags.Static);
    var args = new object[] { text, null, null };
    return (bool)m.Invoke(null, args) ? args[1] + "|" + args[2] : null;
  }

  private static string ControlsFormat(KeyCode key, KeyCode alt) =>
    (string)typeof(Controls).GetMethod("Format", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, new object[] { key, alt });

  private static int _failures;

  public static int Main(string[] args)
  {
    string dir = args[0]; // this Tests folder (the PNGs are next to this file)

    // PNG: 8-bit RGBA (a copy of the example maple's full-top.png). Expected pixels come from PIL; (x, y) counted from the top.
    var top = Decode(Path.Combine(dir, "rgba8.png"), out int w, out int h);
    Check(w == 27 && h == 45, $"rgba8.png size {w}x{h}");
    CheckPixel(top, w, h, 0, 0, new Color32(1, 61, 37, 0));
    CheckPixel(top, w, h, 7, 0, new Color32(92, 39, 1, 255));
    CheckPixel(top, w, h, 13, 44, new Color32(150, 97, 11, 255));

    // PNG: 4-bit palette with transparency (tRNS), 3x2.
    var pal = Decode(Path.Combine(dir, "palette4.png"), out w, out h);
    Check(w == 3 && h == 2, $"palette4.png size {w}x{h}");
    CheckPixel(pal, w, h, 0, 0, new Color32(255, 0, 0, 255));
    CheckPixel(pal, w, h, 2, 0, new Color32(0, 0, 255, 128));
    CheckPixel(pal, w, h, 0, 1, new Color32(10, 20, 30, 0));
    CheckPixel(pal, w, h, 2, 1, new Color32(0, 255, 0, 255));

    // Hex colours.
    Check(Same(TextureSources.Hex("#ffc93c"), new Color32(255, 201, 60, 255)), "Hex #ffc93c");
    Check(Same(TextureSources.Hex("00000096"), new Color32(0, 0, 0, 150)), "Hex 00000096");

    // Controls.cfg key text: one or two Unity KeyCode names, any case; "" and "None" mean no key; junk is refused.
    Check(Keys("E") == "E|None", "keys E: " + Keys("E"));
    Check(Keys(" w ,  uparrow ") == "W|UpArrow", "keys 'w, uparrow' (case, spaces): " + Keys(" w ,  uparrow "));
    Check(Keys("") == "None|None" && Keys("None") == "None|None", "empty and None mean no key");
    Check(Keys("Banana") == null && Keys("E, F, G") == null && Keys("E,Nope") == null, "bad names and three keys refused");
    Check(Keys(ControlsFormat(KeyCode.LeftShift, KeyCode.RightShift)) == "LeftShift|RightShift", "Format then parse round trip");
    Check(Controls.KeyName(KeyCode.LeftShift) == "Left Shift" && Controls.KeyName(KeyCode.Alpha1) == "1" && Controls.KeyName(KeyCode.BackQuote) == "`",
      "KeyName: " + Controls.KeyName(KeyCode.LeftShift) + ", " + Controls.KeyName(KeyCode.Alpha1) + ", " + Controls.KeyName(KeyCode.BackQuote));
    Check(Controls.KeyName(KeyCode.KeypadDivide) == "Num /" && Controls.KeyName(KeyCode.Keypad5) == "Num 5" && Controls.KeyName(KeyCode.KeypadEnter) == "Num Enter",
      "keypad names: " + Controls.KeyName(KeyCode.KeypadDivide) + ", " + Controls.KeyName(KeyCode.Keypad5) + ", " + Controls.KeyName(KeyCode.KeypadEnter));

    // Machine saves: values survive the .tinylib file's quoting and parsing.
    var save = new MachineSave();
    save.Set("n", 7); save.Set("f", 0.1f); save.Set("b", true); save.Set("s", "a \"q\" \\ \n");
    var saveText = save.ToJson();
    var back = MachineSave.FromJson(saveText);
    Check(back.GetInt("n") == 7 && back.GetFloat("f") == 0.1f && back.GetBool("b") && back.GetString("s") == "a \"q\" \\ \n" && back.GetInt("missing", -1) == -1,
      "machine save round trip: " + saveText);

    // Commands: quoted arguments stay together.
    string[] got = null;
    Commands.Register(new Commands.Command { Name = "t", Aliases = new[] { "tt" }, Run = ctx => got = ctx.Args });
    Commands.Execute("/t a \"b c\"  d", (text, kind) => { });
    Check(got != null && string.Join("|", got) == "a|b c|d", "args of /t a \"b c\"  d: " + (got == null ? "none" : string.Join("|", got)));

    // Commands: replacing a command drops its old aliases.
    Commands.Register(new Commands.Command { Name = "t", Run = ctx => { } });
    var kinds = new List<Commands.LogKind>();
    Commands.Execute("/tt", (text, kind) => kinds.Add(kind));
    Check(kinds.Contains(Commands.LogKind.Error), "old alias /tt is gone after /t was replaced");

    // Commands: Tab completes names, then the arguments a command suggests (spaces allowed, any case).
    Func<string, string> Tab = line => string.Join("|", Commands.Complete(line));
    Commands.RegisterType("food", () => new[] { "Wheat", "Wheat Flour", null, "Egg" });
    Commands.RegisterType("none", () => null);
    Commands.Register(new Commands.Command { Name = "tabtest", Aliases = new[] { "tabalias" }, Run = ctx => { }, Usage = "<food> [<amount>]" });
    Check(Tab("/tabt") == "tabtest", "Tab on a name: " + Tab("/tabt"));
    Check(Tab("/tabtest ") == "tabtest Wheat|tabtest Wheat Flour|tabtest Egg", "Tab with no argument yet: " + Tab("/tabtest "));
    Check(Tab("/tabalias  wheat f") == "tabalias Wheat Flour", "Tab on an alias, an argument with a space: " + Tab("/tabalias  wheat f"));
    Check(Tab("/t x") == "" && Tab("/nosuch x") == "", "Tab without suggestions or command gives nothing");
    Check(Tab("/style d") == "style dark", "Tab on /style d: " + Tab("/style d"));
    Check(Tab("/help tabte") == "help tabtest", "Tab on /help tabte: " + Tab("/help tabte"));
    Check(Tab("/tabtest flour") == "tabtest Wheat Flour" && Commands.Fill("/tabtest flour") == "/tabtest Wheat Flour ", "Tab on the middle of a value: " + Tab("/tabtest flour"));
    Check(Tab("/tabtest egg 5") == "" && Tab("/tabtest egg ") == "", "Tab on a free value gives nothing");

    // Usage: words, <values>, [left out], a | b, nested.
    Commands.Register(new Commands.Command { Name = "tabuse", Run = ctx => { },
      Usage = "[stop | give <food> [to <who> [now]] | <n|+n> twice | <none> x]" });
    Check(Tab("/tabuse ") == "tabuse stop|tabuse give", "usage, first words: " + Tab("/tabuse "));
    Check(Tab("/tabuse give wheat f") == "tabuse give Wheat Flour", "usage, a value after a word: " + Tab("/tabuse give wheat f"));
    Check(Tab("/tabuse give Wheat Flour t") == "tabuse give Wheat Flour to", "usage, a word after a value with a space: " + Tab("/tabuse give Wheat Flour t"));
    Check(Tab("/tabuse give egg to \"A B\" ") == "tabuse give egg to \"A B\" now", "usage, after a quoted free value: " + Tab("/tabuse give egg to \"A B\" "));
    Check(Tab("/tabuse +5 t") == "tabuse +5 twice", "usage, | inside < >: " + Tab("/tabuse +5 t"));
    Commands.Register(new Commands.Command { Name = "tabbad", Run = ctx => { }, Usage = "[a <b | c] ] [" });
    Check(Tab("/tabbad ") == "tabbad a", "a malformed usage doesn't throw or hang: " + Tab("/tabbad "));

    // Commands: what Tab fills in, and the popup's structure line and options.
    Check(Commands.Fill("/tabt") == "/tabtest " && Commands.Fill("/tabtest w") == "/tabtest Wheat"
          && Commands.Fill("/tabtest wheat ") == "/tabtest Wheat Flour " && Commands.Fill("/tabtest x") == "/tabtest x"
          && Commands.Fill("hi") == "hi", "Fill: " + Commands.Fill("/tabtest w"));
    string structure;
    List<string> picks;
    Func<string, string> Hints = line => string.Join("|", Commands.Hint(line, out picks, out structure)) + "#" + structure;
    Commands.Register(new Commands.Command { Name = "tabtwo", Usage = "<n>", Description = "Two.", Run = ctx => { } });
    Check(Hints("/tabt") == "/tabtwo <n>|/tabtest <food> [<amount>]#", "popup, several names: " + Hints("/tabt"));
    Check(Hints("/tabtw") == "#/tabtwo <n>\nTwo." && Hints("/tabtwo 5") == "#/tabtwo <n>\nTwo.", "popup, one command: " + Hints("/tabtw"));
    Check(Hints("/tabtest ").StartsWith("/tabtest Wheat|/tabtest Wheat Flour|/tabtest Egg#/tabtest"), "popup, arguments: " + Hints("/tabtest "));
    Commands.Hint("/tabt", out picks, out structure);
    Check(string.Join("|", picks) == "/tabtwo |/tabtest ", "popup, picking a name leaves out its usage: " + string.Join("|", picks));
    Check(Hints("/nosuch x") == "#" && Hints("hi") == "#" && Hints("") == "#", "no popup for unknown commands and chat");

    // JSON reader (pack.json): comments, trailing commas, escapes, numbers, key order.
    var json = Parse("{ // comment\n \"a\": [1, 2.5, -3e2,], /* block */ \"s\": \"x\\\"\\u0041\\n\", \"t\": true, \"n\": null, }") as Dictionary<string, object>;
    Check(json != null && string.Join(",", json.Keys) == "a,s,t,n", "JSON object keys in file order");
    var a = json?["a"] as List<object>;
    Check(a != null && a.Count == 3 && (double)a[0] == 1 && (double)a[1] == 2.5 && (double)a[2] == -300, "JSON numbers and trailing comma in a list");
    Check(json != null && (string)json["s"] == "x\"A\n" && (bool)json["t"] && json["n"] == null, "JSON string escapes, true, null");

    // pack.json keys work in any case; the exact key wins.
    var getJson = typeof(Commands).Assembly.GetType("TinyLib.Internal.Json").GetMethod("Get", BindingFlags.Public | BindingFlags.Static);
    Func<string, string, object> Get = (text, key) => getJson.Invoke(null, new object[] { Parse(text), key });
    Check((string)Get("{\"Item\": \"Wheat\"}", "item") == "Wheat" && (string)Get("{\"ITEM\": \"a\", \"item\": \"b\"}", "item") == "b"
          && Get("{\"items\": 1}", "item") == null, "JSON keys looked up in any case, exact first");

    // JSON errors say where.
    Check(ParseError("{\"a\": 1\n \"b\": 2}").Contains("line 2"), "JSON missing comma reported on line 2: " + ParseError("{\"a\": 1\n \"b\": 2}"));
    Check(ParseError("{\"a\": \"open}").Contains("never ends"), "JSON unterminated text");
    Check(ParseError("{\"a\": tru}").Contains("line 1"), "JSON bad word");
    Check(ParseError("[1] 2").Contains("after the end"), "JSON text after the end");

    // Custom animal save file: read then write gives the same text (JsonUtility had dropped the lists).
    var saveType = typeof(Commands).Assembly.GetType("TinyLib.Internal.AnimalSaveFile");
    const string animalsJson = "{\n  \"seed\": \"-1040825561\",\n  \"animals\": [\n" +
      "    {\"type\": \"tinyextras.sheep\", \"name\": \"Dolly \\\"D\\\"\", \"x\": 1.5, \"y\": -2.25, \"z\": 0, \"growth\": 3, \"hunger\": 0.1},\n" +
      "    {\"type\": \"tinyextras.sheep\", \"name\": \"B\", \"x\": 0, \"y\": 0, \"z\": 0, \"growth\": 0, \"hunger\": 1}\n" +
      "  ],\n  \"deliveries\": [\n    {\"type\": \"tinyextras.sheep\", \"timeRemaining\": 250.5}\n  ]\n}\n";
    object animalFile = saveType.GetMethod("Read", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, new object[] { animalsJson });
    string animalsBack = (string)saveType.GetMethod("Write", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(animalFile, null);
    Check(animalsBack == animalsJson, "animal save round trip:\n" + animalsBack);

    SaveFilesChecks();
    GuideChecks();

    // pack.json "extras": a list of objects with aliases becomes List<RecipeOutput> (the recipe class itself needs the game's DLL).
    var fields = Activator.CreateInstance(typeof(Commands).Assembly.GetType("TinyLib.Internal.JsonFields"));
    var extras = fields.GetType().GetMethod("Convert").Invoke(fields, new object[] {
      Parse("[{\"item\": \"MapleSyrup\", \"chance\": 0.25}, {\"itemId\": \"Seed\", \"count\": 3}]"), typeof(List<RecipeOutput>), "test" }) as List<RecipeOutput>;
    Check(extras != null && extras.Count == 2 && extras[0].ItemId == "MapleSyrup" && extras[0].Chance == 0.25f && extras[0].Count == 1
          && extras[1].ItemId == "Seed" && extras[1].Count == 3 && extras[1].Chance == 1f, "JSON extras list");

    // The example pack parses (it lives in the TinyT.ExampleContent repo next to this one, when present).
    string example = Path.Combine(dir, "..", "..", "TinyT.ExampleContent", "JsonPack", "pack.json");
    if (File.Exists(example))
    {
      var pack = Parse(File.ReadAllText(example)) as Dictionary<string, object>;
      Check(pack != null && pack.ContainsKey("items"), "example pack.json parses to an object with items");
    }

    Console.WriteLine(_failures == 0 ? "All checks passed." : $"{_failures} check(s) failed.");
    return _failures == 0 ? 0 : 1;
  }

  /// <summary>The Guide Book's crop numbers and text.</summary>
  private static void GuideChecks()
  {
    Assembly lib = typeof(Commands).Assembly;
    Func<string, string, object[], object> Call = (type, name, a) =>
      lib.GetType("TinyLib.UI." + type).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, a);
    Action<string, object, object[]> Crop = (name, want, a) =>
    {
      object got = Call("CropGuide", name, a);
      Check(want.Equals(got), "crop guide " + name + "(" + string.Join(", ", a) + ") is " + got + " but should be " + want);
    };
    Crop("CropName", "Wheat", new object[] { "Wheat Seed", false });
    Crop("CropName", "Sunflower", new object[] { "Sunflower Seeds", false });
    Crop("CropName", "Apple Tree", new object[] { "Apple Sapling", true });
    Crop("CropName", "Maple Tree", new object[] { "Maple Tree Sapling", true });
    Crop("Time", "45s", new object[] { 45f });
    Crop("Time", "2m", new object[] { 120f });
    Crop("Time", "5m 40s", new object[] { 340f });
    Crop("Range", "1", new object[] { 1, 1 });
    Crop("Range", "0 to 1", new object[] { 0, 1 });
    Crop("Harvests", 4, new object[] { false, 0, 3 });
    Crop("Harvests", 2, new object[] { true, 2, 1 });
    Crop("Harvests", 1, new object[] { true, 1, 3 });

    // Waterings, against the game's own steps: watering adds 1, and passing count/(n+1) dries it and adds 1.
    for (int n = 1; n <= 6; n++)
    {
      int count = 1, waterings = 1;
      for (int step = 1; step < 1000; step++)
        if (step * (n + 1) > 1000 * count) { count += 2; waterings++; }
      Crop("Waterings", waterings, new object[] { n });
    }

    var parts = (IList)Call("GuidePage", "SplitHeadings", new object[] { "Intro.\n\nKEYS (by default)\n- T: water\n- WASD: walk\n\n1. Go" });
    Check(string.Join("|", parts.Cast<object>()) == "(False, Intro.)|(True, KEYS (by default))|(False, \u2022 T: water\n\u2022 WASD: walk\n\n1. Go)",
          "guide headings: " + string.Join("|", parts.Cast<object>()));
  }

  /// <summary>SaveFiles: whole-file writes, and captured files written only after the game wrote that same save.</summary>
  private static void SaveFilesChecks()
  {
    string dir = Path.Combine(Path.GetTempPath(), "TinyLibSelfTest" + Guid.NewGuid().ToString("N"));
    string game = Path.Combine(dir, "saveEn.dat"), mod = Path.Combine(dir, "Saves", "mod.json");
    Type files = typeof(Commands).Assembly.GetType("TinyLib.Internal.SaveFiles");
    Func<string, object[], object> Call = (name, a) => files.GetMethod(name, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static).Invoke(null, a);
    // The game's SaveCoroutine for this save object, run to its end like DoSave does.
    Action<object, IEnumerator> RunSave = (save, coroutine) =>
    {
      var a = new object[] { save, game, coroutine };
      Call("SaveCoroutinePostfix", a);
      var run = (IEnumerator)a[2];
      while (run.MoveNext()) { }
    };
    try
    {
      Call("Write", new object[] { mod, "one" });
      Check(File.ReadAllText(mod) == "one", "SaveFiles.Write creates the file and its folder");
      Call("Write", new object[] { mod, "two" });
      Check(File.ReadAllText(mod) == "two", "SaveFiles.Write replaces the file");
      Check(Directory.GetFiles(Path.GetDirectoryName(mod)).Length == 1, "SaveFiles.Write leaves no temp file");

      object menuOnly = new SaveManager.SaveObject(), farm = new SaveManager.SaveObject(), menu = new SaveManager.SaveObject();
      Call("Capture", new object[] { menuOnly, mod + "2", "stale" });
      RunSave(menu, GameSave(game, true)); // a menu save: not the captured object
      Check(!File.Exists(mod + "2") && File.ReadAllText(mod) == "two", "a menu save writes no farm data");
      Call("Capture", new object[] { farm, mod, "three" });
      RunSave(farm, GameSave(game, true));
      Check(File.ReadAllText(mod) == "three" && !File.Exists(mod + "2"), "a farm save writes its own capture and no stale one");
      Call("Capture", new object[] { menu, mod, "four" });
      try { RunSave(menu, GameSave(game, false)); }
      catch (NullReferenceException) { } // it logs an error, and MelonLoader's logger only works in the game
      Check(File.ReadAllText(mod) == "three", "a farm save that failed writes no farm data");
    }
    finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
  }

  private static IEnumerator GameSave(string path, bool works)
  {
    yield return null;
    System.Threading.Thread.Sleep(20); // so the file time differs
    if (works) File.WriteAllText(path, "game");
  }

  private static Color32[] Decode(string path, out int width, out int height)
  {
    MethodInfo decode = typeof(Commands).Assembly.GetType("TinyLib.Internal.PngDecoder")
      .GetMethod("Decode", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
    object[] call = { File.ReadAllBytes(path), 0, 0 };
    var pixels = (Color32[])decode.Invoke(null, call);
    width = (int)call[1];
    height = (int)call[2];
    return pixels;
  }

  private static object Parse(string text)
  {
    MethodInfo parse = typeof(Commands).Assembly.GetType("TinyLib.Internal.Json").GetMethod("Parse", BindingFlags.Public | BindingFlags.Static);
    try { return parse.Invoke(null, new object[] { text }); }
    catch (TargetInvocationException e) { throw e.InnerException; }
  }

  /// <summary>The syntax error message for bad JSON, or "" if it parsed.</summary>
  private static string ParseError(string text)
  {
    try { Parse(text); return ""; }
    catch (FormatException e) { return e.Message; }
  }

  private static void CheckPixel(Color32[] pixels, int w, int h, int x, int yFromTop, Color32 want)
  {
    Color32 c = pixels[(h - 1 - yFromTop) * w + x]; // the decoder returns rows bottom-up, like Unity
    Check(Same(c, want), $"pixel ({x},{yFromTop}) is {c} but should be {want}");
  }

  private static bool Same(Color32 a, Color32 b) => a.r == b.r && a.g == b.g && a.b == b.b && a.a == b.a;

  private static void Check(bool ok, string what)
  {
    if (ok) return;
    _failures++;
    Console.WriteLine("FAIL: " + what);
  }
}
