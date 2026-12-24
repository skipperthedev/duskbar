// Duskbar. Copyright (c) 2026 Tristan Liebenberg. Free to use, change and share, not to sell. See LICENSE.md.
using System.Globalization;
using System.Text;

namespace Duskbar.Core;

/// <summary>
/// A small JSON reader and writer. .NET Framework's own ones take longer to load than the rest of Duskbar does to start.
/// Objects become Dictionary&lt;string, object?&gt;, arrays List&lt;object?&gt;, numbers double.
/// </summary>
public static class Json
{
    public static object? Parse(string text)
    {
        var at = 0;
        var value = Read(text, ref at, 0);
        Skip(text, ref at);
        if (at != text.Length) throw Bad(at);
        return value;
    }

    private static FormatException Bad(int at) => new($"This isn't valid JSON (character {at}).");

    private static void Skip(string s, ref int i) { while (i < s.Length && (char.IsWhiteSpace(s[i]) || s[i] == '\uFEFF')) i++; }

    private static object? Read(string s, ref int i, int depth)
    {
        Skip(s, ref i);
        if (i >= s.Length || depth > 64) throw Bad(i);
        switch (s[i])
        {
            case '{':
                var map = new Dictionary<string, object?>();
                for (i++; ;)
                {
                    Skip(s, ref i);
                    if (i < s.Length && s[i] == '}' && map.Count == 0) { i++; return map; }
                    var key = Text(s, ref i);
                    Skip(s, ref i);
                    if (i >= s.Length || s[i++] != ':') throw Bad(i);
                    map[key] = Read(s, ref i, depth + 1);
                    if (End(s, ref i, '}')) return map;
                }
            case '[':
                var list = new List<object?>();
                for (i++; ;)
                {
                    Skip(s, ref i);
                    if (i < s.Length && s[i] == ']' && list.Count == 0) { i++; return list; }
                    list.Add(Read(s, ref i, depth + 1));
                    if (End(s, ref i, ']')) return list;
                }
            case '"': return Text(s, ref i);
            default:
                var start = i;
                while (i < s.Length && ",]} \t\r\n".IndexOf(s[i]) < 0) i++;
                var word = s.Substring(start, i - start);
                if (word == "true") return true;
                if (word == "false") return false;
                if (word == "null") return null;
                return double.TryParse(word, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ? n : throw Bad(start);
        }
    }

    private static bool End(string s, ref int i, char close)
    {
        Skip(s, ref i);
        if (i >= s.Length) throw Bad(i);
        var c = s[i++];
        return c == close || (c == ',' ? false : throw Bad(i));
    }

    private static string Text(string s, ref int i)
    {
        if (i >= s.Length || s[i] != '"') throw Bad(i);
        var start = ++i;
        while (i < s.Length && s[i] != '"' && s[i] != '\\') i++;
        if (i < s.Length && s[i] == '"') return s.Substring(start, i++ - start); // nothing escaped, which is nearly always
        var b = new StringBuilder(s, start, i - start, 256);
        for (; i < s.Length; i++)
        {
            if (s[i] == '"') { i++; return b.ToString(); }
            if (s[i] != '\\') { b.Append(s[i]); continue; }
            if (++i >= s.Length) break;
            switch (s[i])
            {
                case 'n': b.Append('\n'); break;
                case 'r': b.Append('\r'); break;
                case 't': b.Append('\t'); break;
                case 'b': b.Append('\b'); break;
                case 'f': b.Append('\f'); break;
                case 'u':
                    if (i + 4 >= s.Length || !ushort.TryParse(s.Substring(i + 1, 4), NumberStyles.HexNumber, null, out var code)) throw Bad(i);
                    b.Append((char)code); i += 4; break;
                default: b.Append(s[i]); break;
            }
        }
        throw Bad(i);
    }

    public static string Write(object? value) { var b = new StringBuilder(); Write(b, value); return b.ToString(); }

    private static void Write(StringBuilder b, object? value)
    {
        switch (value)
        {
            case null: b.Append("null"); break;
            case bool v: b.Append(v ? "true" : "false"); break;
            case string v: Quote(b, v); break;
            case IEnumerable<KeyValuePair<string, object?>> map:
                b.Append('{');
                var first = true;
                foreach (var pair in map) { if (!first) b.Append(','); first = false; Quote(b, pair.Key); b.Append(':'); Write(b, pair.Value); }
                b.Append('}');
                break;
            case System.Collections.IEnumerable list:
                b.Append('[');
                var start = true;
                foreach (var item in list) { if (!start) b.Append(','); start = false; Write(b, item); }
                b.Append(']');
                break;
            default: b.Append(Convert.ToString(value, CultureInfo.InvariantCulture)); break;
        }
    }

    private static void Quote(StringBuilder b, string s)
    {
        b.Append('"');
        foreach (var c in s)
        {
            if (c is '"' or '\\') b.Append('\\').Append(c);
            else if (c < ' ') b.Append("\\u").Append(((int)c).ToString("x4"));
            else b.Append(c);
        }
        b.Append('"');
    }

    public static string? Str(this Dictionary<string, object?> map, string key) => map.TryGetValue(key, out var v) ? v as string : null;
    public static bool Flag(this Dictionary<string, object?> map, string key) => map.TryGetValue(key, out var v) && v is true;
    public static IEnumerable<Dictionary<string, object?>> Maps(this Dictionary<string, object?> map, string key) =>
        map.TryGetValue(key, out var v) && v is List<object?> l ? l.OfType<Dictionary<string, object?>>() : [];
}
