using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace Gklets;

/// <summary>The small window in edit mode: position and text alignment of the selected Gklet.</summary>
internal sealed class PositionPanel : Window
{
    private static readonly string[] Arrows = ["↖", "↑", "↗", "←", "●", "→", "↙", "↓", "↘"];
    private static readonly string[] Titles =
        ["Top left", "Top center", "Top right", "Middle left", "Center", "Middle right", "Bottom left", "Bottom center", "Bottom right"];
    private static readonly string[] Aligns = ["left", "center", "right"];
    private static Point? _lastPosition;

    private readonly TextBlock _name = new() { FontSize = 14, FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly List<ToggleButton> _anchors = [], _aligns = [];
    private readonly CheckBox _autoSize = new() { Content = "Size follows output", Margin = new Thickness(2, 8, 0, 0) };

    public Action<AnchorPoint>? AnchorChosen;
    public Action<string>? AlignChosen;
    public Action<bool>? AutoSizeChosen;
    public Action? NewRequested, ReloadRequested, EditConfigRequested, Done;

    public PositionPanel()
    {
        Title = "Gklet Position";
#pragma warning disable WPF0001 // the Windows 11 look is still marked as experimental
        ThemeMode = ThemeMode.System;
#pragma warning restore WPF0001
        WindowStyle = WindowStyle.ToolWindow;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.Height;
        Width = 270;
        Topmost = true;
        ShowInTaskbar = false;

        var anchors = new UniformGrid { Columns = 3, Rows = 3, Margin = new Thickness(0, 4, 0, 0) };
        for (var i = 0; i < 9; i++)
        {
            var point = new AnchorPoint(i % 3, i / 3);
            var button = Toggle(Arrows[i], Titles[i], () => AnchorChosen?.Invoke(point));
            _anchors.Add(button);
            anchors.Children.Add(button);
        }
        var aligns = new UniformGrid { Columns = 3, Margin = new Thickness(0, 4, 0, 0) };
        foreach (var align in Aligns)
        {
            var button = Toggle(char.ToUpperInvariant(align[0]) + align[1..], $"Align text: {align}", () => AlignChosen?.Invoke(align));
            _aligns.Add(button);
            aligns.Children.Add(button);
        }

        var stack = new StackPanel { Margin = new Thickness(14) };
        stack.Children.Add(_name);
        stack.Children.Add(Caption("Position on screen"));
        stack.Children.Add(anchors);
        stack.Children.Add(Caption("Text alignment"));
        stack.Children.Add(aligns);
        _autoSize.Click += (_, _) => AutoSizeChosen?.Invoke(_autoSize.IsChecked == true);
        ToolTipService.SetShowOnDisabled(_autoSize, true);
        stack.Children.Add(_autoSize);
        stack.Children.Add(new TextBlock
        {
            Text = "Click a Gklet, then choose a position. Drag to fine-tune, drag its lower right corner to resize. Esc ends edit mode.",
            TextWrapping = TextWrapping.Wrap, FontSize = 11, Opacity = 0.7, Margin = new Thickness(2, 12, 2, 6),
        });
        stack.Children.Add(Command("New Gklet …", null, () => NewRequested?.Invoke()));
        stack.Children.Add(Command("Reload Gklets", "Reloads config.json and runs every Gklet again", () => ReloadRequested?.Invoke()));
        stack.Children.Add(Command("Edit config.json …", null, () => EditConfigRequested?.Invoke()));
        stack.Children.Add(Command("Done", null, () => Done?.Invoke()));
        Content = stack;

        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; Done?.Invoke(); } };
        var work = SystemParameters.WorkArea;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = _lastPosition?.X ?? work.Left + work.Width * 0.62;
        Top = _lastPosition?.Y ?? work.Top + work.Height * 0.25;
        // the display it was on last time may be gone
        if (Left < SystemParameters.VirtualScreenLeft || Left > SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 100
            || Top < SystemParameters.VirtualScreenTop || Top > SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 100)
            (Left, Top) = (work.Left + 100, work.Top + 100);
        LocationChanged += (_, _) => _lastPosition = new Point(Left, Top);
        Show(null);
    }

    /// <summary>Shows the settings of the selected Gklet; without one, the buttons are disabled.</summary>
    public void Show(Gklet? gklet)
    {
        _name.Text = gklet?.Name ?? "No Gklet selected";
        _name.Opacity = gklet == null ? 0.6 : 1;
        AnchorPoint.TryParse(gklet?.Config.Anchor, out var anchor);
        for (var i = 0; i < _anchors.Count; i++)
        {
            _anchors[i].IsEnabled = gklet != null;
            _anchors[i].IsChecked = gklet != null && anchor == new AnchorPoint(i % 3, i / 3);
        }
        var align = Math.Max(0, Array.IndexOf(Aligns, (gklet?.Config.Align ?? "left").ToLowerInvariant()));
        for (var i = 0; i < _aligns.Count; i++)
        {
            _aligns[i].IsEnabled = gklet != null;
            _aligns[i].IsChecked = gklet != null && i == align;
        }
        _autoSize.IsEnabled = gklet is { Config.IsImage: false };
        _autoSize.IsChecked = gklet?.Config.FitsOutput ?? false;
        _autoSize.ToolTip = gklet?.Config.IsImage == true ? "Pictures keep the size you give them."
            : "The Gklet grows and shrinks with its output. Its anchored edge stays in place.";
    }

    private static TextBlock Caption(string text) => new() { Text = text, FontSize = 12, Opacity = 0.8, Margin = new Thickness(2, 12, 0, 0) };

    private static ToggleButton Toggle(string text, string tip, Action click)
    {
        var button = new ToggleButton
        {
            Content = text, ToolTip = tip, Height = 34, Margin = new Thickness(2), Padding = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        System.Windows.Automation.AutomationProperties.SetName(button, tip);
        button.Click += (_, _) => click();
        return button;
    }

    private static Button Command(string text, string? tip, Action click)
    {
        var button = new Button { Content = text, ToolTip = tip, Margin = new Thickness(2, 6, 2, 0), HorizontalAlignment = HorizontalAlignment.Stretch };
        button.Click += (_, _) => click();
        return button;
    }
}
