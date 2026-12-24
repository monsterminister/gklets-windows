namespace Gklets;

/// <summary>
/// Finds the place between the wallpaper and the desktop icons.
///
/// Explorer only separates icons and wallpaper into two windows after Progman has
/// received the undocumented message 0x052C. Where they end up depends on Windows:
///
///   "raised"   Progman ─┬─ SHELLDLL_DefView (icons)
///                       ├─ «Gklets go here»
///                       └─ WorkerW (wallpaper)
///
///   "classic"  WorkerW ─── SHELLDLL_DefView (icons)
///              WorkerW ─── «Gklets go here»  (draws the wallpaper)
///              Progman
/// </summary>
internal sealed record DesktopLayer(string Kind, IntPtr Parent, IntPtr Icons, IntPtr Wallpaper)
{
    public static DesktopLayer? Find()
    {
        var progman = Native.FindWindow("Progman", null);
        if (progman == IntPtr.Zero) return null; // Explorer is not running (yet)

        if (Native.FindWindowEx(progman, IntPtr.Zero, "WorkerW", null) == IntPtr.Zero)
            Native.SendMessageTimeout(progman, 0x052C, 0xD, 0x1, 0, 1000, out _);

        var icons = Native.FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null);
        if (icons != IntPtr.Zero)
        {
            var wallpaper = Native.FindWindowEx(progman, IntPtr.Zero, "WorkerW", null);
            return new DesktopLayer("raised", progman, icons, wallpaper);
        }

        DesktopLayer? found = null;
        Native.EnumWindows((top, _) =>
        {
            var view = Native.FindWindowEx(top, IntPtr.Zero, "SHELLDLL_DefView", null);
            if (view == IntPtr.Zero) return true;
            var worker = Native.FindWindowEx(IntPtr.Zero, top, "WorkerW", null);
            if (worker != IntPtr.Zero) found = new DesktopLayer("classic", worker, view, IntPtr.Zero);
            return false;
        }, IntPtr.Zero);
        return found;
    }

    /// <summary>The window a Gklet has to be placed directly behind.</summary>
    public IntPtr InsertAfter => Kind == "raised" ? Icons : IntPtr.Zero;

    /// <summary>Is the window still a child of the desktop, below the icons and above the wallpaper?</summary>
    public bool Holds(IntPtr hwnd)
    {
        if (!Native.IsWindow(hwnd) || !Native.IsWindow(Parent) || Native.GetParent(hwnd) != Parent) return false;
        if (Kind != "raised") return true;

        bool iconsSeen = false;
        for (var w = Native.GetTopWindow(Parent); w != IntPtr.Zero; w = Native.GetWindow(w, Native.GW_HWNDNEXT))
        {
            if (w == Icons) iconsSeen = true;
            else if (w == Wallpaper) return false; // wallpaper comes first: it covers the Gklet
            else if (w == hwnd) return iconsSeen;
        }
        return false;
    }
}
