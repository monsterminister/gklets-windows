using System.Diagnostics;
using System.Net.Http;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Gklets;

/// <summary>
/// Asks GitHub after the start and once a day whether there is a newer release: one small request,
/// nothing is downloaded or installed. A new version is announced once, then stays visible in the menu.
/// </summary>
internal sealed class Updates : IDisposable
{
    private const string Key = @"Software\Gklets", Announced = "AnnouncedUpdate";

    public static string Current { get; } = typeof(Updates).Assembly.GetName().Version!.ToString(3);

    private static readonly HttpClient Web = new() { Timeout = TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = 5_000_000 };

    private readonly TrayIcon _tray;
    private readonly Func<bool> _automatic;
    private readonly string _address;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(10) };
    private DateTime _last;
    private bool _running;

    /// <summary>The newer release found by the last check, null if there is none.</summary>
    public Release? Available { get; private set; }

    public Updates(TrayIcon tray, Func<bool> automatic, string address)
    {
        (_tray, _automatic, _address) = (tray, automatic, address);
        _timer.Tick += (_, _) =>
        {
            _timer.Interval = TimeSpan.FromHours(3); // without a connection, the next try is in 3 hours
            if (_automatic() && DateTime.UtcNow - _last > TimeSpan.FromHours(23)) Check(manual: false);
        };
        _timer.Start();
    }

    /// <param name="manual">From the menu: always reports the result.</param>
    public async void Check(bool manual)
    {
        if (_running) return;
        _running = true;
        Release? release = null;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, _address);
            request.Headers.UserAgent.ParseAdd("Gklets");
            using var response = await Web.SendAsync(request);
            if (response.IsSuccessStatusCode) release = Release.Parse(await response.Content.ReadAsStringAsync());
            Log.Write($"updates: {(int)response.StatusCode}, {release?.Version ?? "no release"}");
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException) { Log.Write($"updates: {e.Message}"); }
        _running = false;

        if (release == null)
        {
            if (manual) Native.Message("Could not check for updates", $"GitHub did not answer as expected. Please try again later.\n\nYou have version {Current}.");
            return;
        }
        _last = DateTime.UtcNow;
        Available = Release.IsNewer(release.Version, Current) ? release : null;
        if (manual)
        {
            if (Available == null) Native.Message("Gklets is up to date", $"Version {Current} is the newest version.");
            else if (Native.Ask($"Gklets {release.Version} is available", $"You have version {Current}. Open the download page?")) OpenPage();
        }
        else if (Available != null && LastAnnounced != release.Version)
            _tray.Notify($"Gklets {release.Version} is available", $"You have version {Current}. Click here to open the download page.", OpenPage);
        if (Available != null) LastAnnounced = release.Version;
    }

    public void OpenPage()
    {
        if (Available == null) return;
        Log.Write($"updates: open {Available.Page}");
        try { Process.Start(new ProcessStartInfo(Available.Page) { UseShellExecute = true })?.Dispose(); }
        catch (System.ComponentModel.Win32Exception e) { _tray.Notify("The page could not be opened", $"{Available.Page}: {e.Message}"); }
    }

    private static string? LastAnnounced
    {
        get { using var key = Registry.CurrentUser.OpenSubKey(Key); return key?.GetValue(Announced) as string; }
        set { using var key = Registry.CurrentUser.CreateSubKey(Key); key.SetValue(Announced, value!); }
    }

    public void Dispose() => _timer.Stop();
}
