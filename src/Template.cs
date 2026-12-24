namespace Gklets;

/// <summary>
/// The ready-made Gklets offered in the "New Gklet" dialog. There is no separate list to maintain:
/// the templates are the entries of Defaults/config.json, both the active and the commented-out ones.
/// Every entry starts with a line "// ── Gklet: name – description" and ends with a line holding only "}".
/// </summary>
/// <param name="Text">The entry as written in the config, from "{" to "}", without outer indentation.</param>
internal sealed record Template(string Name, string Summary, string Text, GkletConfig Config)
{
    private const string Marker = "// ── Gklet: ";

    /// <summary>What the user edits in the dialog: the command, or path or address of the picture.</summary>
    public string Source => (Config.IsImage ? Config.Path : Config.Command) ?? "";

    public string Comment => Marker[3..] + Name + " – " + Summary;

    public static List<Template> ParseAll(string config)
    {
        var result = new List<Template>();
        string[]? header = null;
        var body = new List<string>();
        foreach (var raw in config.Split('\n').Select(l => l.TrimEnd()))
        {
            var line = raw.Trim();
            if (line.StartsWith(Marker, StringComparison.Ordinal))
            {
                header = line[Marker.Length..].Split(" – ", 2);
                body.Clear();
                continue;
            }
            if (header == null) continue;

            // without the indentation of the list and, for commented-out entries, without "// "
            var s = raw.StartsWith("    ", StringComparison.Ordinal) ? raw[4..] : line;
            if (s.StartsWith("// ", StringComparison.Ordinal)) s = s[3..];
            body.Add(s);
            if (s is not ("}" or "},")) continue;

            body[^1] = "}";
            var text = string.Join('\n', body);
            result.Add(new Template(header[0], header.Length > 1 ? header[1] : "", text, AppConfig.ParseGklet(text)));
            header = null;
        }
        return result;
    }
}
