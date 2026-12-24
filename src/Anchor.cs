namespace Gklets;

/// <summary>A rectangle in physical pixels, y pointing down.</summary>
internal readonly record struct PixelRect(int X, int Y, int Width, int Height)
{
    public int Right => X + Width;
    public int Bottom => Y + Height;
}

/// <summary>
/// Nine anchor points on the screen. x/y in the config are distances from the matching edges (in the
/// middle: the offset from the center, positive = right/down), measured in the work area without the
/// taskbar. This keeps a Gklet in its corner on every screen size.
/// </summary>
internal readonly record struct AnchorPoint(int Column, int Row)
{
    public static readonly string[] Names =
        ["topLeft", "top", "topRight", "left", "center", "right", "bottomLeft", "bottom", "bottomRight"];

    public static bool TryParse(string? name, out AnchorPoint anchor)
    {
        var i = name == null ? 0 : Array.IndexOf(Names, name);
        anchor = new AnchorPoint(Math.Max(i, 0) % 3, Math.Max(i, 0) / 3);
        return i >= 0;
    }

    /// <summary>Position in pixels; x, y, width and height are in units of 1/96 inch, scale is DPI / 96.</summary>
    public PixelRect Place(double x, double y, double width, double height, double scale, PixelRect work)
    {
        // never larger than the screen, never outside of it
        int w = Math.Clamp((int)Math.Round(width * scale), 1, Math.Max(1, work.Width));
        int h = Math.Clamp((int)Math.Round(height * scale), 1, Math.Max(1, work.Height));
        return new PixelRect(
            Along(Column, x * scale, w, work.X, work.Width),
            Along(Row, y * scale, h, work.Y, work.Height), w, h);
    }

    private static int Along(int third, double distance, int size, int start, int length)
    {
        var position = third switch
        {
            0 => start + distance,
            1 => start + (length - size) / 2.0 + distance,
            _ => start + length - size - distance,
        };
        return Math.Clamp((int)Math.Round(position), start, start + length - size);
    }
}
