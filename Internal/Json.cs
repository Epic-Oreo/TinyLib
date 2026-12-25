using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace TinyLib.Internal
{
  /// <summary>A pack.json syntax error, with the line and column.</summary>
  internal sealed class JsonSyntaxException : FormatException
  {
    public JsonSyntaxException(string message) : base(message) { }
  }

  /// <summary>
  /// A small JSON reader for pack.json. TinyLib doesn't use Newtonsoft.Json: the game ships a stripped
  /// copy that wins over MelonLoader's, and in it JObject/JArray can't even load (Unity removed their
  /// ICustomTypeDescriptor/IBindingList methods, so Mono fails with "VTable setup of type JObject failed").
  ///
  /// Gives: objects as Dictionary&lt;string, object&gt; (keys exact, in file order; a repeated key keeps the
  /// last value), arrays as List&lt;object&gt;, numbers as double, strings, bools and null.
  /// Also allows // and /* */ comments and trailing commas.
  /// </summary>
  internal static class Json
  {
    /// <summary>A JSON string literal for <paramref name="s"/>.</summary>
    public static string Quote(string s)
    {
      var sb = new StringBuilder("\"");
      foreach (char c in s ?? "")
      {
        if (c == '"' || c == '\\') sb.Append('\\').Append(c);
        else if (c < ' ') sb.Append($"\\u{(int)c:x4}");
        else sb.Append(c);
      }
      return sb.Append('"').ToString();
    }

    public static object Parse(string text)
    {
      var p = new Parser(text ?? "");
      object value = p.ReadValue();
      p.SkipSpace();
      if (!p.AtEnd) throw p.Error("unexpected text after the end");
      return value;
    }

    // ---------- reading values, with errors that say what was there instead ----------

    public static string Describe(object v) =>
      v == null ? "null" : v is string ? "text" : v is double ? "a number" : v is bool ? "true/false"
      : v is List<object> ? "a list [...]" : v is Dictionary<string, object> ? "an object {...}" : v.GetType().Name;

    /// <summary>Text, or a number/bool written as text. Null stays null.</summary>
    public static string AsString(object v)
    {
      if (v == null || v is string) return (string)v;
      if (v is double d) return d.ToString("R", CultureInfo.InvariantCulture);
      if (v is bool b) return b ? "true" : "false";
      throw new ArgumentException($"expected text, got {Describe(v)}.");
    }

    public static double AsDouble(object v)
    {
      if (v is double d) return d;
      if (v is string s && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) return d;
      throw new ArgumentException($"expected a number, got {Describe(v)}.");
    }

    public static int AsInt(object v)
    {
      double d = AsDouble(v);
      if (d != Math.Floor(d) || d < int.MinValue || d > int.MaxValue) throw new ArgumentException($"expected a whole number, got {AsString(v)}.");
      return (int)d;
    }

    public static bool AsBool(object v)
    {
      if (v is bool b) return b;
      if (v is string s && bool.TryParse(s, out b)) return b;
      throw new ArgumentException($"expected true or false, got {Describe(v)}.");
    }

    /// <summary>The value of <paramref name="key"/> (that exact key first, then in any case), or null when it's missing.</summary>
    public static object Get(Dictionary<string, object> obj, string key)
    {
      if (obj == null) return null;
      if (obj.TryGetValue(key, out object v)) return v;
      foreach (var p in obj)
        if (p.Key.Equals(key, StringComparison.OrdinalIgnoreCase)) return p.Value;
      return null;
    }

    // ---------- the parser ----------

    private sealed class Parser
    {
      private readonly string _s;
      private int _i;

      public Parser(string s) { _s = s; }

      public bool AtEnd => _i >= _s.Length;

      public object ReadValue()
      {
        SkipSpace();
        if (AtEnd) throw Error("unexpected end of the file");
        char c = _s[_i];
        switch (c)
        {
          case '{': return ReadObject();
          case '[': return ReadArray();
          case '"': return ReadString();
          case 't': Word("true"); return true;
          case 'f': Word("false"); return false;
          case 'n': Word("null"); return null;
        }
        if (c == '-' || (c >= '0' && c <= '9')) return ReadNumber();
        throw Error($"unexpected '{c}'");
      }

      private Dictionary<string, object> ReadObject()
      {
        var obj = new Dictionary<string, object>();
        _i++; // {
        while (true)
        {
          SkipSpace();
          if (Peek() == '}') { _i++; return obj; }
          if (Peek() != '"') throw Error("expected a \"key\" or }");
          string key = ReadString();
          SkipSpace();
          if (Peek() != ':') throw Error($"expected : after \"{key}\"");
          _i++;
          obj[key] = ReadValue();
          SkipSpace();
          char c = Peek();
          if (c == ',') { _i++; continue; } // a trailing comma is fine: the loop then finds }
          if (c == '}') { _i++; return obj; }
          throw Error($"expected , or }} after the value of \"{key}\"");
        }
      }

      private List<object> ReadArray()
      {
        var list = new List<object>();
        _i++; // [
        while (true)
        {
          SkipSpace();
          if (Peek() == ']') { _i++; return list; }
          list.Add(ReadValue());
          SkipSpace();
          char c = Peek();
          if (c == ',') { _i++; continue; }
          if (c == ']') { _i++; return list; }
          throw Error("expected , or ] in a list");
        }
      }

      private string ReadString()
      {
        int start = _i++;
        var sb = new StringBuilder();
        while (true)
        {
          if (AtEnd) { _i = start; throw Error("text that never ends (missing \")"); }
          char c = _s[_i++];
          if (c == '"') return sb.ToString();
          if (c == '\n') { _i = start; throw Error("text that never ends (missing \" before the end of the line)"); }
          if (c != '\\') { sb.Append(c); continue; }
          if (AtEnd) break;
          char e = _s[_i++];
          switch (e)
          {
            case '"': case '\\': case '/': sb.Append(e); break;
            case 'b': sb.Append('\b'); break;
            case 'f': sb.Append('\f'); break;
            case 'n': sb.Append('\n'); break;
            case 'r': sb.Append('\r'); break;
            case 't': sb.Append('\t'); break;
            case 'u':
              if (_i + 4 > _s.Length || !int.TryParse(_s.Substring(_i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int code))
                throw Error("\\u needs four hex digits");
              sb.Append((char)code);
              _i += 4;
              break;
            default: _i -= 2; throw Error($"unknown escape \\{e} (write \\\\ for a backslash)");
          }
        }
        _i = start;
        throw Error("text that never ends (missing \")");
      }

      private double ReadNumber()
      {
        int start = _i;
        while (!AtEnd && "+-0123456789.eE".IndexOf(_s[_i]) >= 0) _i++;
        string text = _s.Substring(start, _i - start);
        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double d)) { _i = start; throw Error($"'{text}' isn't a number"); }
        return d;
      }

      private void Word(string word)
      {
        if (string.CompareOrdinal(_s, _i, word, 0, word.Length) != 0) throw Error($"unexpected '{_s[_i]}' (text needs \"quotes\")");
        _i += word.Length;
      }

      private char Peek() => AtEnd ? '\0' : _s[_i];

      /// <summary>Skips whitespace, // line comments and /* block comments */.</summary>
      public void SkipSpace()
      {
        while (!AtEnd)
        {
          char c = _s[_i];
          if (char.IsWhiteSpace(c) || c == '﻿') { _i++; continue; }
          if (c == '/' && _i + 1 < _s.Length && _s[_i + 1] == '/')
          {
            while (!AtEnd && _s[_i] != '\n') _i++;
            continue;
          }
          if (c == '/' && _i + 1 < _s.Length && _s[_i + 1] == '*')
          {
            int end = _s.IndexOf("*/", _i + 2, StringComparison.Ordinal);
            if (end < 0) throw Error("a /* comment that never ends");
            _i = end + 2;
            continue;
          }
          return;
        }
      }

      public JsonSyntaxException Error(string what)
      {
        int line = 1, col = 1;
        for (int k = 0; k < _i && k < _s.Length; k++)
        {
          if (_s[k] == '\n') { line++; col = 1; }
          else col++;
        }
        return new JsonSyntaxException($"{what} at line {line}, column {col}.");
      }
    }
  }
}
