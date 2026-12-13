TinyFPS 1.1.0
=============

A tiny FPS counter for Windows. It shows the number in a corner of your game and
nothing else. It never touches the game: it reads Windows' own frame timing and
draws in a separate, click-through window on top.

https://github.com/ez4papiz1/TinyFPS


GETTING STARTED
---------------
TinyFPS lives in the system tray, next to the clock (look for the purple "FPS" icon).
Double-click the icon for settings, right-click it for the menu.

By default it shows FPS only for ck3.exe. In Settings, type your game's exe name
under "Show counter for", or start the game and click "Pick..." to choose it from the
apps that are drawing frames right now. Or choose "Whatever app is in front".

TinyFPS asks for administrator rights when it starts, because Windows only lets
admin apps read frame timing. Tick "Start with Windows" in Settings and it starts
at logon without asking.


HOTKEYS
-------
Ctrl+Shift+F10   Hide / show the counter
Ctrl+Shift+F9    Start / stop a benchmark
Ctrl+Shift+F11   Make the active window borderless (or restore it)


WHAT IT CAN SHOW
----------------
In Settings > Show, tick any of:
  FPS                frames per second of the game (on by default)
  1% low             average FPS of the slowest 1% of frames in the last 10
                     seconds: drops when the game stutters
  Frame-time graph   the last 2.5 seconds of frame times; spikes are stutters
  CPU usage          whole-PC CPU usage, the same number Task Manager shows
  GPU usage          the busiest GPU engine, the same number Task Manager shows
  GPU temperature    from the graphics driver
  GPU clock          the GPU's core clock, from the graphics driver
  VRAM               video memory in use (system memory for integrated GPUs)
  GPU power          watts on NVIDIA; a percentage of the GPU's power limit on
                     other GPUs, because Windows doesn't report watts for them

Temperature, clock and power show "--" when the graphics driver doesn't report
them: common on older drivers and integrated GPUs, and always in virtual machines.


OBS (RECORDING AND STREAMING)
-----------------------------
OBS's Game Capture can't see the counter, because it's a separate window. Instead:
1. In Settings, tick "Write the stats to a text file for OBS" and click
   "Copy file path".
2. In OBS, add a "Text (GDI+)" source, tick "Read from file" and paste the path.
The text updates with the counter and goes blank when the counter hides.


PER-GAME LAYOUTS
----------------
Settings > "Layout for" picks which layout the Position, Offset and Size controls
change. "All games" is the default. Pick a game and change anything to give that
game its own layout; "Use All games layout" removes it again.


BENCHMARKS
----------
Press Ctrl+Shift+F9 in the game to start recording; the counter shows "REC".
Press it again to stop. A results card shows for a few seconds:

  Average       frames divided by time
  1% low        average FPS of the slowest 1% of frames: shows stutter
  0.1% low      the same for the slowest 0.1%: shows the worst hitches
  Worst frame   the longest single frame, in milliseconds

Every run is saved in Documents\TinyFPS\Benchmarks (you can change the folder in
Settings):
  <game> <date time>.csv   every frame of the run (open it in Excel)
  Summary.csv              one line per run, to compare runs


BORDERLESS WINDOWS
------------------
Tray menu > Borderless windows... removes a windowed game's frame and stretches it
over the screen, so it looks fullscreen but alt-tabs instantly and keeps the
counter visible. Set the game itself to Windowed mode first.


FULLSCREEN GAMES
----------------
The FPS is measured correctly in every display mode. If the counter doesn't appear
over a game in Fullscreen mode, the game is using exclusive fullscreen, where
Windows lets nothing draw on top (the tray menu's status line says so). Switch the
game to Windowed or Borderless.


FILES
-----
Program      the folder TinyFPS is installed in (TinyFPS.exe, Uninstall.exe)
Settings     %APPDATA%\TinyFPS\settings.ini
Benchmarks   Documents\TinyFPS\Benchmarks


UNINSTALL
---------
Settings > Apps > Installed apps > TinyFPS > Uninstall, or run Uninstall.exe in
this folder. Your settings and benchmarks are kept.


LICENSE
-------
TinyFPS is free software under the GNU General Public License v3.0 or later
(see LICENSE.txt). It comes with no warranty. The source code is at
https://github.com/ez4papiz1/TinyFPS
