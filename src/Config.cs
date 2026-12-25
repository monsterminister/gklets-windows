using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Gklets;

/// <summary>One widget. Same field names and meaning as in the Mac version.</summary>
internal sealed record GkletConfig
{
    public string? Name { get; init; }
    public bool Enabled { get; init; } = true;
    public string? Type { get; init; }               // "shell" (default) or "image"
    public string? Command { get; init; }
    public string? Path { get; init; }               // picture file or web address, for type "image"
    public double Interval { get; init; } = 10;      // seconds, 0 = run once
    public double Timeout { get; init; } = 10;       // seconds
    public string? Anchor { get; init; }             // see Anchor.cs, default topLeft
    public required double X { get; init; }          // distance from the anchored edge
    public required double Y { get; init; }
    public required double Width { get; init; }
    public required double Height { get; init; }
    public bool AutoSize { get; init; }              // the size follows the output
    public int Screen { get; init; }                 // 0 = main display
    public string? Font { get; init; }               // "mono" (default), "system" or a font name
    public double FontSize { get; init; } = 13;
    public string? FontWeight { get; init; }
    public string? Color { get; init; }
    public string? Background { get; init; }
    public string? Align { get; init; }              // left, center, right
    public bool Shadow { get; init; }
    public double CornerRadius { get; init; }
    public double Padding { get; init; }
    public IReadOnlyList<LineStyle>? LineStyles { get; init; }

    [JsonIgnore] public bool IsImage => string.Equals(Type, "image", StringComparison.OrdinalIgnoreCase);
    [JsonIgnore] public bool FitsOutput => AutoSize && !IsImage;
}

/// <summary>Look of one output line; missing values come from the Gklet. The last style repeats.</summary>
internal sealed record LineStyle
{
    public string? Font { get; init; }
    public double? FontSize { get; init; }
    public string? FontWeight { get; init; }
    public string? Color { get; init; }
    public double SpaceBefore { get; init; }
}

internal sealed record AppConfig
{
    public string? Shell { get; init; }
    public string PeekHotkey { get; init; } = "ctrl+alt+win+space"; // "" = none
    public double PeekSeconds { get; init; } = 2;
    public string? PeekColor { get; init; }                         // laid over the windows, #RRGGBBAA
    public bool CheckForUpdates { get; init; } = true;
    public required IReadOnlyList<GkletConfig> Gklets { get; init; }

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        ReadCommentHandling = JsonCommentHandling.Skip, // comments and trailing commas are welcome
        AllowTrailingCommas = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault,
    };

    /// <summary>Reads the text of a config.json. Throws ConfigException with a readable message.</summary>
    public static AppConfig Parse(string json)
    {
        AppConfig config;
        try
        {
            config = JsonSerializer.Deserialize<AppConfig>(json, Options)
                ?? throw new ConfigException("The file contains no configuration.");
        }
        catch (JsonException e)
        {
            var where = e.LineNumber is { } line ? $"Line {line + 1}" : "config.json";
            if (e.Path is { Length: > 1 } path) where += $" ({path[1..].TrimStart('.')})";
            var what = e.Message;
            var cut = what.IndexOf(" Path: ", StringComparison.Ordinal);
            if (cut > 0) what = what[..cut];
            throw new ConfigException($"{where}: {what}");
        }

        if (config.Gklets == null) throw new ConfigException("\"gklets\" is empty.");
        if (config.PeekSeconds <= 0) throw new ConfigException("peekSeconds must be greater than 0.");
        for (var i = 0; i < config.Gklets.Count; i++)
        {
            var g = config.Gklets[i] ?? throw new ConfigException($"Gklet {i + 1} is empty.");
            var name = g.Name ?? $"Gklet {i + 1}";
            if (g.Type != null && !g.IsImage && !string.Equals(g.Type, "shell", StringComparison.OrdinalIgnoreCase))
                throw new ConfigException($"{name}: unknown type \"{g.Type}\". Possible: shell, image.");
            if (g.Anchor != null && !AnchorPoint.TryParse(g.Anchor, out _))
                throw new ConfigException($"{name}: unknown anchor \"{g.Anchor}\". Possible: {string.Join(", ", AnchorPoint.Names)}.");
            if (g.Width <= 0 || g.Height <= 0) throw new ConfigException($"{name}: width and height must be greater than 0.");
            if (g.FontSize <= 0 || (g.LineStyles?.Any(s => s is { FontSize: <= 0 }) ?? false))
                throw new ConfigException($"{name}: fontSize must be greater than 0.");
            if (g.Interval < 0 || g.Timeout <= 0) throw new ConfigException($"{name}: interval must not be negative, timeout must be greater than 0.");
            if (g.Padding < 0 || g.CornerRadius < 0) throw new ConfigException($"{name}: padding and cornerRadius must not be negative.");
        }
        return config;
    }

    /// <summary>Reads a single Gklet, for the templates.</summary>
    public static GkletConfig ParseGklet(string json) => JsonSerializer.Deserialize<GkletConfig>(json, Options)!;

    /// <summary>Identifies a Gklet with all its settings, to find the ones that changed.</summary>
    public static string Key(GkletConfig config) => JsonSerializer.Serialize(config, Options);
}

internal sealed class ConfigException(string message) : Exception(message);

internal static class ColorCode
{
    /// <summary>"#RRGGBB" or "#RRGGBBAA"; anything else gives the fallback.</summary>
    public static (byte R, byte G, byte B, byte A) Parse(string? hex, (byte, byte, byte, byte) fallback)
    {
        var s = hex?.Trim().TrimStart('#') ?? "";
        if (s.Length is not (6 or 8) || !uint.TryParse(s, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var v))
            return fallback;
        if (s.Length == 6) v = v << 8 | 0xFF;
        return ((byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v);
    }
}
