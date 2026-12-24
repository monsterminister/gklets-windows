# Gklets for Windows

Shell output on the Windows desktop, behind the icons – the Windows counterpart of [Gklets for macOS](https://github.com/monsterminister/gklets). Every **Gklet** is a small desktop widget that shows the output of a PowerShell command and refreshes it at the interval you choose. No web views, no dependencies.

**Early development version.** Stages 1 and 2 are done: config file, any number of Gklets, nine anchor points, tray icon, peek and edit mode. Templates, pictures, a dialog for new Gklets and an installer are still missing.

## What works

- **Behind the desktop icons** – Gklets sit between wallpaper and icons, clicks go through to the desktop
- **One config file** – `%APPDATA%\Gklets\config.json`, JSON with comments, created with examples on first start. Changes are applied about 2 seconds after saving; mistakes are reported on the desktop while the last working configuration keeps running
- **Nine anchor points** – a Gklet keeps its place when the resolution changes
- **Tray icon** – click: show all Gklets for a moment; right-click: menu with edit mode and a switch for every Gklet
- **Peek** – `Ctrl+Alt+Win+Space` brings all Gklets in front of the windows: tap it for 2 seconds, or hold it as long as you like
- **Edit mode** – move Gklets with the mouse, resize them at the lower right corner, choose anchor and text alignment in a small panel. Saving changes only the values concerned; your comments and formatting in `config.json` stay
- **Quick refreshes** – one invisible PowerShell process runs all commands, a refresh takes some 20–80 ms instead of a second

The fields of a Gklet are described at the top of [`Defaults/config.json`](Defaults/config.json). They have the same names and meaning as on the Mac. Not supported yet: `type`/`path` (pictures), `onClick`, `aboveIcons`, `autoSize`, ANSI colors, `peekVeil` and `peekBackground`; these fields are ignored.

Windows hides new tray icons: click the arrow next to the clock and drag the Gklets icon (a little window with `>_`) onto the taskbar to keep it visible.

### How commands run

- Up to four commands run at the same time, each with its own variables. Environment variables (`$env:…`) are shared by all.
- Commands start in your user folder. They cannot ask for input.
- Commands that exceed their `timeout` are stopped, including programs they started. If a command cannot be stopped, the PowerShell process is replaced.
- Errors and `Write-Host` are shown, too.

## Build

Needs the .NET 10 SDK; builds on macOS, Linux and Windows.

```
./build.sh              # dist/win-x64 and dist/win-arm64, self-contained
./build.sh win-arm64    # only one of them
./test.sh               # tests for everything that does not need Windows
```

## Run

```
Gklets.exe [--config FOLDER] [--log FILE]
Gklets.exe --quit
```

## How it gets behind the icons

1. Send the undocumented message `0x052C` to Explorer's `Progman` window. Explorer then keeps the wallpaper in a window of its own.
2. Create a child window of `Progman`, directly behind the icons:

   ```
   Progman
   ├─ SHELLDLL_DefView   icons
   ├─ Gklet, Gklet, …    our windows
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

## In front of the windows

Peek and edit mode do not touch the windows on the desktop. Every Gklet gets a second, normal top-level window that is always on top, and every display a dark veil behind them. These windows never take the focus. The same bitmap and DirectComposition are used, so a Gklet looks identical in both places.

## Tested

On Windows 11 26H2 (build 26300, ARM64) in a Parallels VM:

| Test | Result |
|---|---|
| Icons above Gklets, clicks go to the desktop, not in taskbar or Alt+Tab | works (prototype) |
| Win+D, other or no wallpaper, other resolutions | works (prototype) |
| Frozen Gklets process | desktop stays responsive (prototype) |
| Nine anchor points, live changes, broken or deleted config | works |
| Explorer killed and restarted | all Gklets come back by themselves |
| Timeout, commands that cannot be stopped, killed PowerShell process | works |
| Gklets killed | windows and PowerShell process disappear |
| Peek: tap, hold, tap again, click on icon or veil | works |
| Edit mode: move, resize, anchor, alignment, Esc, close button | works |
| Saving: comments and formatting kept; file changed by someone else, write-protected or broken | works, nothing is overwritten |
| Explorer restarted while editing | works, tray icon comes back |
| Invalid shortcut, or one that is already taken | reported with a notification |
| 30 peeks in a row | no growing memory or handles |
| x64 build | stage 1 works (emulated on ARM64); stage 2 only built; not tested on a real x64 PC |
| 2940×1846 and 5120×2880 at 200 % scaling | works |
| Switching to another display size while running | works |
| Other scaling than 200 %, several monitors (also dragging between them) | **not tested** (Parallels controls the scaling of the VM) |
| Running for days | **not tested** (stable for 26 minutes) |

Cost of the four example Gklets: about 2.3 % of one core and 170 MB private memory, 130 MB of it PowerShell.

## Source

| File | Purpose |
|---|---|
| `Program.cs` | start, options, Windows messages |
| `Controller.cs` | loads and watches the config, manages the Gklets |
| `Config.cs`, `Anchor.cs` | config format, positions (tested by `test.sh`) |
| `ConfigPatcher.cs` | changes single values in the config as text (tested by `test.sh`) |
| `Gklet.cs` | one Gklet: window, refresh, self-repair, dragging |
| `Front.cs` | peek and edit mode |
| `FrontWindow.cs` | the windows in front of everything |
| `PositionPanel.cs` | the panel in edit mode |
| `TrayIcon.cs` | icon, menu, notifications |
| `HotKeySpec.cs` | reads the keyboard shortcut (tested by `test.sh`) |
| `TextRenderer.cs` | draws the text |
| `CompositionSurface.cs` | shows a transparent bitmap with DirectComposition |
| `DesktopLayer.cs` | finds the place between wallpaper and icons |
| `ShellHost.cs`, `ShellHost.ps1` | the PowerShell process behind all commands |
| `Native.cs` | Win32 declarations |

## License

MIT
