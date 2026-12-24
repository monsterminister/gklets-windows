using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Gklets;

/// <summary>
/// Changes single values in config.json *as text*, so that comments, formatting and the order of the
/// keys stay as the user wrote them. Only the structure needed to find "gklets"[i].key is parsed.
/// </summary>
internal sealed class ConfigPatcher(string text)
{
    private readonly record struct Member(string Key, int KeyStart, int ValueStart, int ValueEnd);

    public string Text { get; private set; } = text;

    /// <summary>
    /// Sets a value of the Gklet at this position in the list to a JSON literal; adds the key if it is
    /// missing. Returns false if the file could not be understood; then nothing is changed.
    /// </summary>
    public bool Set(int index, string key, string json)
    {
        if (Members(SkipTrivia(0)) is not { } top) return false;
        var list = top.Items.FindLastIndex(m => m.Key == "gklets");
        if (list < 0 || Elements(top.Items[list].ValueStart) is not { } elements || index >= elements.Count) return false;
        if (Members(elements[index]) is not { } gklet) return false;

        var at = gklet.Items.FindLastIndex(m => m.Key == key); // if a key is there twice, the last one counts
        if (at >= 0)
        {
            var m = gklet.Items[at];
            Text = Text[..m.ValueStart] + json + Text[m.ValueEnd..];
            return true;
        }

        var entry = $"\"{key}\": {json}";
        if (gklet.Items.Count == 0) { Text = Text.Insert(elements[index] + 1, $" {entry} "); return true; }

        // on a line of its own, if the other keys are written that way
        var last = gklet.Items[^1];
        var separator = Indentation(last.KeyStart) is { } indent
            ? (Text.Contains("\r\n") ? "\r\n" : "\n") + indent : " ";
        var next = SkipTrivia(last.ValueEnd);
        Text = next < Text.Length && Text[next] == ','
            ? Text.Insert(next + 1, separator + entry + ",") // keeps the trailing comma
            : Text.Insert(last.ValueEnd, "," + separator + entry);
        return true;
    }

    /// <summary>
    /// Adds a Gklet, given as text from "{" to "}", at the end of the list; optionally with a comment
    /// above it. The lines are indented like the existing entries. Returns false like Set.
    /// </summary>
    public bool Append(string gklet, string? comment = null)
    {
        if (Members(SkipTrivia(0)) is not { } top) return false;
        var list = top.Items.FindLastIndex(m => m.Key == "gklets");
        if (list < 0 || Elements(top.Items[list].ValueStart) is not { } elements) return false;

        var newLine = Text.Contains("\r\n") ? "\r\n" : "\n";
        var indent = newLine + (elements.Count > 0 ? Indentation(elements[0]) ?? "    " : "    ");
        var lines = gklet.Split('\n').Select(l => l.TrimEnd('\r'));
        var entry = indent + string.Join(indent, comment == null ? lines : lines.Prepend("// " + comment));

        if (elements.Count == 0) { Text = Text.Insert(top.Items[list].ValueStart + 1, entry + newLine + "  "); return true; }
        if (ValueEnd(elements[^1]) is not { } end) return false;
        var next = SkipTrivia(end);
        Text = next < Text.Length && Text[next] == ','
            ? Text.Insert(next + 1, entry + ",") // keeps the trailing comma
            : Text.Insert(end, "," + entry);
        return true;
    }

    public static string Number(double value) => value.ToString("0.####", CultureInfo.InvariantCulture);
    private static readonly JsonSerializerOptions Readable = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }; // ' stays '
    public static string String(string value) => JsonSerializer.Serialize(value, Readable);
    public static string Bool(bool value) => value ? "true" : "false";

    // ── Structure ──

    private (List<Member> Items, int Close)? Members(int start)
    {
        if (start >= Text.Length || Text[start] != '{') return null;
        var items = new List<Member>();
        var i = SkipTrivia(start + 1);
        while (i < Text.Length)
        {
            if (Text[i] == '}') return (items, i);
            if (Text[i] != '"' || StringEnd(i) is not { } keyEnd) return null;
            var keyStart = i;
            i = SkipTrivia(keyEnd);
            if (i >= Text.Length || Text[i] != ':') return null;
            var valueStart = SkipTrivia(i + 1);
            if (ValueEnd(valueStart) is not { } valueEnd) return null;
            items.Add(new Member(Text[(keyStart + 1)..(keyEnd - 1)], keyStart, valueStart, valueEnd));
            i = SkipTrivia(valueEnd);
            if (i < Text.Length && Text[i] == ',') i = SkipTrivia(i + 1);
        }
        return null;
    }

    private List<int>? Elements(int start)
    {
        if (start >= Text.Length || Text[start] != '[') return null;
        var items = new List<int>();
        var i = SkipTrivia(start + 1);
        while (i < Text.Length)
        {
            if (Text[i] == ']') return items;
            if (ValueEnd(i) is not { } end) return null;
            items.Add(i);
            i = SkipTrivia(end);
            if (i < Text.Length && Text[i] == ',') i = SkipTrivia(i + 1);
        }
        return null;
    }

    // ── Scanning ──

    /// <summary>Skips spaces, line breaks and comments.</summary>
    private int SkipTrivia(int i)
    {
        while (i < Text.Length)
        {
            if (char.IsWhiteSpace(Text[i]) || Text[i] == '\uFEFF') i++;
            else if (At(i, "//")) { while (i < Text.Length && Text[i] is not ('\n' or '\r')) i++; }
            else if (At(i, "/*")) { var end = Text.IndexOf("*/", i + 2, StringComparison.Ordinal); i = end < 0 ? Text.Length : end + 2; }
            else break;
        }
        return i;
    }

    private bool At(int i, string s) => string.CompareOrdinal(Text, i, s, 0, s.Length) == 0;

    /// <summary>End (exclusive) of the value starting at i.</summary>
    private int? ValueEnd(int i)
    {
        if (i >= Text.Length) return null;
        if (Text[i] == '"') return StringEnd(i);
        if (Text[i] is '{' or '[')
        {
            var depth = 0;
            while (i < Text.Length)
            {
                var c = Text[i];
                if (c == '"') { if (StringEnd(i) is not { } end) return null; i = end; continue; }
                if (At(i, "//") || At(i, "/*")) { i = SkipTrivia(i); continue; }
                if (c is '{' or '[') depth++;
                if (c is '}' or ']' && --depth == 0) return i + 1;
                i++;
            }
            return null;
        }
        var start = i;
        while (i < Text.Length && !char.IsWhiteSpace(Text[i]) && Text[i] is not (',' or '}' or ']' or '/')) i++;
        return i > start ? i : null;
    }

    private int? StringEnd(int start)
    {
        for (var i = start + 1; i < Text.Length; i++)
        {
            if (Text[i] == '\\') i++;
            else if (Text[i] == '"') return i + 1;
        }
        return null;
    }

    /// <summary>The spaces before a key, or null if something else stands before it in the same line.</summary>
    private string? Indentation(int position)
    {
        var i = position;
        while (i > 0 && Text[i - 1] is (' ' or '\t')) i--;
        return i == 0 || Text[i - 1] == '\n' ? Text[i..position] : null;
    }
}
