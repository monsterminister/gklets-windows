using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace Gklets;

/// <summary>Draws the output of a Gklet with its fonts and colors into a transparent bitmap.</summary>
internal static class TextRenderer
{
    /// <summary>Size of the corner that resizes a Gklet in edit mode.</summary>
    public const double Grip = 18;

    /// <summary>Premultiplied BGRA pixels.</summary>
    /// <param name="picture">Shown instead of the text, for Gklets of type "image".</param>
    /// <param name="editName">In edit mode: the name to show in a frame around the Gklet.</param>
    public static byte[] Draw(GkletConfig config, string text, Picture? picture, int width, int height, int dpi,
        string? editName = null, bool selected = false)
    {
        var size = new Size(width * 96.0 / dpi, height * 96.0 / dpi);
        var element = Element(config, text, picture);
        if (picture != null) RoundCorners(element, config, size);
        var root = new Grid { Children = { element } }; // the clip of the outermost element would be ignored
        root.Measure(size);
        root.Arrange(new Rect(size));
        var bitmap = new RenderTargetBitmap(width, height, dpi, dpi, PixelFormats.Pbgra32);
        bitmap.Render(root);
        if (editName != null) bitmap.Render(EditFrame(size, editName, selected, resizable: !config.FitsOutput));
        var pixels = new byte[width * height * 4];
        bitmap.CopyPixels(pixels, width * 4, 0);
        return pixels;
    }

    /// <summary>The size a text needs, including padding.</summary>
    public static Size Measure(GkletConfig config, string text)
    {
        var root = Element(config, text, null);
        root.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return new Size(Math.Max(root.DesiredSize.Width, 30), Math.Max(root.DesiredSize.Height, 16));
    }

    /// <summary>A Gklet as WPF element; also the preview in the "New Gklet" dialog.</summary>
    public static Border Element(GkletConfig config, string text, Picture? picture)
    {
        var (r, g, b, a) = ColorCode.Parse(config.Background, (0, 0, 0, 0));
        return new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(a, r, g, b)),
            CornerRadius = new CornerRadius(config.CornerRadius),
            Padding = new Thickness(config.Padding),
            Child = picture == null ? Lines(config, text) : ImageOf(config, picture),
        };
    }

    /// <summary>Rounded corners also clip pictures.</summary>
    public static void RoundCorners(Border element, GkletConfig config, Size size) =>
        element.Clip = new RectangleGeometry(new Rect(size), config.CornerRadius, config.CornerRadius);

    private static Image ImageOf(GkletConfig config, Picture picture)
    {
        var image = new Image
        {
            Source = picture.Image,
            Stretch = Stretch.Uniform,
            HorizontalAlignment = config.Align?.ToLowerInvariant() switch
            {
                "center" => HorizontalAlignment.Center,
                "right" => HorizontalAlignment.Right,
                _ => HorizontalAlignment.Left,
            },
        };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        return image;
    }

    private static DrawingVisual EditFrame(Size size, string name, bool selected, bool resizable)
    {
        var color = selected ? Color.FromRgb(0xFF, 0x9F, 0x0A) : Color.FromRgb(0xFF, 0xD6, 0x0A);
        var brush = new SolidColorBrush(color);
        var tint = new SolidColorBrush(Color.FromArgb(selected ? (byte)56 : (byte)30, color.R, color.G, color.B));
        var pen = new Pen(brush, selected ? 3 : 2);
        if (!selected) pen.DashStyle = new DashStyle([3, 2], 0);

        var visual = new DrawingVisual();
        using var dc = visual.RenderOpen();
        dc.DrawRectangle(tint, pen, new Rect(1.5, 1.5, Math.Max(0, size.Width - 3), Math.Max(0, size.Height - 3)));
        for (var i = 1; resizable && i <= 3; i++)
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
        foreach (var line in AnsiText.Parse(text))
        {
            var style = config.LineStyles is { Count: > 0 } styles ? styles[Math.Min(index, styles.Count - 1)] : null;
            var (r, g, b, a) = ColorCode.Parse(style?.Color, ColorCode.Parse(config.Color, (255, 255, 255, 255)));
            var color = Color.FromArgb(a, r, g, b);
            var block = new TextBlock
            {
                FontFamily = Family(style?.Font ?? config.Font),
                FontSize = style?.FontSize ?? config.FontSize,
                FontWeight = Weight(style?.FontWeight ?? config.FontWeight),
                Foreground = new SolidColorBrush(color),
                TextAlignment = align,
                TextWrapping = config.IsImage ? TextWrapping.Wrap : TextWrapping.NoWrap, // there, text is an error message
                Margin = new Thickness(0, style?.SpaceBefore ?? 0, 0, 0),
            };
            if (line.Count == 0) block.Text = " "; // an empty line keeps its height
            foreach (var run in line) block.Inlines.Add(Styled(run, color));
            panel.Children.Add(block);
            index++;
        }
        return panel;
    }

    private static Run Styled(TextRun part, Color color)
    {
        var (style, run) = (part.Style, new Run(part.Text));
        Color fore = Rgb(style.Fore) ?? color;
        Color? back = Rgb(style.Back);
        if (style.Inverse) (fore, back) = (back ?? Colors.Black, fore);
        if (style.Dim) fore.A /= 2;
        if (fore != color) run.Foreground = new SolidColorBrush(fore);
        if (back is { } b) run.Background = new SolidColorBrush(b);
        if (style.Bold) run.FontWeight = FontWeights.Bold;
        if (style.Italic) run.FontStyle = FontStyles.Italic;
        if (style.Underline) run.TextDecorations = TextDecorations.Underline;
        return run;

        static Color? Rgb(int? value) => value is { } v ? Color.FromRgb((byte)(v >> 16), (byte)(v >> 8), (byte)v) : null;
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
