using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace Gklets;

/// <summary>Draws the output of a Gklet with its fonts and colors into a transparent bitmap.</summary>
internal static partial class TextRenderer
{
    [GeneratedRegex(@"\x1B\[[0-9;?]*[A-Za-z]|\x1B[()][A-Za-z0-9]|\x1B[=>]")]
    private static partial Regex TerminalCodes();

    /// <summary>Removes terminal codes, spaces at line ends and empty lines around the text.</summary>
    public static string Clean(string output)
    {
        var lines = TerminalCodes().Replace(output, "").Split('\n').Select(l => l.TrimEnd());
        return string.Join('\n', lines).Trim('\n');
    }

    /// <summary>Size of the corner that resizes a Gklet in edit mode.</summary>
    public const double Grip = 18;

    /// <summary>Premultiplied BGRA pixels.</summary>
    /// <param name="editName">In edit mode: the name to show in a frame around the Gklet.</param>
    public static byte[] Draw(GkletConfig config, string text, int width, int height, int dpi,
        string? editName = null, bool selected = false)
    {
        var (r, g, b, a) = ColorCode.Parse(config.Background, (0, 0, 0, 0));
        var root = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(a, r, g, b)),
            CornerRadius = new CornerRadius(config.CornerRadius),
            Padding = new Thickness(config.Padding),
            Child = Lines(config, text),
        };
        var size = new Size(width * 96.0 / dpi, height * 96.0 / dpi);
        root.Measure(size);
        root.Arrange(new Rect(size));
        var bitmap = new RenderTargetBitmap(width, height, dpi, dpi, PixelFormats.Pbgra32);
        bitmap.Render(root);
        if (editName != null) bitmap.Render(EditFrame(size, editName, selected));
        var pixels = new byte[width * height * 4];
        bitmap.CopyPixels(pixels, width * 4, 0);
        return pixels;
    }

    private static DrawingVisual EditFrame(Size size, string name, bool selected)
    {
        var color = selected ? Color.FromRgb(0xFF, 0x9F, 0x0A) : Color.FromRgb(0xFF, 0xD6, 0x0A);
        var brush = new SolidColorBrush(color);
        var tint = new SolidColorBrush(Color.FromArgb(selected ? (byte)56 : (byte)30, color.R, color.G, color.B));
        var pen = new Pen(brush, selected ? 3 : 2);
        if (!selected) pen.DashStyle = new DashStyle([3, 2], 0);

        var visual = new DrawingVisual();
        using var dc = visual.RenderOpen();
        dc.DrawRectangle(tint, pen, new Rect(1.5, 1.5, Math.Max(0, size.Width - 3), Math.Max(0, size.Height - 3)));
        for (var i = 1; i <= 3; i++)
            dc.DrawLine(new Pen(brush, 1.5), new Point(size.Width - i * 5, size.Height - 2), new Point(size.Width - 2, size.Height - i * 5));
        var label = new FormattedText(name, System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), 11, Brushes.Black, 1)
        { MaxTextWidth = Math.Max(1, size.Width - 14), MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis };
        dc.DrawRectangle(brush, null, new Rect(3, 3, label.Width + 8, label.Height));
        dc.DrawText(label, new Point(7, 3));
        return visual;
    }

    private static StackPanel Lines(GkletConfig config, string text)
    {
        var panel = new StackPanel();
        if (config.Shadow)
            panel.Effect = new DropShadowEffect { BlurRadius = 4, ShadowDepth = 1, Direction = 270, Opacity = 0.7 };

        var align = config.Align?.ToLowerInvariant() switch
        {
            "center" => TextAlignment.Center,
            "right" => TextAlignment.Right,
            _ => TextAlignment.Left,
        };
        var index = 0;
        foreach (var line in text.Split('\n'))
        {
            var style = config.LineStyles is { Count: > 0 } styles ? styles[Math.Min(index, styles.Count - 1)] : null;
            var (r, g, b, a) = ColorCode.Parse(style?.Color, ColorCode.Parse(config.Color, (255, 255, 255, 255)));
            panel.Children.Add(new TextBlock
            {
                Text = line.Length > 0 ? line : " ", // an empty line keeps its height
                FontFamily = Family(style?.Font ?? config.Font),
                FontSize = style?.FontSize ?? config.FontSize,
                FontWeight = Weight(style?.FontWeight ?? config.FontWeight),
                Foreground = new SolidColorBrush(Color.FromArgb(a, r, g, b)),
                TextAlignment = align,
                Margin = new Thickness(0, style?.SpaceBefore ?? 0, 0, 0),
            });
            index++;
        }
        return panel;
    }

    private static FontFamily Family(string? name) => (name ?? "mono").ToLowerInvariant() switch
    {
        "mono" or "monospace" => new FontFamily("Cascadia Mono, Consolas"),
        "system" => new FontFamily("Segoe UI Variable Display, Segoe UI"),
        _ => new FontFamily(name + ", Cascadia Mono, Consolas"),
    };

    private static FontWeight Weight(string? name) => name?.ToLowerInvariant() switch
    {
        "ultralight" => FontWeights.ExtraLight,
        "thin" => FontWeights.Thin,
        "light" => FontWeights.Light,
        "medium" => FontWeights.Medium,
        "semibold" => FontWeights.SemiBold,
        "bold" => FontWeights.Bold,
        "heavy" => FontWeights.ExtraBold,
        "black" => FontWeights.Black,
        _ => FontWeights.Normal,
    };
}
