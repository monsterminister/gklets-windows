using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Gklets;

/// <summary>The "New Gklet" dialog: a template or an own command, with a preview.</summary>
internal sealed class NewGkletWindow : Window
{
    /// <summary>Look of a Gklet with an own command; also written into config.json that way.</summary>
    private const string OwnGklet = """
        {
          "name": "",
          "command": "",
          "interval": 60,
          "anchor": "center",
          "x": 0,
          "y": 0,
          "width": 300,
          "height": 60,
          "autoSize": true,
          "fontSize": 13,
          "color": "#FFFFFFCC",
          "background": "#00000055",
          "cornerRadius": 10,
          "padding": 10
        }
        """;
    private static readonly Template Own = new("Own command",
        "Shows the output of a PowerShell command on your desktop. You place it with the mouse afterwards.",
        OwnGklet.ReplaceLineEndings("\n"), AppConfig.ParseGklet(OwnGklet));

    private readonly Controller _controller;
    private readonly ComboBox _templates = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly TextBlock _summary = new() { TextWrapping = TextWrapping.Wrap, FontSize = 12, Opacity = 0.7, MinHeight = 34 };
    private readonly TextBox _name = new();
    private readonly TextBlock _sourceLabel = Label("");
    private readonly TextBox _source = new()
    {
        AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        FontFamily = new FontFamily("Cascadia Mono, Consolas"), FontSize = 12, VerticalContentAlignment = VerticalAlignment.Top, MinHeight = 70,
    };
    private readonly TextBox _interval = new() { Width = 80 };
    private readonly Button _try = new() { Content = "Try It", Margin = new Thickness(12, 0, 0, 0), MinWidth = 80 };
    private readonly Button _create = new() { Content = "Create", IsDefault = true, MinWidth = 100, Margin = new Thickness(12, 0, 0, 0) };
    private readonly Viewbox _preview = new() { StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
    private int _attempt; // the result of an older try is ignored

    private Template Chosen => (Template)((ComboBoxItem)_templates.SelectedItem).Tag;

    public NewGkletWindow(Controller controller)
    {
        _controller = controller;
        Title = "New Gklet";
#pragma warning disable WPF0001 // the Windows 11 look is still marked as experimental
        ThemeMode = ThemeMode.System;
#pragma warning restore WPF0001
        (Width, Height, MinWidth, MinHeight) = (600, 620, 480, 540);
        Topmost = true; // otherwise it would hide behind the edit mode background
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        foreach (var template in controller.Templates().Prepend(Own))
            _templates.Items.Add(new ComboBoxItem { Content = template.Name, Tag = template });
        _templates.SelectionChanged += (_, _) => Fill();
        _source.TextChanged += (_, _) => _try.IsEnabled = _create.IsEnabled = _source.Text.Trim().Length > 0;
        _try.Click += (_, _) => Try();
        _create.Click += (_, _) => Create();

        var cancel = new Button { Content = "Cancel", IsCancel = true, MinWidth = 100 };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(cancel);
        buttons.Children.Add(_create);
        var interval = new StackPanel { Orientation = Orientation.Horizontal };
        interval.Children.Add(_interval);
        interval.Children.Add(_try);
        var preview = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(0x2B, 0x33, 0x3D)), // dark like most wallpapers: Gklets are light
            CornerRadius = new CornerRadius(6), Padding = new Thickness(10), Height = 150, Child = _preview,
        };

        var grid = new Grid { Margin = new Thickness(20) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        Row(Label("Template:"), _templates);
        Row(null, _summary);
        Row(Label("Name:"), _name);
        Row(_sourceLabel, _source, stretch: true);
        Row(Label("Interval (s):"), interval);
        Row(null, preview);
        Row(null, buttons);
        Content = grid;
        _templates.SelectedIndex = 0;
        Loaded += (_, _) => _name.Focus();

        void Row(UIElement? label, FrameworkElement content, bool stretch = false)
        {
            var row = grid.RowDefinitions.Count;
            grid.RowDefinitions.Add(new RowDefinition { Height = stretch ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
            content.Margin = new Thickness(0, 0, 0, row == 6 ? 0 : 12);
            Grid.SetRow(content, row);
            if (label != null) { Grid.SetRow(label, row); grid.Children.Add(label); }
            if (label == null && content != _summary) Grid.SetColumnSpan(content, 2); else Grid.SetColumn(content, 1);
            grid.Children.Add(content);
        }
    }

    private static TextBlock Label(string text) => new() { Text = text, Margin = new Thickness(0, 7, 12, 0), HorizontalAlignment = HorizontalAlignment.Right };

    private void Fill()
    {
        var template = Chosen;
        _name.Text = template == Own ? "" : template.Name;
        _source.Text = template.Source;
        _sourceLabel.Text = template.Config.IsImage ? "Picture:" : "Command:";
        _source.ToolTip = template.Config.IsImage ? "Path of a picture file, or a web address" : null;
        _interval.Text = template.Config.Interval.ToString(CultureInfo.CurrentCulture);
        _summary.Text = template.Summary;
        _attempt++;
        _create.IsEnabled = _try.IsEnabled = template != Own;
        if (template == Own) Message("Click “Try It” to see the output here."); else Try();
    }

    private void Message(string text) =>
        _preview.Child = new TextBlock { Text = text, Foreground = Brushes.White, Opacity = 0.7 };

    private string Source => _source.Text.ReplaceLineEndings("\n").Trim();

    private async void Try()
    {
        var attempt = ++_attempt;
        Message("running …");
        var config = Chosen.Config;
        var timeout = TimeSpan.FromSeconds(config.Timeout);
        Border result;
        if (config.IsImage)
        {
            string? problem = null;
            Picture? picture = null;
            try { picture = await Picture.LoadAsync(Source, timeout); } catch (Exception e) { problem = Picture.Reason(e); }
            if (attempt != _attempt) return;
            if (picture == null) { Message(problem!); return; }
            result = TextRenderer.Element(config, "", picture);
            TextRenderer.RoundCorners(result, config, new Size(config.Width, config.Height));
        }
        else
        {
            var text = AnsiText.Clean(await _controller.RunAsync(Source, timeout));
            if (attempt != _attempt) return;
            if (text.Length == 0) { Message("(no output)"); return; }
            result = TextRenderer.Element(config, text, null);
        }
        if (!config.FitsOutput) (result.Width, result.Height) = (config.Width, config.Height);
        _preview.Child = result;
    }

    private void Create()
    {
        // both 1.5 and 1,5 are fine
        if (!double.TryParse(_interval.Text.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var interval))
        {
            _interval.Focus();
            _interval.SelectAll();
            return;
        }
        var name = _name.Text.Trim();
        // if it could not be saved, the dialog stays open and nothing typed is lost
        if (_controller.Add(Chosen, Chosen == Own ? null : Chosen.Comment, name.Length > 0 ? name : "New Gklet", Source, interval)) DialogResult = true;
    }
}
