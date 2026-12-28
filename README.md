# Gklets for Windows

Shell output on the Windows desktop, behind the icons – the Windows counterpart of [Gklets for macOS](https://github.com/monsterminister/gklets). Every **Gklet** is a small desktop widget that shows the output of a PowerShell command and refreshes it at the interval you choose. No web views, no dependencies.

⬇️ [Download](https://github.com/monsterminister/gklets-windows/releases/latest) · 🧰 [More projects by Martin Schenk](https://monsterminister.github.io/)

**Early version.** The files are not signed yet, and Gklets has been tested in a Windows 11 VM and only briefly on one real PC. Reports are welcome as [issues](https://github.com/monsterminister/gklets-windows/issues).

## What works

- **Behind the desktop icons** – Gklets sit between wallpaper and icons, clicks go through to the desktop
- **One config file** – `%APPDATA%\Gklets\config.json`, JSON with comments, created with examples on first start. Changes are applied about 2 seconds after saving; mistakes are reported on the desktop while the last working configuration keeps running
- **Nine anchor points** – a Gklet keeps its place when the resolution changes
- **Tray icon** – click: show all Gklets for a moment; right-click: menu with edit mode and a switch for every Gklet
- **Peek** – `Ctrl+Alt+Win+Space` brings all Gklets in front of the windows: tap it for 2 seconds, or hold it as long as you like
- **Edit mode** – move Gklets with the mouse, resize them at the lower right corner, choose anchor and text alignment in a small panel. Saving changes only the values concerned; your comments and formatting in `config.json` stay
- **15 templates** – "New Gklet …" in edit mode offers clock and weather, calendar, system info, top processes, disks, battery, ping, world clock, countdown, the current song and more, each with a live preview; or enter your own command
- **Pictures** – a file or a web address, such as a webcam or the live view of the Earth
- **Size follows output** – a Gklet can grow and shrink with its text; its anchored edge stays in place
- **ANSI colors** – 16, 256 and RGB colors, bold, dim, italic, underlined, inverse
- **Start with Windows** – a switch in the menu, also offered by the installer
- **Update notice** – asks GitHub once a day for a newer release and tells you. Nothing is downloaded or installed by itself; `"checkForUpdates": false` in `config.json` turns it off
- **Quick refreshes** – one invisible PowerShell process runs all commands, a refresh takes some 20–80 ms instead of a second

The fields of a Gklet are described at the top of [`Defaults/config.json`](Defaults/config.json). They have the same names and meaning as on the Mac. Not supported yet: `onClick`, `aboveIcons`, `peekVeil` and `peekBackground`; these fields are ignored. Emoji are drawn in one color.

Windows hides new tray icons: click the arrow next to the clock and drag the Gklets icon (a little window with `>_`) onto the taskbar to keep it visible.

## Install

Download the installer from the [latest release](https://github.com/monsterminister/gklets-windows/releases/latest). `Gklets-Setup-VERSION-x64.exe` is for normal PCs, `…-arm64.exe` for ARM PCs. It installs for your user account only, without administrator rights. To update, run the new installer; it closes and replaces the running version. Your Gklets and settings in `%APPDATA%\Gklets` stay, and the uninstaller asks before it deletes them.

The files are not signed yet, so Windows warns about an unknown publisher: "More info" → "Run anyway".

For several PCs, without any window:

```
Gklets-Setup-VERSION-x64.exe /S /AUTOSTART
"%LOCALAPPDATA%\Programs\Gklets\Uninstall.exe" /S
```

`/AUTOSTART` turns on "Start with Windows". Run it as the user, not as SYSTEM. Exit code 0 means done, 2 not possible. The silent uninstaller keeps the settings.

There is also a ZIP that runs without installation: unpack it and start `Gklets.exe`.

## Details

### Scripts

On first start, Gklets puts five PowerShell scripts into `%APPDATA%\Gklets\scripts`: `clock.ps1`, `weather.ps1`, `calendar.ps1`, `sysinfo.ps1` and `now-playing.ps1`. Each lists its variants at the top, for example week numbers and Austrian public holidays in the calendar. Your changes stay: Gklets only adds files that are missing.

Besides the update notice, two scripts use the internet: `weather.ps1` asks wttr.in for the weather (the place is set at the top, "Wien" by default), `sysinfo.ps1` asks api.ipify.org for your external IP address.

If you edit a script with special characters, save it as "UTF-8 with BOM"; Windows PowerShell misreads it otherwise.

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
./release.sh            # installers, ZIPs and checksums in dist/release (needs makensis: brew install makensis)
```

## Run

```
Gklets.exe [--config FOLDER] [--log FILE] [--updates ADDRESS]
Gklets.exe --quit
```

`--updates` asks another address than GitHub for new releases, for testing. Starting Gklets a second time shows the running Gklets for a moment.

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

Windows versions that keep the icons in a separate top-level `WorkerW` ("classic" in `DesktopLayer.cs`) are handled, too; Windows 10 passed a short test.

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
| All 15 templates; calendar and weather with changed settings, weather without internet | works |
| New Gklet dialog: template, own command, invalid interval | works |
| Pictures: file, web, 6000×4000, rotated phone photo; broken, missing, 404, no connection | works, or shows the reason |
| Size follows output: growing, shrinking, dragging, switching off and on | works |
| Installer: new, update while running, locked files, silent, uninstall, x64 version on ARM | works, settings stay |
| Start with Windows, also after it was switched off in Task Manager | the entry is right (**not tested** with a real sign-in) |
| Update notice: new version, same version, no release, switched off | works (with a test server) |
| Quitting while a menu or a message is open | works |
| x64 build, including peek, edit mode and dialog | works (emulated on ARM64; real PC: see below) |
| 2940×1846 and 5120×2880 at 200 % scaling | works |
| Switching to another display size while running | works |
| Several monitors (also dragging between them) | **not tested** |
| Running for days | **not tested** (stable for 26 minutes) |

On a real x64 PC with Windows 10 Enterprise 2016 LTSB (build 14393), a short test:

| Test | Result |
|---|---|
| Installer | works |
| Gklets behind the icons, peek | works |
| 100 % and 150 % scaling | works |
| CPU load and "top cpu" | **no values**: this PC does not answer queries for performance counters; `sysinfo.ps1` leaves the line out |

Cost of the four default Gklets: about 2.4 % of one core and 200 MB private memory, 160 MB of it PowerShell. The Windows service that answers WMI queries is not included.

## Source

| File | Purpose |
|---|---|
| `Program.cs` | start, options, Windows messages |
| `Controller.cs` | loads and watches the config, manages the Gklets |
| `Config.cs`, `Anchor.cs` | config format, positions (tested by `test.sh`) |
| `ConfigPatcher.cs` | changes single values in the config as text (tested by `test.sh`) |
| `Template.cs` | reads the templates from the default config (tested by `test.sh`) |
| `NewGkletWindow.cs` | the dialog for new Gklets |
| `AnsiText.cs` | understands ANSI colors (tested by `test.sh`) |
| `Picture.cs` | loads pictures |
| `Gklet.cs` | one Gklet: window, refresh, self-repair, dragging |
| `Front.cs` | peek and edit mode |
| `FrontWindow.cs` | the windows in front of everything |
| `PositionPanel.cs` | the panel in edit mode |
| `TrayIcon.cs` | icon, menu, notifications |
| `Updates.cs`, `Release.cs` | update notice (`Release.cs` tested by `test.sh`) |
| `Autostart.cs` | "Start with Windows" |
| `HotKeySpec.cs` | reads the keyboard shortcut (tested by `test.sh`) |
| `TextRenderer.cs` | draws the text |
| `CompositionSurface.cs` | shows a transparent bitmap with DirectComposition |
| `DesktopLayer.cs` | finds the place between wallpaper and icons |
| `ShellHost.cs`, `ShellHost.ps1` | the PowerShell process behind all commands |
| `Native.cs` | Win32 declarations |

`Defaults/` holds the default config with all templates, the scripts and the sample picture. To add a template, add an entry to `Defaults/config.json`.

`setup.nsi` is the installer script. The version number is in `src/Gklets.csproj`; `release.sh` uses it everywhere.

## License

MIT
