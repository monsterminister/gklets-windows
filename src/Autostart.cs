using Microsoft.Win32;

namespace Gklets;

/// <summary>"Start with Windows": the usual Run entry of the user. The installer writes the same one.</summary>
internal static class Autostart
{
    private const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run", Name = "Gklets";
    /// <summary>Here Windows remembers what was switched off in Task Manager or Settings: the first byte is odd then.</summary>
    private const string Approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

    private static string Command => $"\"{Environment.ProcessPath}\"";

    public static bool Enabled
    {
        get
        {
            using var run = Registry.CurrentUser.OpenSubKey(Run);
            using var approved = Registry.CurrentUser.OpenSubKey(Approved);
            return string.Equals(run?.GetValue(Name) as string, Command, StringComparison.OrdinalIgnoreCase)
                && !(approved?.GetValue(Name) is byte[] { Length: > 0 } state && state[0] % 2 == 1);
        }
        set
        {
            using var run = Registry.CurrentUser.CreateSubKey(Run);
            using var approved = Registry.CurrentUser.CreateSubKey(Approved);
            if (value) run.SetValue(Name, Command); else run.DeleteValue(Name, false);
            approved.DeleteValue(Name, false);
            Log.Write($"autostart: {value}");
        }
    }
}
