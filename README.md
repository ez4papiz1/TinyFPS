# TinyFPS

A tiny FPS counter for Windows, built with Windows on ARM in mind. It shows the number in a corner of your game and nothing else.

It never touches the game. TinyFPS reads Windows' own frame events (ETW) itself, so there's nothing else to download. It counts every `Present()` call the game makes through DXGI (DirectX 10/11/12) or Direct3D 9, with a kernel-level fallback for OpenGL/Vulkan. A `Present()` call is the same in fullscreen, borderless and windowed mode, so the number is right in all three. The counter is drawn in a separate transparent window that the mouse goes straight through: no injection, no hooks, nothing that can crash the game.

## Features

- **FPS counter** in any corner of the game window, RTSS-style outlined digits.
- **Optional extras**, each off by default: a live **1% low**, a **frame-time graph**, **CPU and GPU usage** (the numbers match Task Manager), and **GPU temperature, clock, VRAM and power**.
- **OBS support**: writes the stats to a text file that an OBS text source can show, so they appear in recordings and streams.
- **Benchmarks**: press **Ctrl+Shift+F9** to record and again to stop. You get the average FPS, 1% low, 0.1% low and worst frame, plus a CSV of every frame.
- **Per-game layouts**: each game can have its own corner, offset and size.
- **Pick your game** from a list of apps that are drawing frames right now, instead of typing exe names.
- **Borderless windows**: makes a windowed game cover the screen, like the Borderless Gaming app.

## Install

