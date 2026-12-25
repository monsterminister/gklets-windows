using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace Gklets;

/// <summary>Loads config.json, watches it for changes, saves changes and keeps the Gklets up to date.</summary>
internal sealed class Controller : IDisposable
{
    private readonly string _folder, _file;
    private readonly TrayIcon _tray;
    private readonly Front _front;
    private readonly Updates _updates;
    private readonly List<Gklet> _gklets = [];
    private ShellHost? _shell;
    private Gklet? _message;
    private DateTime _lastWrite;

    public AppConfig? Config { get; private set; }
    public IReadOnlyList<Gklet> Gklets => _gklets;

    /// <param name="owner">Window that receives the messages of tray icon and shortcut.</param>
    /// <param name="updates">Address that is asked for new releases.</param>
    public Controller(string folder, IntPtr owner, string updates)
    {
        _folder = folder;
        _file = Path.Combine(folder, "config.json");
        _tray = new TrayIcon(owner);
        _front = new Front(this, _tray, owner);
        _updates = new Updates(_tray, () => Config?.CheckForUpdates ?? false, updates);
        _tray.Clicked = () =>
        {
            if (!_front.Editing) { _front.TogglePeek(); return; }
            Native.GetCursorPos(out var mouse);
            ShowMenu(mouse.X, mouse.Y);
        };
        _tray.MenuRequested = ShowMenu;
    }

    public void Start()
    {
        try
        {
            CopyFiles();
            if (!File.Exists(_file))
            {
                File.WriteAllText(_file, DefaultConfig());
                Log.Write($"config: created {_file}");
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _tray.Notify("Gklets could not create its files", e.Message); }
        CheckConfig();
    }

    /// <summary>Scripts and pictures for the templates. Files that exist stay as they are: the user may have changed them.</summary>
    private void CopyFiles()
    {
        const string prefix = "files/";
        Directory.CreateDirectory(_folder);
        var assembly = typeof(Controller).Assembly;
        foreach (var name in assembly.GetManifestResourceNames().Where(n => n.StartsWith(prefix, StringComparison.Ordinal)))
        {
            var target = Path.Combine(_folder, name[prefix.Length..].Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(target)) continue;
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            using var source = assembly.GetManifestResourceStream(name)!;
            using var file = File.Create(target);
            source.CopyTo(file);
        }
    }

    private string DefaultConfig()
    {
        using var reader = new StreamReader(typeof(Controller).Assembly.GetManifestResourceStream("config.json")!);
        return reader.ReadToEnd().Replace("{{FOLDER}}", ConfigPatcher.String(_folder)[1..^1]); // without the quotation marks
    }

    public List<Template> Templates() => Template.ParseAll(DefaultConfig());

    /// <summary>Runs a command like a Gklet does, for the preview of a new one.</summary>
    public Task<string> RunAsync(string command, TimeSpan timeout)
    {
        var shell = _shell ??= new ShellHost("powershell.exe");
        return Task.Run(() => shell.RunAsync(command, timeout));
    }

    /// <summary>Called every 2 seconds and when Windows reports a change.</summary>
    public void Check(string reason)
    {
        if (!_front.Editing) CheckConfig();
        _front.DisplaysChanged();
        _tray.Refresh();
        foreach (var gklet in _gklets.Append(_message)) gklet?.Ensure(reason);
        foreach (var gklet in _gklets.Append(_message)) gklet?.RedrawIfLost();
    }

    /// <summary>Messages for the owner window.</summary>
    public void OnTray(IntPtr wParam, IntPtr lParam) => _tray.OnMessage(wParam, lParam);
    public void OnHotKey() => _front.HotKeyPressed();
    public void OnTaskbarCreated() => _tray.Add();
    /// <summary>Gklets was started again: show that it is already running.</summary>
    public void OnStartedAgain() => _front.Show();

    // ── Config ──

    private void CheckConfig()
    {
        var written = File.GetLastWriteTimeUtc(_file);
        if (written == _lastWrite) return;

        string json;
        try { json = File.ReadAllText(_file); }
        catch (FileNotFoundException) { _lastWrite = written; return; } // keep what is running
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Write($"config: {e.Message}"); // probably being saved right now, try again next time
            return;
        }
        _lastWrite = written;

        try { Apply(AppConfig.Parse(json)); ShowMessage(null); }
        catch (ConfigException e) { ShowMessage($"Error in config.json\n{e.Message}"); }
    }

