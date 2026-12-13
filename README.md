# TinyFPS

A tiny FPS counter for Windows, built with Windows on ARM in mind. It shows the number in a corner of your game and nothing else.

It never touches the game. TinyFPS reads Windows' own frame events (ETW) itself, so there's nothing else to download. It counts every `Present()` call the game makes through DXGI (DirectX 10/11/12) or Direct3D 9, with a kernel-level fallback for OpenGL/Vulkan. A `Present()` call is the same in fullscreen, borderless and windowed mode, so the number is right in all three. The counter is drawn in a separate transparent window that the mouse goes straight through: no injection, no hooks, nothing that can crash the game.

## Features

- **FPS counter** in any corner of the game window, RTSS-style outlined digits.
- **CPU and GPU usage** lines (off by default). The numbers match Task Manager.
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
| Show | **FPS** (on), **CPU usage**, **GPU usage**. Tick any combination |
| Layout for | Which layout the next three controls edit: **All games**, or one game. Changing a game's layout gives it its own; **Use All games layout** removes it |
| Position, Offset X / Y, Size | Corner of the game window, distance from the edges, and text size, in pixels |
| Font, Bold | Any installed font |
| Color / opacity | Text color and transparency |
| Dark outline | RTSS-style outline so the text stays readable on bright and dark scenes |
| Updates per second | How often the numbers refresh (default 10) |
| Averaging window (ms) | How much recent frame time the FPS covers. 0 = latest frame only; the default of 100 at 10 updates/sec counts every frame once, so stutters show immediately |
| Benchmarks folder | Where benchmark results go (default `Documents\TinyFPS\Benchmarks`) |
| Start with Windows | Creates a scheduled task that starts TinyFPS at logon with admin rights, so there's no UAC prompt |

While the settings window is open, the counter shows sample values in the layout you're editing, so you can see changes live.

## Benchmarks

Press **Ctrl+Shift+F9** while the counter is showing over your game. The counter shows **REC**. Press it again to stop, and a results card appears for a few seconds. Click the card to open the results folder.

| Number | Meaning |
|---|---|
| Average | Frames divided by time |
| 1% low | The average FPS of the slowest 1% of frames, the usual reviewer definition. It shows stutter that the average hides |
| 0.1% low | The same for the slowest 0.1%: the worst hitches |
| Worst frame | The longest single frame, in milliseconds |

Each run writes `<game> <date time>.csv` with every frame's time, and adds a row to `Summary.csv` for comparing runs.

## CPU and GPU usage

- **CPU** is whole-PC usage, measured the same way Task Manager's CPU graph is.
- **GPU** is the busiest GPU engine (usually 3D), added up across all apps, which is what Task Manager's GPU column shows.

They're sampled once a second, and only while turned on.

## Borderless windows

Open it from the tray menu: **Borderless windows...** It removes a window's title bar and frame and makes it cover the whole screen, so a game in **Windowed** mode looks fullscreen but alt-tabs instantly and keeps the counter visible.

- **Make borderless / Restore window**: pick a window from the list (or double-click it to toggle).
- **Always for this app**: from then on TinyFPS makes that game borderless about 2 seconds after its window appears, and re-applies it if the game puts its frame back.
- **Stretch to fill the screen**: on by default. Untick it to keep the game's own size and just center it.

Set the game to **Windowed** mode first. A game in exclusive fullscreen already has no frame, so there's nothing to remove.

## Fullscreen games

The FPS is measured the same way in every display mode. Drawing it on top is the only part that depends on the mode. In **Fullscreen**, Windows 10/11 normally keeps the desktop compositor running (fullscreen optimizations), so the counter shows. If a game takes true exclusive control of the screen, nothing outside the game can draw over it; the tray menu's status line says so. Switch that game to **Windowed** or borderless.

## About the RTSS font

RTSS's default font is RivaTuner's own built-in vector font, so no other app can use it. The closest match is **Unispace**, the font most people pick in RTSS/Afterburner. TinyFPS uses Unispace automatically if it's installed; otherwise it falls back to Consolas Bold, which looks very similar with the outline on.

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
| `.github/workflows/build.yml` | GitHub Actions: builds on every push and attaches the installer to each release |

GitHub builds TinyFPS on every push to `master` and every pull request; the exes are downloadable from that run's page under **Actions**.

### Releasing a new version

1. Bump the version: `Version` in `Setup.cs`, the `AssemblyVersion` / `AssemblyFileVersion` lines in both `.cs` files, and the first line of `README.txt`.
2. Commit and push to `master`.
3. On GitHub, **Releases > Draft a new release**, create a tag matching the version (for 1.2.0, tag `v1.2.0`), write the notes and **Publish release**. Don't attach anything.
4. GitHub Actions builds `TinyFPS-Setup.exe` from that tag and attaches it to the release within a couple of minutes. If the tag doesn't match the version in the code, the build fails and nothing is attached, so a mislabelled installer never goes out.

To rebuild the installer on an existing release, point its tag at a newer commit (`git tag -f v1.1.0` then `git push -f origin v1.1.0`). GitHub Actions builds from the moved tag and replaces the release's installer.

## License

GNU General Public License v3.0 or later. See [LICENSE.txt](LICENSE.txt).

You're free to use, study, change and share TinyFPS. If you share it or a modified version, you must make the source code available under the same license.
