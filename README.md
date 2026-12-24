# Gklets for Windows – prototype

Shell output on the Windows desktop, behind the icons. This is the first technical prototype of a Windows version of [Gklets](https://github.com/monsterminister/gklets). It answers one question only: can a Gklet reliably sit **between the wallpaper and the desktop icons** on Windows 11?

**Yes** – tested on Windows 11 26H2 (build 26300, ARM64, in a Parallels VM). It shows a single Gklet with the output of a PowerShell command; there is no config file, tray icon or edit mode yet.

## How it works

1. Send the undocumented message `0x052C` to Explorer's `Progman` window. Explorer then keeps the wallpaper in a window of its own.
2. Create a child window of `Progman`, directly behind the icons:

   ```
   Progman
   ├─ SHELLDLL_DefView   icons
   ├─ Gklet              our window
   └─ WorkerW            wallpaper
   ```
3. Draw the text with WPF into a bitmap and show it with **DirectComposition**.

Step 3 is the catch. The window has to be transparent per pixel, and the usual ways do not work inside the desktop:

| Technique | Result inside the desktop |
|---|---|
| Transparent WPF window, `UpdateLayeredWindow` | invisible, although every call succeeds |
| Plain child window (GDI, opaque WPF) | invisible |
| `SetLayeredWindowAttributes`, opaque | visible, no transparency |
| `SetLayeredWindowAttributes` with a color key | visible, only fully transparent or fully opaque pixels |
| DirectComposition | **visible, real transparency** |

Windows versions that keep the icons in a separate top-level `WorkerW` ("classic" in `DesktopLayer.cs`) are handled in the code, but **not tested**.

## Test results

| Test | Result |
|---|---|
| Icons and their labels above the Gklet, clicks go to the desktop | works |
| Not in the taskbar, not in Alt+Tab | works |
| Win+D, twice | stays in place |
| Explorer killed and restarted | back after 1.4 s, found by the 2 s watchdog |
| Other wallpaper, no wallpaper | stays in place |
| Resolution 1920×1200, 1280×800 and back | follows its screen edge |
| Frozen Gklets process | desktop stays responsive |
| Killed Gklets process | window disappears, nothing left behind |
| Command timeout, no console window, single instance | works |
| x64 build | works (emulated on ARM64; not tested on a real x64 PC) |
| Changing the DPI scaling | **not tested** |
| Several monitors | **not tested** |

Cost: 0.8 % of one core, 27 MB private memory. The expensive part is starting PowerShell for every refresh: about 1 s, and 1.5 s of CPU time per call.

## Build

Needs the .NET 10 SDK; builds on macOS, Linux and Windows.

```
./build.sh              # dist/win-x64 and dist/win-arm64, self-contained
./build.sh win-arm64    # only one of them
```

## Run

```
Gklets.exe [--command PS] [--interval S] [--timeout S] [--rect X,Y,W,H] [--log FILE]
Gklets.exe --quit
```

Negative `X`/`Y` count from the right/bottom edge of the work area.

## Source

| File | Purpose |
|---|---|
| `Program.cs` | start, options, watchdog, refresh loop |
| `DesktopLayer.cs` | finds the place between wallpaper and icons |
| `Gklet.cs` | the window: position, drawing, self-repair |
| `CompositionSurface.cs` | shows a transparent bitmap with DirectComposition |
| `CommandRunner.cs` | PowerShell in the background, with timeout |
| `Native.cs` | Win32 declarations |

## License

MIT
