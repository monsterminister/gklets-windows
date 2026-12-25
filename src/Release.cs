using System.Text.Json;

namespace Gklets;

/// <summary>A published version, as the GitHub API describes it.</summary>
internal sealed record Release(string Version, string Page)
{
    public const string Latest = "https://api.github.com/repos/monsterminister/gklets-windows/releases/latest";
    private const string Repository = "https://github.com/monsterminister/gklets-windows/";

    /// <summary>Reads the answer of the API; null if it is not a release.</summary>
    public static Release? Parse(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || Text(root, "tag_name") is not { } tag) return null;
            var version = tag.TrimStart('v', 'V');
            if (version.Length == 0 || !char.IsAsciiDigit(version[0])) return null;
            // the page is opened in the browser, so never anything but our own repository
            var page = Text(root, "html_url") is { } url && url.StartsWith(Repository, StringComparison.Ordinal)
                ? url : Repository + "releases/latest";
            return new Release(version, page);
        }
        catch (JsonException) { return null; }
    }

    private static string? Text(JsonElement e, string name) =>
        e.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    /// <summary>Compares dotted version numbers: 1.0.1 > 1.0, 1.10 > 1.9.</summary>
    public static bool IsNewer(string a, string b)
    {
        static int[] Numbers(string v) => [.. v.Split('.').Select(p => int.TryParse(p, out var n) ? n : 0)];
        var (x, y) = (Numbers(a), Numbers(b));
        for (var i = 0; i < Math.Max(x.Length, y.Length); i++)
        {
            var (l, r) = (i < x.Length ? x[i] : 0, i < y.Length ? y[i] : 0);
            if (l != r) return l > r;
        }
        return false;
    }
}
