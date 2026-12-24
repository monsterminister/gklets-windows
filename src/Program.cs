using System.Globalization;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Gklets;

/// <summary>
/// Prototype: one Gklet behind the desktop icons.
///   Gklets.exe [--command PS] [--interval S] [--timeout S] [--rect X,Y,W,H] [--log FILE]
///   Gklets.exe --quit
/// </summary>
internal static class Program
{
    private const string DefaultCommand =
        "Get-Date -Format 'HH:mm:ss'; Get-Date -Format 'dddd, d MMMM yyyy'; " +
        "$o = Get-CimInstance Win32_OperatingSystem; " +
        "'RAM free: {0:n1} of {1:n1} GB' -f ($o.FreePhysicalMemory/1MB), ($o.TotalVisibleMemorySize/1MB)";

    [STAThread]
    private static int Main(string[] args)
    {
        string Option(string name, string fallback)
        {
            var i = Array.IndexOf(args, "--" + name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : fallback;
        }

        using var quit = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\Gklets.Quit");
        if (args.Contains("--quit")) { quit.Set(); return 0; }

        // One instance per user session.
        using var mutex = new Mutex(true, @"Local\Gklets.Instance", out var first);
        if (!first) return 1;
        quit.Reset();

        Log.File = Option("log", "") is { Length: > 0 } file ? file : null;
        var command = Option("command", DefaultCommand);
        var interval = TimeSpan.FromSeconds(double.Parse(Option("interval", "5"), CultureInfo.InvariantCulture));
        var timeout = TimeSpan.FromSeconds(double.Parse(Option("timeout", "10"), CultureInfo.InvariantCulture));
        var r = Option("rect", "-24,24,380,110").Split(',').Select(v => double.Parse(v, CultureInfo.InvariantCulture)).ToArray();

        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.DispatcherUnhandledException += (_, e) => { Log.Write($"unhandled: {e.Exception}"); e.Handled = true; };
        var gklet = new Gklet(new Placement(r[0], r[1], r[2], r[3]));

        // Invisible top-level window: child windows do not get the broadcasts we need.
        var taskbarCreated = (int)Native.RegisterWindowMessage("TaskbarCreated");
        using var listener = new HwndSource(new HwndSourceParameters("Gklets listener")
        {
            WindowStyle = unchecked((int)0x80000000), // WS_POPUP, never shown
            ExtendedWindowStyle = Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE,
            Width = 0,
            Height = 0,
        });
        listener.AddHook((IntPtr _, int msg, IntPtr _, IntPtr _, ref bool _) =>
        {
            var reason = msg == taskbarCreated ? "TaskbarCreated"
                : msg == Native.WM_DISPLAYCHANGE ? "WM_DISPLAYCHANGE"
                : msg == Native.WM_DPICHANGED ? "WM_DPICHANGED"
                : msg == Native.WM_SETTINGCHANGE ? "WM_SETTINGCHANGE" : null;
            if (reason != null)
            {
                Log.Write($"message {reason}");
                app.Dispatcher.BeginInvoke(() => gklet.Ensure(reason), DispatcherPriority.Background);
            }
            return IntPtr.Zero;
        });

        // Safety net: a few cheap window queries every 2 s catch everything that comes without a message.
        var watchdog = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        watchdog.Tick += (_, _) => gklet.Ensure("watchdog");
        watchdog.Start();

        async void Loop()
        {
            while (true)
            {
                var started = Environment.TickCount64;
                gklet.Content = await Task.Run(() => CommandRunner.RunAsync(command, timeout));
                Log.Write($"command took {Environment.TickCount64 - started} ms, {gklet.Content.Length} characters");
                await Task.Delay(interval);
            }
        }

        ThreadPool.RegisterWaitForSingleObject(quit, (_, _) => app.Dispatcher.BeginInvoke(app.Shutdown), null, -1, true);
        app.Startup += (_, _) => { Log.Write("start"); gklet.Ensure("start"); Loop(); };
        app.Run();
        gklet.Close();
        Log.Write("quit");
        return 0;
    }
}