Download **TinyFPS-Setup.exe** from the [Releases page](https://github.com/ez4papiz1/TinyFPS/releases), run it and approve the admin prompt. The installer:

- lets you pick the install folder (default `C:\Program Files\TinyFPS`)
- adds a Start menu shortcut and, if ticked, a desktop shortcut
- registers TinyFPS in **Settings > Apps > Installed apps**
- offers to open TinyFPS when it's done

A purple "FPS" icon appears in the tray. Double-click it for settings. TinyFPS asks for admin rights each time it starts, because Windows only lets admin apps read frame events. Tick **Start with Windows** in its settings to skip that prompt.

The setup file isn't code-signed, so Windows may show **"Windows protected your PC"** (SmartScreen). Click **More info > Run anyway**.

To update, run a newer TinyFPS-Setup.exe. It installs into the same folder and keeps your settings.

## Uninstall

Use **Settings > Apps > Installed apps > TinyFPS > Uninstall**, or run `Uninstall.exe` in the install folder. It closes TinyFPS and removes the program, its shortcuts, its Installed apps entry and the "Start with Windows" task. Your settings (`%APPDATA%\TinyFPS`) and benchmarks (`Documents\TinyFPS\Benchmarks`) are kept.

### Silent install and uninstall

For scripts and package managers:

| Command | Does |
|---|---|
| `TinyFPS-Setup.exe /silent` | Installs with no windows, into the default folder |
| `TinyFPS-Setup.exe /silent /dir="D:\Tools\TinyFPS"` | Same, into that folder |
| `TinyFPS-Setup.exe /silent /nodesktop` | Same, without a desktop shortcut |
| `Uninstall.exe /quiet` | Uninstalls with no questions or messages |

The setup exits with code 0 when the install worked. Problems are written to `%TEMP%\TinyFPS-Setup.log` or `%TEMP%\TinyFPS-Uninstall.log`. Both still ask for admin rights.

## Hotkeys

| Keys | Does |
|---|---|
| Ctrl+Shift+F10 | Hide / show the counter |
| Ctrl+Shift+F9 | Start / stop a benchmark |
| Ctrl+Shift+F11 | Make the active window borderless, or restore it |

## Settings

| Setting | What it does |
|---|---|
| Show counter for | **Only these games** (comma-separated exe names; **Pick...** lists apps drawing frames now) or **whatever app is in front** |
| Hide when the game isn't the active window | Counter disappears when you alt-tab out |
| Show | **FPS** (on), **1% low**, **Frame-time graph**, **CPU usage**, **GPU usage**, **GPU temperature**, **GPU clock**, **VRAM**, **GPU power**. Tick any combination |
| Layout for | Which layout the next three controls edit: **All games**, or one game. Changing a game's layout gives it its own; **Use All games layout** removes it |
| Position, Offset X / Y, Size | Corner of the game window, distance from the edges, and text size, in pixels |
| Font, Bold | Any installed font |
| Color / opacity | Text color and transparency |
| Dark outline | RTSS-style outline so the text stays readable on bright and dark scenes |
| Updates per second | How often the numbers refresh (default 10) |
| Averaging window (ms) | How much recent frame time the FPS covers. 0 = latest frame only; the default of 100 at 10 updates/sec counts every frame once, so stutters show immediately |
| Benchmarks folder | Where benchmark results go (default `Documents\TinyFPS\Benchmarks`) |
| OBS | Writes the stats to `Documents\TinyFPS\OBS stats.txt` for OBS (see below) |
| Start with Windows | Creates a scheduled task that starts TinyFPS at logon with admin rights, so there's no UAC prompt |

While the settings window is open and no game is showing, the counter shows sample values labelled **PREVIEW** in the layout you're editing, so you can see changes live. It disappears when you close settings.

## Benchmarks

Press **Ctrl+Shift+F9** while the counter is showing over your game. The counter shows **REC**. Press it again to stop, and a results card appears for a few seconds. Click the card to open the results folder.

| Number | Meaning |
|---|---|
| Average | Frames divided by time |
| 1% low | The average FPS of the slowest 1% of frames, the usual reviewer definition. It shows stutter that the average hides |
| 0.1% low | The same for the slowest 0.1%: the worst hitches |
| Worst frame | The longest single frame, in milliseconds |

Each run writes `<game> <date time>.csv` with every frame's time, and adds a row to `Summary.csv` for comparing runs.

## The extra lines

- **1% low** is the average FPS of the slowest 1% of frames in the last 10 seconds. It drops when the game stutters, even if the average FPS looks fine.
- **Frame-time graph** shows the last 2.5 seconds of frame times under the numbers, newest on the right. A flat line means smooth; each spike is a stutter, and its height is how long that frame took.
- **CPU** is whole-PC usage, measured the same way Task Manager's CPU graph is.
- **GPU** is the busiest GPU engine (usually 3D), added up across all apps, which is what Task Manager's GPU column shows.

- **GPU temperature, clock and power** come from the graphics driver:
  - **NVIDIA**: read through NVIDIA's own library that comes with the driver. Power is shown in **watts**.
  - **AMD, Intel, Qualcomm and others**: read through the same Windows interface Task Manager uses. Power is shown as a **percentage** of the GPU's power limit, because Windows doesn't report watts.
  - Shows **--** when the driver doesn't report a reading. That's common on older drivers, some integrated GPUs, and always in virtual machines.
- **VRAM** is the video memory in use, like Task Manager. For integrated GPUs, which have no memory of their own, it's the system memory the GPU is using.

CPU, GPU and the GPU readings are sampled once a second, and only while turned on.

## Showing the stats in OBS

The counter is its own window, so OBS's **Game Capture** doesn't see it. Instead, TinyFPS can write the stats to a text file that OBS displays itself:

1. In TinyFPS settings, tick **Write the stats to a text file for OBS** and click **Copy file path**.
2. In OBS, add a **Text (GDI+)** source, tick **Read from file**, and paste the path.
3. Style it however you like in OBS (font, color, outline).

It updates with the counter, goes blank when the counter hides, and works with any capture method. The graph isn't included, since it's a picture rather than text.

## Borderless windows

Open it from the tray menu: **Borderless windows...** It removes a window's title bar and frame and makes it cover the whole screen, so a game in **Windowed** mode looks fullscreen but alt-tabs instantly and keeps the counter visible.

- **Make borderless / Restore window**: pick a window from the list (or double-click it to toggle).
- **Always for this app**: from then on TinyFPS makes that game borderless about 2 seconds after its window appears, and re-applies it if the game puts its frame back.
- **Stretch to fill the screen**: on by default. Untick it to keep the game's own size and just center it.

Set the game to **Windowed** mode first. A game in exclusive fullscreen already has no frame, so there's nothing to remove.

## Fullscreen games

The FPS is measured the same way in every display mode. Drawing it on top is the only part that depends on the mode. In **Fullscreen**, Windows 10/11 normally keeps the desktop compositor running (fullscreen optimizations), so the counter shows. If a game takes true exclusive control of the screen, nothing outside the game can draw over it; the tray menu's status line says so. Switch that game to **Windowed** or borderless.

## Building from source

Double-click **build.bat**. It uses the C# compiler built into Windows (.NET Framework 4.x, nothing to install) and produces:

- `TinyFPS.exe`: the app itself, which also runs without installing
- `TinyFPS-Setup.exe`: the installer, with TinyFPS.exe, README.txt and LICENSE.txt built into it

| File | What it is |
|---|---|
| `TinyFPS.cs` | The app |
| `Setup.cs` | The installer; installed as `Uninstall.exe`, the same file acts as the uninstaller |
| `app.manifest`, `setup.manifest` | Ask Windows for admin rights and real (DPI-aware) pixel coordinates |
| `TinyFPS.ico` | App icon, used by the exes, tray, shortcuts and Installed apps |
| `tools/MakeIcon.cs` | Generates `TinyFPS.ico`. To change the icon, edit it, then compile and run it with the output paths: `csc /reference:System.Drawing.dll tools\MakeIcon.cs` then `MakeIcon.exe TinyFPS.ico preview.png` |
| `README.txt` | User guide installed next to TinyFPS.exe (tray menu > Help) |
| `LICENSE.txt` | GPL-3.0 license, also installed |
| `test.bat`, `tests/` | Unit tests and the small test runner they use (see below) |
| `.github/workflows/build.yml` | GitHub Actions: builds and tests on every push, and attaches the installer to each release |

## Tests

Double-click **test.bat** to build and run the tests. Like the app, they need nothing installed: `tests/TestKit.cs` is a tiny test runner built with the same compiler. Run `test.bat Overlay` to run only tests whose name contains "Overlay".

- `tests/AppTests.cs` covers settings, per-game layouts, FPS and 1% low maths, swap-chain picking, benchmarks, the overlay's rendering, the OBS file and the settings window.
- `tests/SetupTests.cs` covers when the uninstaller may remove the install folder, and that the installer carries its files.
- `tests/SystemTests.cs` runs the real thing: installs `TinyFPS-Setup.exe` silently into a temporary folder, checks the files, shortcuts and Installed apps entry, uninstalls and checks everything is gone. It also draws real DirectX frames at 50 FPS and checks TinyFPS's frame reader counts them right. These need admin rights, so locally they show as SKIP unless you run `test.bat` as administrator (after `build.bat`). They also skip if TinyFPS is installed or running, so they never touch your own install.

GitHub Actions builds and tests TinyFPS on every push to `master` and every pull request; the run's page under **Actions** shows the results and has the exes to download. GitHub's machines run as admin, so every run includes the system tests too. When a release is published, the tests run before the installer is attached, so a release with failing tests gets no installer.

## License

GNU General Public License v3.0 or later. See [LICENSE.txt](LICENSE.txt).

You're free to use, study, change and share TinyFPS. If you share it or a modified version, you must make the source code available under the same license.
