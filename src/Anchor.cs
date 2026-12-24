namespace Gklets;

/// <summary>A rectangle in physical pixels, y pointing down.</summary>
internal readonly record struct PixelRect(int X, int Y, int Width, int Height)
{
    public int Right => X + Width;
    public int Bottom => Y + Height;
    public bool Contains(int x, int y) => x >= X && x < Right && y >= Y && y < Bottom;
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

    public string Name => Names[Row * 3 + Column];

    /// <summary>The anchor of the screen third that contains the center of the rectangle.</summary>
    public static AnchorPoint Nearest(PixelRect rect, PixelRect work)
    {
        return new AnchorPoint(Third(rect.X + rect.Width / 2.0 - work.X, work.Width),
            Third(rect.Y + rect.Height / 2.0 - work.Y, work.Height));

        static int Third(double center, int length) => center < length / 3.0 ? 0 : center > length * 2 / 3.0 ? 2 : 1;
    }

    /// <summary>The opposite of Place: x and y for a rectangle, in whole units.</summary>
    public (double X, double Y) Offsets(PixelRect rect, double scale, PixelRect work)
    {
        return (Offset(Column, rect.X, rect.Width, work.X, work.Width, scale),
            Offset(Row, rect.Y, rect.Height, work.Y, work.Height, scale));

        static double Offset(int third, int position, int size, int start, int length, double scale) => Math.Round((double)(third switch
        {
            0 => position - start,
            1 => position - start - (length - size) / 2, // whole pixels, as in Along
            _ => start + length - size - position,
        }) / scale) + 0.0; // + 0.0 turns -0 into 0
    }

    private static int Along(int third, double distance, int size, int start, int length)
    {
        var position = third switch
        {
            0 => start + distance,
            1 => start + (length - size) / 2 + distance,
            _ => start + length - size - distance,
        };
        return Math.Clamp((int)Math.Round(position), start, start + length - size);
    }
}
