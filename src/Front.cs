using System.Windows.Threading;

namespace Gklets;

/// <summary>Peek (all Gklets in front of the windows for a moment) and edit mode.</summary>
internal sealed class Front(Controller controller, TrayIcon tray, IntPtr owner) : IDisposable
{
    private const int HotKeyId = 1;

    private readonly List<FrontWindow> _veils = [];
    private DispatcherTimer? _peekEnd, _keyWatch;
    private PositionPanel? _panel;
    private Gklet? _selected;
    private string? _hotKeyText;
    private HotKeySpec? _hotKey;

    public bool Peeking { get; private set; }
    public bool Editing { get; private set; }

    // ── Peek ──

    public void TogglePeek()
    {
        if (Peeking) EndPeek(); else StartPeek(hold: false);
    }

    /// <summary>Peek as with a tap; again while shown: longer.</summary>
    public void Show() => StartPeek(hold: false);

    private void StartPeek(bool hold)
    {
        if (Editing || controller.Gklets.Count == 0) return;
        _peekEnd?.Stop();
        _peekEnd = null;
        if (!Peeking)
        {
            Peeking = true;
            tray.Filled = true;
            ShowVeils(EndPeek);
            foreach (var g in controller.Gklets) g.ShowFront(editing: false, EndPeek);
            Log.Write($"peek: start, hold={hold}");
        }
        if (!hold) SchedulePeekEnd();
    }

    private void SchedulePeekEnd()
    {
        _peekEnd?.Stop();
        _peekEnd = new DispatcherTimer { Interval = TimeSpan.FromSeconds(Math.Clamp(controller.Config?.PeekSeconds ?? 2, 0.5, 3600)) };
        _peekEnd.Tick += (_, _) => EndPeek();
        _peekEnd.Start();
    }

    public void EndPeek()
    {
        if (!Peeking) return;
        Peeking = false;
        tray.Filled = false;
        _peekEnd?.Stop();
        _peekEnd = null;
        foreach (var g in controller.Gklets) g.HideFront();
        HideVeils();
        Log.Write("peek: end");
    }

