using System.Text.RegularExpressions;

namespace Gklets;

/// <summary>Colors are 0xRRGGBB; null = the color from the config.</summary>
internal readonly record struct TextStyle(
    int? Fore = null, int? Back = null, bool Bold = false, bool Dim = false, bool Italic = false, bool Underline = false, bool Inverse = false);

internal readonly record struct TextRun(string Text, TextStyle Style);

/// <summary>Understands the ANSI codes for colors and text styles; all other terminal codes are removed.</summary>
internal static partial class AnsiText
{
    [GeneratedRegex(@"\x1B\[[0-9;?]*[A-Za-ln-z]|\x1B[()][A-Za-z0-9]|\x1B[=>]")]
    private static partial Regex OtherCodes();

    [GeneratedRegex(@"\x1B\[([0-9;]*)m")]
    private static partial Regex StyleCodes();

    // the 16 standard colors, tuned for a dark background; the same as on the Mac
    private static readonly int[] Palette =
    [
        0x3A3A3A, 0xFF5F57, 0x28C840, 0xFEBC2E, 0x4AA8FF, 0xC678DD, 0x56D4DD, 0xDDDDDD,
        0x808080, 0xFF7B72, 0x5EF2B5, 0xFFE066, 0x79C0FF, 0xD2A8FF, 0x7EE7F0, 0xFFFFFF,
    ];

    /// <summary>Removes codes other than colors, spaces at line ends and empty lines around the text.</summary>
    public static string Clean(string output)
    {
        var lines = OtherCodes().Replace(output, "").Split('\n').Select(l => l.TrimEnd());
        return string.Join('\n', lines).Trim('\n');
    }

    /// <summary>The lines of a text, each split into parts of the same style.</summary>
    public static List<List<TextRun>> Parse(string text)
    {
        var lines = new List<List<TextRun>> { new() };
        var style = new TextStyle();
        var position = 0;
        foreach (Match code in StyleCodes().Matches(text))
        {
            Add(text[position..code.Index]);
            style = Apply(style, code.Groups[1].Value);
            position = code.Index + code.Length;
        }
        Add(text[position..]);
        return lines;

        void Add(string part)
        {
            var pieces = part.Split('\n');
            for (var i = 0; i < pieces.Length; i++)
            {
                if (i > 0) lines.Add([]);
                if (pieces[i].Length > 0) lines[^1].Add(new TextRun(pieces[i], style));
            }
        }
    }

    private static TextStyle Apply(TextStyle s, string codes)
    {
        var c = codes.Split(';').Select(p => int.TryParse(p, out var n) ? n : 0).ToArray();
        for (var i = 0; i < c.Length; i++)
        {
            s = c[i] switch
            {
                0 => new TextStyle(),
                1 => s with { Bold = true },
                2 => s with { Dim = true },
                3 => s with { Italic = true },
                4 => s with { Underline = true },
                7 => s with { Inverse = true },
                22 => s with { Bold = false, Dim = false },
                23 => s with { Italic = false },
                24 => s with { Underline = false },
                27 => s with { Inverse = false },
                >= 30 and <= 37 => s with { Fore = Palette[c[i] - 30] },
                >= 90 and <= 97 => s with { Fore = Palette[c[i] - 90 + 8] },
                >= 40 and <= 47 => s with { Back = Palette[c[i] - 40] },
                >= 100 and <= 107 => s with { Back = Palette[c[i] - 100 + 8] },
                38 => s with { Fore = Extended(ref i) },
                48 => s with { Back = Extended(ref i) },
                39 => s with { Fore = null },
                49 => s with { Back = null },
                _ => s,
            };
        }
        return s;

        // 38;5;N = one of 256 colors, 38;2;R;G;B = any color
        int? Extended(ref int i)
        {
            if (i + 2 < c.Length && c[i + 1] == 5) { i += 2; return Indexed(c[i]); }
            if (i + 4 < c.Length && c[i + 1] == 2) { i += 4; return (c[i - 2] & 255) << 16 | (c[i - 1] & 255) << 8 | c[i] & 255; }
            return null;
        }
    }

    private static int? Indexed(int n)
    {
        if (n is < 0 or > 255) return null;
        if (n < 16) return Palette[n];
        if (n >= 232) return (8 + 10 * (n - 232)) * 0x010101;
        n -= 16;
        return Level(n / 36) << 16 | Level(n / 6 % 6) << 8 | Level(n % 6);

        static int Level(int step) => step == 0 ? 0 : 55 + 40 * step;
    }
}
