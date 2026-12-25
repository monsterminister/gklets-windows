using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Gklets;

/// <summary>
///   Gklets.exe [--config FOLDER] [--log FILE] [--updates ADDRESS]
///   Gklets.exe --quit
/// </summary>
internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        string? Option(string name)
        {
            var i = Array.IndexOf(args, "--" + name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }

        using var quit = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\Gklets.Quit");
        if (args.Contains("--quit")) { quit.Set(); return 0; }

        // One instance per user session.
        using var mutex = new Mutex(true, @"Local\Gklets.Instance", out var first);
        using var again = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\Gklets.Again");
        if (!first) { again.Set(); return 1; }
        quit.Reset();
        again.Reset();

        Log.File = Option("log");
        var folder = Option("config")
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Gklets");

        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.DispatcherUnhandledException += (_, e) => { Log.Write($"unhandled: {e.Exception}"); e.Handled = true; };
        // Invisible top-level window: child windows do not get the broadcasts we need. Also owns tray icon and shortcut.
        var taskbarCreated = (int)Native.RegisterWindowMessage("TaskbarCreated");
        using var listener = new HwndSource(new HwndSourceParameters("Gklets listener")
        {
            WindowStyle = unchecked((int)0x80000000), // WS_POPUP, never shown
            ExtendedWindowStyle = Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE,
            Width = 0,
            Height = 0,
        });
        using var controller = new Controller(Path.GetFullPath(folder), listener.Handle, Option("updates") ?? Release.Latest);
        listener.AddHook((IntPtr _, int msg, IntPtr wParam, IntPtr lParam, ref bool handled) =>
        {
            if (msg == TrayIcon.Message) { controller.OnTray(wParam, lParam); handled = true; return 0; }
            if (msg == Native.WM_HOTKEY) { controller.OnHotKey(); handled = true; return 0; }
            if (msg == taskbarCreated) controller.OnTaskbarCreated();

            var reason = msg == taskbarCreated ? "TaskbarCreated"
                : msg == Native.WM_DISPLAYCHANGE ? "WM_DISPLAYCHANGE"
                : msg == Native.WM_DPICHANGED ? "WM_DPICHANGED"
                : msg == Native.WM_SETTINGCHANGE ? "WM_SETTINGCHANGE" : null;
            if (reason != null)
            {
                Log.Write($"message {reason}");
                app.Dispatcher.BeginInvoke(() => controller.Check(reason), DispatcherPriority.Background);
            }
            return IntPtr.Zero;
        });

        // Picks up changes in config.json, and everything on the desktop that comes without a message.
        var watchdog = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        watchdog.Tick += (_, _) => controller.Check("watchdog");

        ThreadPool.RegisterWaitForSingleObject(quit, (_, _) =>
        {
            app.Dispatcher.BeginInvoke(() => { Native.EndMenu(); app.Shutdown(); }); // an open menu would keep us running
            Thread.Sleep(3000);
            Log.Write("quit: forced"); // for example with an open message box
            Environment.Exit(0);
        }, null, -1, true);
        ThreadPool.RegisterWaitForSingleObject(again, (_, _) => app.Dispatcher.BeginInvoke(controller.OnStartedAgain), null, -1, false);
        app.Startup += (_, _) => { Log.Write("start"); controller.Start(); watchdog.Start(); };
        app.Run();
        Log.Write("quit");
        return 0;
    }
}