    private void Apply(AppConfig config)
    {
        _front.EndPeek();
        Config = config;
        var shell = string.IsNullOrWhiteSpace(config.Shell) ? "powershell.exe" : config.Shell;
        if (_shell?.Shell != shell)
        {
            Clear();
            _shell?.Dispose();
            _shell = new ShellHost(shell);
        }

        // Only touch what changed: the other Gklets keep their output and do not flicker.
        var before = _gklets.ToDictionary(g => (g.Index, AppConfig.Key(g.Config)));
        _gklets.Clear();
        var added = 0;
        for (var i = 0; i < config.Gklets.Count; i++)
        {
            var c = config.Gklets[i];
            if (!c.Enabled) continue;
            if (before.Remove((i, AppConfig.Key(c)), out var gklet)) { _gklets.Add(gklet); continue; }
            _gklets.Add(new Gklet(c, i, NameOf(c, i), _shell));
            added++;
        }
        foreach (var old in before.Values) old.Dispose();
        Log.Write($"config: {_gklets.Count} Gklets, {added} new or changed");
        _front.UpdateHotKey();
        _front.GkletsChanged();
    }

    private static string NameOf(GkletConfig config, int index) => config.Name ?? $"Gklet {index + 1}";

    /// <summary>
    /// Writes the changed settings of one Gklet into config.json. Only the values concerned are
    /// replaced, comments and formatting stay as they are.
    /// </summary>
    public void Save(int index, GkletConfig next)
    {
        if (Config == null) return;
        if (File.GetLastWriteTimeUtc(_file) != _lastWrite)
        {
            // Changed by someone else in the meantime: that version wins, positions in the list may differ.
            _front.StopEditing();
            CheckConfig();
            _tray.Notify("config.json was changed", "The file was changed by another program and has been loaded again. The last change in edit mode was not saved.");
            return;
        }

        var old = Config.Gklets[index];
        var changes = new List<(string Key, string Json)>();
        if (next.Anchor != old.Anchor) changes.Add(("anchor", ConfigPatcher.String(next.Anchor ?? "topLeft")));
        if (next.X != old.X) changes.Add(("x", ConfigPatcher.Number(next.X)));
        if (next.Y != old.Y) changes.Add(("y", ConfigPatcher.Number(next.Y)));
        if (next.Width != old.Width) changes.Add(("width", ConfigPatcher.Number(next.Width)));
        if (next.Height != old.Height) changes.Add(("height", ConfigPatcher.Number(next.Height)));
        if (next.Screen != old.Screen) changes.Add(("screen", ConfigPatcher.Number(next.Screen)));
        if (next.Align != old.Align) changes.Add(("align", ConfigPatcher.String(next.Align ?? "left")));
        if (next.AutoSize != old.AutoSize) changes.Add(("autoSize", ConfigPatcher.Bool(next.AutoSize)));
        if (next.Enabled != old.Enabled) changes.Add(("enabled", ConfigPatcher.Bool(next.Enabled)));

        if (changes.Count > 0 && Write(
                patcher => changes.All(c => patcher.Set(index, c.Key, c.Json)),
                config => AppConfig.Key(config.Gklets[index]) == AppConfig.Key(next)))
            Log.Write($"saved: {NameOf(next, index)}: {string.Join(", ", changes.Select(c => $"{c.Key}={c.Json}"))}");

        if (next.Enabled != old.Enabled) { Apply(Config); return; }
        if (_gklets.Find(g => g.Index == index) is not { } gklet) return;
        gklet.Update(Config.Gklets[index]); // after an error: back to where it was
        _front.Saved(gklet);
    }

    /// <summary>Adds a Gklet in the center of the screen at the end of the list. Returns false if that failed.</summary>
    public bool Add(Template template, string? comment, string name, string source, double interval)
    {
        CheckConfig(); // it may have been changed while the dialog was open
        if (Config == null) return false;
        var index = Config.Gklets.Count;
        (string, string)[] values =
        [
            ("name", ConfigPatcher.String(name)),
            (template.Config.IsImage ? "path" : "command", ConfigPatcher.String(source)),
            ("interval", ConfigPatcher.Number(interval)),
            ("anchor", ConfigPatcher.String("center")), ("x", "0"), ("y", "0"),
        ];
        if (!Write(patcher => patcher.Append(template.Text, comment) && values.All(v => patcher.Set(index, v.Item1, v.Item2)),
                config => config.Gklets.Count == index + 1 && config.Gklets[index].Name == name)) return false;
        Log.Write($"added: {name}");
        Apply(Config);
        return true;
    }