    /// <summary>Tap: show for peekSeconds. Hold: show while held. Tap again while shown: hide.</summary>
    public void HotKeyPressed()
    {
        if (_hotKey is not { } hotKey) return;
        if (Peeking) { EndPeek(); return; }
        StartPeek(hold: true);
        if (!Peeking) return;

        // Windows reports only the press, so watch for the release
        var pressed = Environment.TickCount64;
        _keyWatch?.Stop();
        _keyWatch = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) };
        _keyWatch.Tick += (_, _) =>
        {
            if (Peeking && Native.IsKeyDown(hotKey.Key)) return;
            _keyWatch?.Stop();
            if (!Peeking) return;
            if (Environment.TickCount64 - pressed > 450) EndPeek(); else SchedulePeekEnd();
        };
        _keyWatch.Start();
    }

    /// <summary>Registers the shortcut again if it was changed in the config.</summary>
    public void UpdateHotKey()
    {
        var text = controller.Config?.PeekHotkey ?? "";
        if (text == _hotKeyText) return;
        _hotKeyText = text;
        if (_hotKey != null) Native.UnregisterHotKey(owner, HotKeyId);
        _hotKey = null;
        if (text.Trim().Length > 0)
        {
            if (HotKeySpec.Parse(text) is not { } spec)
                tray.Notify("Keyboard shortcut", $"\"{text}\" in config.json is not a valid shortcut. Example: \"ctrl+alt+win+space\"");
            else if (!Native.RegisterHotKey(owner, HotKeyId, spec.Modifiers | Native.MOD_NOREPEAT, spec.Key))
                tray.Notify("Keyboard shortcut", $"{spec.Display} is already used by another app. Choose a different \"peekHotkey\" in config.json.");
            else _hotKey = spec;
        }
        tray.Tip = _hotKey == null ? "Gklets\nClick: show all · Right-click: menu"
            : $"Gklets\nClick or {_hotKey.Display}: show all\nRight-click: menu";
        Log.Write($"hotkey: {_hotKey?.Display ?? "none"}");
    }

    // ── Edit mode ──

    public void ToggleEditing()
    {
        if (Editing) StopEditing(); else StartEditing();
    }

    private void StartEditing()
    {
        EndPeek();
        Editing = true;
        tray.Filled = true;
        ShowVeils(() => Select(null));
        _panel = new PositionPanel
        {
            AnchorChosen = ChooseAnchor,
            AlignChosen = align => Change(c => c with { Align = align }),
            AutoSizeChosen = ChooseAutoSize,
            NewRequested = NewGklet,
            ReloadRequested = controller.Reload,
            // the editor would sit behind the veil, and changes are not picked up while editing
            EditConfigRequested = () => { StopEditing(); controller.OpenConfig(); },
            Done = StopEditing,
        };
        _panel.Closed += (_, _) => StopEditing();
        GkletsChanged();
        _panel.Show();
        _panel.Activate();
        Log.Write("edit: start");
    }

    public void StopEditing()
    {
        if (!Editing) return;
        Editing = false;
        tray.Filled = false;
        _selected = null;
        foreach (var g in controller.Gklets.ToList()) g.HideFront(); // may save a move that is still going on
        HideVeils();
        var panel = _panel;
        _panel = null;
        panel?.Close();
        Log.Write("edit: end");
    }

    /// <summary>The list of Gklets was replaced or changed: bring the new ones to the front, too.</summary>
    public void GkletsChanged()
    {
        if (!Editing) return;
        foreach (var g in controller.Gklets.Where(g => !g.InFront))
        {
            g.Clicked = gklet => { Select(gklet); _panel?.Activate(); }; // so that Esc works
            g.Moved = (gklet, config) => controller.Save(gklet.Index, config);
            g.ShowFront(editing: true);
        }
        if (_selected != null && !controller.Gklets.Contains(_selected)) Select(null);
        _panel?.Show(_selected);
        if (_panel is { IsVisible: true }) { _panel.Topmost = false; _panel.Topmost = true; } // back on top of new Gklets
    }

    private void Select(Gklet? gklet)
    {
        if (_selected != null) _selected.Selected = false;
        _selected = gklet;
        if (gklet != null) gklet.Selected = true;
        _panel?.Show(gklet);
    }

    private void ChooseAnchor(AnchorPoint anchor) => Change(c => c with
    {
        Anchor = anchor.Name,
        X = anchor.Column == 1 ? 0 : Gklet.Margin,
        Y = anchor.Row == 1 ? 0 : Gklet.Margin,
    });

    private void ChooseAutoSize(bool on)
    {
        if (_selected == null) return;
        var (width, height) = _selected.Size; // switched off: stays as large as it is now
        Change(c => on ? c with { AutoSize = true } : c with { AutoSize = false, Width = width, Height = height });
    }

    /// <summary>Opens the dialog; the new Gklet is then selected, ready to be moved.</summary>
    private void NewGklet()
    {
        var dialog = new NewGkletWindow(controller) { Owner = _panel };
        if (dialog.ShowDialog() == true) Select(controller.Gklets.LastOrDefault());
    }

    private void Change(Func<GkletConfig, GkletConfig> change)
    {
        if (_selected != null) controller.Save(_selected.Index, change(_selected.Config));
        _panel?.Show(_selected);
    }

    /// <summary>After a Gklet was saved.</summary>
    public void Saved(Gklet gklet)
    {
        if (gklet == _selected) _panel?.Show(gklet);
    }

    // ── Veils ──

    private Action? _veilClick;

    /// <summary>Covers the windows on all displays; the taskbar stays free.</summary>
    private void ShowVeils(Action click)
    {
        HideVeils();
        _veilClick = click;
        var (r, g, b, a) = ColorCode.Parse(controller.Config?.PeekColor, (0x10, 0x14, 0x18, 0xB8));
        foreach (var display in Native.Displays())
        {
            var veil = new FrontWindow(display.Work, (r, g, b)) { MouseDown = click };
            veil.Fade(Math.Max(a, (byte)1) / 255.0); // fully transparent windows would not get clicks
            _veils.Add(veil);
        }
    }

    private void HideVeils()
    {
        foreach (var veil in _veils)
        {
            veil.MouseDown = null;
            veil.Fade(0, veil.Dispose);
        }
        _veils.Clear();
    }

    /// <summary>Displays or the taskbar changed.</summary>
    public void DisplaysChanged()
    {
        if (!Peeking && !Editing || _veils.Select(v => v.Rect).SequenceEqual(Native.Displays().Select(d => d.Work))) return;
        if (Peeking) { EndPeek(); return; }
        StopEditing(); // simpler and safer than rebuilding everything in place
    }

    public void Dispose()
    {
        if (_hotKey != null) Native.UnregisterHotKey(owner, HotKeyId);
        foreach (var veil in _veils) veil.Dispose();
        _panel?.Close();
    }
}
