using System.IO;

namespace Gklets;

/// <summary>Loads config.json, watches it for changes and keeps the Gklets up to date.</summary>
internal sealed class Controller(string folder) : IDisposable
{
    private readonly string _file = Path.Combine(folder, "config.json");
    private readonly Dictionary<string, Gklet> _gklets = []; // by position and settings
    private ShellHost? _shell;
    private Gklet? _message;
    private DateTime _lastWrite;

    public void Start()
    {
        if (!File.Exists(_file))
        {
            Directory.CreateDirectory(folder);
            using var defaults = typeof(Controller).Assembly.GetManifestResourceStream("config.json")!;
            using var target = File.Create(_file);
            defaults.CopyTo(target);
            Log.Write($"config: created {_file}");
        }
        CheckConfig();
    }

    /// <summary>Called every 2 seconds and when Windows reports a change.</summary>
    public void Check(string reason)
    {
        CheckConfig();
        foreach (var gklet in _gklets.Values.Append(_message)) gklet?.Ensure(reason);
        foreach (var gklet in _gklets.Values.Append(_message)) gklet?.RedrawIfLost();
    }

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
        var shell = string.IsNullOrWhiteSpace(config.Shell) ? "powershell.exe" : config.Shell;
        if (_shell?.Shell != shell)
        {
            Clear();
            _shell?.Dispose();
            _shell = new ShellHost(shell);
        }

        // Only touch what changed: the other Gklets keep their output and do not flicker.
        var wanted = config.Gklets.Select((c, i) => (Config: c, Key: $"{i} {AppConfig.Key(c)}", Name: c.Name ?? $"Gklet {i + 1}"))
            .Where(g => g.Config.Enabled).ToList();
        var keys = wanted.Select(g => g.Key).ToHashSet();
        foreach (var key in _gklets.Keys.Where(k => !keys.Contains(k)).ToList())
        {
            _gklets[key].Dispose();
            _gklets.Remove(key);
        }
        var added = 0;
        foreach (var g in wanted.Where(g => !_gklets.ContainsKey(g.Key)))
        {
            _gklets[g.Key] = new Gklet(g.Config, g.Name, _shell);
            added++;
        }
        Log.Write($"config: {_gklets.Count} Gklets, {added} new or changed");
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
        _message = new Gklet(look, "message", _shell ??= new ShellHost("powershell.exe"), text);
    }

    private void Clear()
    {
        foreach (var gklet in _gklets.Values) gklet.Dispose();
        _gklets.Clear();
    }

    public void Dispose()
    {
        Clear();
        ShowMessage(null);
        _shell?.Dispose();
    }
}