    /// <summary>
    /// Changes config.json as text. The result is only written if it can be read and is what was meant.
    /// </summary>
    private bool Write(Func<ConfigPatcher, bool> change, Func<AppConfig, bool> expected)
    {
        try
        {
            var bytes = File.ReadAllBytes(_file);
            var bom = bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble);
            var patcher = new ConfigPatcher(Encoding.UTF8.GetString(bytes, bom ? 3 : 0, bytes.Length - (bom ? 3 : 0)));
            if (!change(patcher)) throw new ConfigException("The file contains an error that has to be fixed first.");
            var config = AppConfig.Parse(patcher.Text);
            if (!expected(config)) throw new ConfigException("The change could not be applied.");

            // first a complete new file, then swap: a crash never leaves half a file
            var temporary = _file + ".tmp";
            File.WriteAllText(temporary, patcher.Text, new UTF8Encoding(bom));
            for (var attempt = 1; ; attempt++)
            {
                try { File.Move(temporary, _file, overwrite: true); break; }
                catch (Exception e) when (attempt < 5 && e is (IOException or UnauthorizedAccessException)) { Thread.Sleep(50); } // a virus scanner may be reading it
                catch { File.Delete(temporary); throw; }
            }
            _lastWrite = File.GetLastWriteTimeUtc(_file);
            Config = config;
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ConfigException)
        {
            _tray.Notify("config.json could not be saved", e.Message);
            return false;
        }
    }

    /// <summary>Reads config.json again and runs every Gklet.</summary>
    public void Reload()
    {
        CheckConfig();
        foreach (var gklet in _gklets) gklet.Refresh();
    }

    /// <summary>Opens config.json in the app for .json files, or in Notepad if there is none.</summary>
    public void OpenConfig()
    {
        // without an app for .json, Windows would ask which one to use
        var start = Native.HasAppFor(".json")
            ? new ProcessStartInfo(_file) { UseShellExecute = true }
            : new ProcessStartInfo("notepad.exe") { ArgumentList = { _file } };
        try { Process.Start(start)?.Dispose(); }
        catch (Win32Exception e) { _tray.Notify("config.json could not be opened", e.Message); }
    }

    private void ShowMenu(int x, int y)
    {
        _front.EndPeek();
        var items = new List<TrayIcon.Item>();
        if (_updates.Available is { } release) items.AddRange([new($"Gklets {release.Version} is available …", _updates.OpenPage), new(null)]);
        items.AddRange([new("Edit Mode", _front.ToggleEditing, _front.Editing), new(null), new("Gklets")]);
        var shown = Config;
        for (var i = 0; i < (shown?.Gklets.Count ?? 0); i++)
        {
            var (index, config) = (i, shown!.Gklets[i]);
            items.Add(new TrayIcon.Item(NameOf(config, i), () =>
            {
                if (Config == shown) Save(index, config with { Enabled = !config.Enabled }); // not if it changed while the menu was open
            }, config.Enabled));
        }
        items.Add(new TrayIcon.Item(null));
        items.Add(new TrayIcon.Item("Edit config.json …", () => { _front.StopEditing(); OpenConfig(); }));
        var autostart = Autostart.Enabled;
        items.Add(new TrayIcon.Item("Start with Windows", () => SetAutostart(!autostart), autostart));
        items.Add(new TrayIcon.Item("Check for Updates …", () => { _front.StopEditing(); _updates.Check(manual: true); }));
        items.Add(new TrayIcon.Item(null));
        items.Add(new TrayIcon.Item("Quit Gklets", System.Windows.Application.Current.Shutdown));
        _tray.ShowMenu(x, y, items);
    }

    private void SetAutostart(bool on)
    {
        try { Autostart.Enabled = on; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) // for example a school PC
        {
            _tray.Notify("Start with Windows could not be changed", e.Message);
        }
    }

    /// <summary>Shows a problem on the desktop; the Gklets of the last working config keep running.</summary>
    private void ShowMessage(string? text)
    {
        _message?.Dispose();
        _message = null;
        if (text == null) return;
        Log.Write($"message: {text.ReplaceLineEndings("|")}");
        var look = new GkletConfig
        {
            Anchor = "center", X = 0, Y = 0, Width = 760, Height = 110, Padding = 18, CornerRadius = 12,
            Background = "#8B1A1AE6", Font = "system", FontSize = 14,
            LineStyles = [new LineStyle { FontSize = 18, FontWeight = "semibold" }, new LineStyle()],
        };
        _message = new Gklet(look, -1, "message", _shell ??= new ShellHost("powershell.exe"), text);
        _tray.Notify("Error in config.json", text[(text.IndexOf('\n') + 1)..]); // the desktop may be covered by windows
    }

    private void Clear()
    {
        foreach (var gklet in _gklets) gklet.Dispose();
        _gklets.Clear();
    }

    public void Dispose()
    {
        _updates.Dispose();
        _front.Dispose();
        Clear();
        ShowMessage(null);
        _shell?.Dispose();
        _tray.Dispose();
    }
}
