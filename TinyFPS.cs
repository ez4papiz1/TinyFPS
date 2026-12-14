// TinyFPS - a minimal, click-through FPS counter for Windows (incl. Windows on ARM).
//
// It never touches the game: frame data comes from Windows' own ETW "Present"
// events, read in-process (no PresentMon), and the number is drawn in a separate,
// transparent, click-through, always-on-top window.
//
// Written for the C# 5 compiler that ships with .NET Framework 4.x (csc.exe),
// so it builds on any Windows machine without installing an SDK. See build.bat.
//
// Copyright (C) 2026 ez4papiz1. Licensed under the GNU General Public License v3.0
// or (at your option) any later version. See LICENSE.txt.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("TinyFPS")]
[assembly: System.Reflection.AssemblyProduct("TinyFPS")]
[assembly: System.Reflection.AssemblyVersion("1.2.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.2.0.0")]

namespace TinyFps
{
    static class Program
    {
        [STAThread]
        static void Main()
        {
            bool created;
            using (var mutex = new Mutex(true, "TinyFPS_SingleInstance_Mutex", out created))
            {
                if (!created)
                {
                    MessageBox.Show("TinyFPS is already running. Look for its icon in the system tray.", "TinyFPS");
                    return;
                }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new TrayApp());
                GC.KeepAlive(mutex);
            }
        }
    }

    // ------------------------------------------------------------------ helpers

    static class Clock
    {
        static readonly Stopwatch sw = Stopwatch.StartNew();
        public static long Now { get { return sw.ElapsedMilliseconds; } }
    }

    static class Native
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct POINT { public int X, Y; public POINT(int x, int y) { X = x; Y = y; } }

        [StructLayout(LayoutKind.Sequential)]
        public struct SIZE { public int CX, CY; public SIZE(int cx, int cy) { CX = cx; CY = cy; } }

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        public struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize,
            IntPtr hdcSrc, ref POINT pprSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);

        [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr hDC);
        [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr hdc);
        [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr hDC, IntPtr hObject);
        [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr hObject);

        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
        [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr hWnd, out RECT rect);
        [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr hWnd, ref POINT pt);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll")]
        public static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint mods, uint vk);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr hWnd, int id);
        [DllImport("shell32.dll")] public static extern int SHQueryUserNotificationState(out int state);

        public static int ForegroundPid()
        {
            IntPtr fg = GetForegroundWindow();
            if (fg == IntPtr.Zero) return -1;
            uint pid;
            GetWindowThreadProcessId(fg, out pid);
            return (int)pid;
        }
    }

    // ----------------------------------------------------------------- settings

    enum Corner { TopLeft, TopRight, BottomLeft, BottomRight }

    // Where and how big the counter is. Each game can have its own; the rest use the global one.
    class Layout
    {
        public Corner Position;
        public int OffsetX, OffsetY;
        public float FontSize;

        public Layout Clone() { return (Layout)MemberwiseClone(); }

        public override string ToString()
        {
            return string.Join(",", Position, OffsetX.ToString(CultureInfo.InvariantCulture),
                OffsetY.ToString(CultureInfo.InvariantCulture), FontSize.ToString(CultureInfo.InvariantCulture));
        }

        public static Layout Parse(string v)
        {
            string[] p = v.Split(',');
            Layout l = new Layout();
            int x, y; float size;
            if (p.Length != 4 || !Enum.TryParse(p[0].Trim(), out l.Position)
                || !int.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out x)
                || !int.TryParse(p[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out y)
                || !float.TryParse(p[3], NumberStyles.Float, CultureInfo.InvariantCulture, out size)) return null;
            l.OffsetX = Math.Max(0, Math.Min(5000, x));
            l.OffsetY = Math.Max(0, Math.Min(5000, y));
            l.FontSize = Math.Max(6f, Math.Min(400f, size));
            return l;
        }
    }

    class Settings
    {
        public Corner Position = Corner.TopLeft;
        public int OffsetX = 20;
        public int OffsetY = 20;
        public string FontName = "";          // empty = automatic (Unispace if installed, else Consolas)
        public float FontSize = 40f;          // pixels
        public bool Bold = true;
        public Color TextColor = Color.White;
        public int OpacityPercent = 100;
        public bool Outline = true;
        public bool ForegroundMode = false;   // false = only the listed apps
        public string Apps = "ck3.exe";
        public bool HideWhenNotActive = true;
        public int UpdatesPerSecond = 10;
        public int AveragingMs = 100;          // 0 = latest frame only
        public bool ShowFps = true;
        public bool ShowCpu = false;            // whole-PC CPU usage, like Task Manager
        public bool ShowGpu = false;            // busiest GPU engine, like Task Manager
        public bool ShowGpuTemp = false;        // GPU temperature, if the driver reports it
        public bool ShowGpuClock = false;       // GPU core clock, if the driver reports it
        public bool ShowVram = false;           // video memory in use
        public bool ShowGpuPower = false;       // GPU power: watts on NVIDIA, % of its limit elsewhere
        public bool ShowLow1 = false;           // live 1% low over the last 10 s
        public bool ShowGraph = false;          // frame-time graph under the numbers
        public bool ObsOutput = false;          // write the shown stats to a text file OBS can display
        public string BenchmarkFolder = "";     // empty = Documents\TinyFPS\Benchmarks
        public Dictionary<string, Layout> Layouts = new Dictionary<string, Layout>(StringComparer.OrdinalIgnoreCase);   // exe -> own layout
        public string BorderlessApps = "";      // exe names made borderless automatically
        public bool BorderlessFill = true;      // true = stretch to the monitor, false = keep size and center

        public static string Folder
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TinyFPS"); }
        }

        public static string FilePath { get { return Path.Combine(Folder, "settings.ini"); } }

        // What OBS's "Text (GDI+)" source reads when "Read from file" points at it.
        public static string ObsFile
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "TinyFPS", "OBS stats.txt"); }
        }

        public string BenchmarkDir
        {
            get
            {
                return BenchmarkFolder.Length > 0 ? BenchmarkFolder
                    : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "TinyFPS", "Benchmarks");
            }
        }

        public Settings Clone()
        {
            var s = (Settings)MemberwiseClone();
            s.Layouts = new Dictionary<string, Layout>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in Layouts) s.Layouts[kv.Key] = kv.Value.Clone();
            return s;
        }

        public Layout GlobalLayout()
        {
            var l = new Layout();
            l.Position = Position;
            l.OffsetX = OffsetX;
            l.OffsetY = OffsetY;
            l.FontSize = FontSize;
            return l;
        }

        // The layout for this game: its own if it has one, else the global one.
        public Layout LayoutFor(string exe)
        {
            Layout l;
            return !string.IsNullOrEmpty(exe) && Layouts.TryGetValue(exe, out l) ? l : GlobalLayout();
        }

        public List<string> AppList() { return ExeList(Apps); }

        public List<string> BorderlessList() { return ExeList(BorderlessApps); }

        // Copies everything except the borderless settings (those are owned by the Borderless window).
        public void CopyCounterFrom(Settings o)
        {
            foreach (var f in typeof(Settings).GetFields())
                if (!f.Name.StartsWith("Borderless", StringComparison.Ordinal)) f.SetValue(this, f.GetValue(o));
        }

        public static List<string> ExeList(string text)
        {
            var list = new List<string>();
            foreach (string raw in (text ?? "").Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string a = raw.Trim().Trim('"');
                if (a.Length == 0) continue;
                if (!a.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) a += ".exe";
                list.Add(a);
            }
            return list;
        }

        public static Settings Load() { return Load(FilePath); }

        public static Settings Load(string path)
        {
            var s = new Settings();
            try
            {
                if (!File.Exists(path)) return s;
                foreach (string line in File.ReadAllLines(path))
                {
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = line.Substring(0, eq).Trim();
                    string v = line.Substring(eq + 1).Trim();
                    if (k.StartsWith("Layout.", StringComparison.Ordinal))
                    {
                        Layout l = Layout.Parse(v);
                        if (l != null && k.Length > 7) s.Layouts[k.Substring(7)] = l;
                        continue;
                    }
                    switch (k)
                    {
                        case "Position": Corner c; if (Enum.TryParse(v, out c)) s.Position = c; break;
                        case "OffsetX": s.OffsetX = ParseInt(v, s.OffsetX); break;
                        case "OffsetY": s.OffsetY = ParseInt(v, s.OffsetY); break;
                        case "FontName": s.FontName = v; break;
                        case "FontSize": s.FontSize = ParseFloat(v, s.FontSize); break;
                        case "Bold": s.Bold = ParseBool(v, s.Bold); break;
                        case "Color": s.TextColor = ParseColor(v, s.TextColor); break;
                        case "Opacity": s.OpacityPercent = ParseInt(v, s.OpacityPercent); break;
                        case "Outline": s.Outline = ParseBool(v, s.Outline); break;
                        case "ForegroundMode": s.ForegroundMode = ParseBool(v, s.ForegroundMode); break;
                        case "Apps": s.Apps = v; break;
                        case "HideWhenNotActive": s.HideWhenNotActive = ParseBool(v, s.HideWhenNotActive); break;
                        case "UpdatesPerSecond": s.UpdatesPerSecond = ParseInt(v, s.UpdatesPerSecond); break;
                        case "AveragingMs": s.AveragingMs = ParseInt(v, s.AveragingMs); break;
                        case "ShowFps": s.ShowFps = ParseBool(v, s.ShowFps); break;
                        case "ShowCpu": s.ShowCpu = ParseBool(v, s.ShowCpu); break;
                        case "ShowGpu": s.ShowGpu = ParseBool(v, s.ShowGpu); break;
                        case "ShowGpuTemp": s.ShowGpuTemp = ParseBool(v, s.ShowGpuTemp); break;
                        case "ShowGpuClock": s.ShowGpuClock = ParseBool(v, s.ShowGpuClock); break;
                        case "ShowVram": s.ShowVram = ParseBool(v, s.ShowVram); break;
                        case "ShowGpuPower": s.ShowGpuPower = ParseBool(v, s.ShowGpuPower); break;
                        case "ShowLow1": s.ShowLow1 = ParseBool(v, s.ShowLow1); break;
                        case "ShowGraph": s.ShowGraph = ParseBool(v, s.ShowGraph); break;
                        case "ObsOutput": s.ObsOutput = ParseBool(v, s.ObsOutput); break;
                        case "BenchmarkFolder": s.BenchmarkFolder = v; break;
                        case "BorderlessApps": s.BorderlessApps = v; break;
                        case "BorderlessFill": s.BorderlessFill = ParseBool(v, s.BorderlessFill); break;
                    }
                }
            }
            catch { /* unreadable settings: fall back to defaults */ }
            s.Clamp();
            return s;
        }

        public void Clamp()
        {
            OffsetX = Math.Max(0, Math.Min(5000, OffsetX));
            OffsetY = Math.Max(0, Math.Min(5000, OffsetY));
            FontSize = Math.Max(6f, Math.Min(400f, FontSize));
            OpacityPercent = Math.Max(5, Math.Min(100, OpacityPercent));
            UpdatesPerSecond = Math.Max(1, Math.Min(30, UpdatesPerSecond));
            AveragingMs = Math.Max(0, Math.Min(2000, AveragingMs));
        }

        public void Save() { Save(FilePath); }

        public void Save(string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var sb = new StringBuilder();
            sb.AppendLine("Position=" + Position);
            sb.AppendLine("OffsetX=" + OffsetX.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("OffsetY=" + OffsetY.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("FontName=" + FontName);
            sb.AppendLine("FontSize=" + FontSize.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("Bold=" + Bold);
            sb.AppendLine("Color=" + string.Format("#{0:X2}{1:X2}{2:X2}", TextColor.R, TextColor.G, TextColor.B));
            sb.AppendLine("Opacity=" + OpacityPercent.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("Outline=" + Outline);
            sb.AppendLine("ForegroundMode=" + ForegroundMode);
            sb.AppendLine("Apps=" + Apps);
            sb.AppendLine("HideWhenNotActive=" + HideWhenNotActive);
            sb.AppendLine("UpdatesPerSecond=" + UpdatesPerSecond.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("AveragingMs=" + AveragingMs.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("ShowFps=" + ShowFps);
            sb.AppendLine("ShowCpu=" + ShowCpu);
            sb.AppendLine("ShowGpu=" + ShowGpu);
            sb.AppendLine("ShowGpuTemp=" + ShowGpuTemp);
            sb.AppendLine("ShowGpuClock=" + ShowGpuClock);
            sb.AppendLine("ShowVram=" + ShowVram);
            sb.AppendLine("ShowGpuPower=" + ShowGpuPower);
            sb.AppendLine("ShowLow1=" + ShowLow1);
            sb.AppendLine("ShowGraph=" + ShowGraph);
            sb.AppendLine("ObsOutput=" + ObsOutput);
            sb.AppendLine("BenchmarkFolder=" + BenchmarkFolder);
            foreach (var kv in Layouts.OrderBy(x => x.Key, StringComparer.OrdinalIgnoreCase))
                sb.AppendLine("Layout." + kv.Key + "=" + kv.Value);
            sb.AppendLine("BorderlessApps=" + BorderlessApps);
            sb.AppendLine("BorderlessFill=" + BorderlessFill);
            File.WriteAllText(path, sb.ToString());
        }

        static int ParseInt(string v, int d)
        {
            int r; return int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out r) ? r : d;
        }

        static float ParseFloat(string v, float d)
        {
            float r; return float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out r) ? r : d;
        }

        static bool ParseBool(string v, bool d)
        {
            bool r; return bool.TryParse(v, out r) ? r : d;
        }

        static Color ParseColor(string v, Color d)
        {
            try
            {
                v = v.TrimStart('#');
                if (v.Length != 6) return d;
                int rgb = int.Parse(v, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                return Color.FromArgb((rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255);
            }
            catch { return d; }
        }
    }

    static class Fonts
    {
        static string[] cached;

        public static string[] Installed()
        {
            if (cached == null)
                cached = FontFamily.Families.Select(f => f.Name).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToArray();
            return cached;
        }

        static bool IsInstalled(string name)
        {
            return Installed().Any(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));
        }

        // Empty / unknown name -> Unispace (the classic RTSS/Afterburner OSD font) if installed, else Consolas.
        public static FontFamily Resolve(string name)
        {
            string[] candidates = { name, "Unispace", "Consolas" };
            foreach (string c in candidates)
            {
                if (!string.IsNullOrEmpty(c) && IsInstalled(c))
                {
                    try { return new FontFamily(c); } catch { }
                }
            }
            return FontFamily.GenericMonospace;
        }
    }

    // -------------------------------------------------------------- data source

    // Reads Windows' own frame events (ETW) in-process, the same events PresentMon reads, but without
    // PresentMon. It counts the game's Present() calls as they happen in the graphics runtime:
    //   - DXGI Present_Start (D3D10/11/12, and Vulkan/OpenGL drivers that present through DXGI)
    //   - D3D9 Present_Start
    //   - DxgKrnl Present (kernel), used only for processes with no DXGI/D3D9 events (other OpenGL/Vulkan)
    // A Present() call is the same in exclusive fullscreen, borderless and windowed, so all three count
    // the same way. Needs admin rights (the manifest asks for them).
    class FpsSource : IDisposable
    {
        struct Sample { public long Tick; public double Ms; }

        class Track
        {
            public readonly Queue<Sample> Samples = new Queue<Sample>();
            public long LastTick, LastStamp;
            public bool Kernel;
        }

        public const int StaleMs = 2500;
        const string SessionName = "TinyFPS";
        static readonly Guid SessionGuid = new Guid("6C3F3B1E-6B0A-4E7B-9E8B-7A1F7C2D9E41");

        static readonly Guid DxgiProvider = new Guid("CA11C036-0102-4A2D-A6AD-F03CFED5D3C9");
        static readonly Guid D3D9Provider = new Guid("783ACA0A-790E-4D7F-8451-AA850511C6B9");
        static readonly Guid DxgKrnlProvider = new Guid("802EC45A-1E99-4B83-9920-87C98277BA9D");
        const uint DxgiData1 = 0xCA11C036, D3D9Data1 = 0x783ACA0A, DxgKrnlData1 = 0x802EC45A;
        const ushort DxgiPresentStart = 42, DxgiPresentMpoStart = 55, D3D9PresentStart = 1, DxgKrnlPresentInfo = 184;

        readonly object dataLock = new object();
        readonly object runLock = new object();
        readonly Dictionary<int, Dictionary<long, Track>> procs = new Dictionary<int, Dictionary<long, Track>>();   // pid -> swap chain -> frames
        readonly Etw.EventRecordCallback callback;   // kept in a field so the GC never collects it
        readonly IntPtr loggerName = Marshal.StringToHGlobalUni(SessionName);

        System.Threading.Timer restartTimer;
        long sessionHandle, traceHandle;
        bool stopping = true, running;
        int generation;
        long lastPrune;
        int recordPid = -1;
        readonly Dictionary<long, List<long>> recording = new Dictionary<long, List<long>>();
        readonly Dictionary<long, bool> recordingKernel = new Dictionary<long, bool>();
        volatile string status = "Not started";

        public string Status { get { return status; } }

        public FpsSource()
        {
            callback = OnEvent;
        }

        public void Start()
        {
            lock (runLock)
            {
                StopLocked();
                stopping = false;
                generation++;
                LaunchLocked();
            }
        }

        void LaunchLocked()
        {
            if (stopping || running) return;
            lock (dataLock) procs.Clear();
            string error = OpenSession();
            if (error != null)
            {
                CloseSession();
                status = error;
                ScheduleRestartLocked(5000);
                return;
            }
            running = true;
            status = "Reading frame events";
            int gen = generation;
            long handle = traceHandle;
            var t = new Thread(() =>
            {
                int rc = Etw.ProcessTrace(new[] { handle }, 1, IntPtr.Zero, IntPtr.Zero);
                OnPumpExited(gen, rc);
            });
            t.IsBackground = true;
            t.Name = "TinyFPS frame events";
            t.Start();
        }

        string OpenSession()
        {
            StopSessionByName();   // leftover from a crash, or from an older TinyFPS that used PresentMon

            // Ask for millisecond flushes and one shared buffer (events in order); fall back for older Windows.
            int rc = -1;
            uint[] modes =
            {
                Etw.EVENT_TRACE_REAL_TIME_MODE | Etw.EVENT_TRACE_NO_PER_PROCESSOR_BUFFERING | Etw.EVENT_TRACE_USE_MS_FLUSH_TIMER,
                Etw.EVENT_TRACE_REAL_TIME_MODE | Etw.EVENT_TRACE_NO_PER_PROCESSOR_BUFFERING,
                Etw.EVENT_TRACE_REAL_TIME_MODE,
            };
            foreach (uint mode in modes)
            {
                IntPtr props = NewProperties(mode, (mode & Etw.EVENT_TRACE_USE_MS_FLUSH_TIMER) != 0 ? 50u : 1u);
                try { rc = Etw.StartTrace(out sessionHandle, SessionName, props); }
                finally { Marshal.FreeHGlobal(props); }
                if (rc == 183 /* ERROR_ALREADY_EXISTS */) { StopSessionByName(); continue; }
                if (rc == 0 || rc == 5 /* ERROR_ACCESS_DENIED */) break;
            }
            if (rc == 5) return "Access denied: run TinyFPS as administrator to read frame events.";
            if (rc != 0) { sessionHandle = 0; return "Could not start the frame event session (error " + rc + ")."; }

            int dxgi = EnableProvider(DxgiProvider, 5, ulong.MaxValue, DxgiPresentStart, DxgiPresentMpoStart);
            EnableProvider(D3D9Provider, 5, ulong.MaxValue, D3D9PresentStart);
            EnableProvider(DxgKrnlProvider, 4, 0x8000000000000001UL /* Base | Performance */, DxgKrnlPresentInfo);
            if (dxgi != 0) return "Could not enable DXGI frame events (error " + dxgi + ").";

            var log = new Etw.EVENT_TRACE_LOGFILE();
            log.LoggerName = loggerName;
            log.ProcessTraceMode = Etw.PROCESS_TRACE_MODE_REAL_TIME | Etw.PROCESS_TRACE_MODE_EVENT_RECORD;
            log.EventRecordCallback = Marshal.GetFunctionPointerForDelegate(callback);
            traceHandle = Etw.OpenTrace(ref log);
            if (traceHandle == -1 || traceHandle == 0xFFFFFFFFL)
            {
                traceHandle = 0;
                return "Could not open the frame event session (error " + Marshal.GetLastWin32Error() + ").";
            }
            return null;
        }

        static IntPtr NewProperties(uint logFileMode, uint flushTimer)
        {
            int size = Marshal.SizeOf(typeof(Etw.EVENT_TRACE_PROPERTIES));
            int total = size + 1024;   // room for the session name ETW writes back
            IntPtr p = Marshal.AllocHGlobal(total);
            Marshal.Copy(new byte[total], 0, p, total);
            var props = new Etw.EVENT_TRACE_PROPERTIES();
            props.Wnode.BufferSize = (uint)total;
            props.Wnode.Flags = Etw.WNODE_FLAG_TRACED_GUID;
            props.Wnode.ClientContext = 1;   // QueryPerformanceCounter timestamps (sub-microsecond)
            props.Wnode.Guid = SessionGuid;
            props.BufferSize = 16;           // KB
            props.MinimumBuffers = 4;
            props.MaximumBuffers = 64;
            props.LogFileMode = logFileMode;
            props.FlushTimer = flushTimer;
            props.LoggerNameOffset = (uint)size;
            Marshal.StructureToPtr(props, p, false);
            return p;
        }

        static void StopSessionByName()
        {
            IntPtr props = NewProperties(0, 0);
            try { Etw.ControlTrace(0, SessionName, props, Etw.EVENT_TRACE_CONTROL_STOP); }
            finally { Marshal.FreeHGlobal(props); }
        }

        // Turns a provider on for just the listed event IDs, so the game's runtime drops everything else.
        int EnableProvider(Guid provider, byte level, ulong keywords, params ushort[] ids)
        {
            int filterSize = 4 + 2 * ids.Length;
            IntPtr filter = Marshal.AllocHGlobal(filterSize);
            IntPtr desc = Marshal.AllocHGlobal(16);
            IntPtr parms = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(Etw.ENABLE_TRACE_PARAMETERS)));
            try
            {
                Marshal.WriteByte(filter, 0, 1);   // FilterIn = TRUE
                Marshal.WriteByte(filter, 1, 0);
                Marshal.WriteInt16(filter, 2, (short)ids.Length);
                for (int i = 0; i < ids.Length; i++) Marshal.WriteInt16(filter, 4 + 2 * i, unchecked((short)ids[i]));
                Marshal.WriteInt64(desc, 0, filter.ToInt64());
                Marshal.WriteInt32(desc, 8, filterSize);
                Marshal.WriteInt32(desc, 12, Etw.EVENT_FILTER_TYPE_EVENT_ID);
                var p = new Etw.ENABLE_TRACE_PARAMETERS();
                p.Version = 2;
                p.EnableFilterDesc = desc;
                p.FilterDescCount = 1;
                Marshal.StructureToPtr(p, parms, false);

                int rc = Etw.EnableTraceEx2(sessionHandle, ref provider, 1 /* ENABLE */, level, keywords, 0, 0, parms);
                if (rc != 0)   // no event-ID filtering on this Windows build: take the provider's events unfiltered
                    rc = Etw.EnableTraceEx2(sessionHandle, ref provider, 1, level, keywords, 0, 0, IntPtr.Zero);
                return rc;
            }
            finally
            {
                Marshal.FreeHGlobal(parms);
                Marshal.FreeHGlobal(desc);
                Marshal.FreeHGlobal(filter);
            }
        }

        // EVENT_RECORD layout: EVENT_HEADER (80 bytes), ETW_BUFFER_CONTEXT, counts, then pointers.
        void OnEvent(IntPtr rec)
        {
            try
            {
                uint data1 = (uint)Marshal.ReadInt32(rec, 24);        // ProviderId.Data1
                int id = (ushort)Marshal.ReadInt16(rec, 40);          // EventDescriptor.Id
                bool kernel = false;
                if (data1 == DxgiData1) { if (id != DxgiPresentStart && id != DxgiPresentMpoStart) return; }
                else if (data1 == D3D9Data1) { if (id != D3D9PresentStart) return; }
                else if (data1 == DxgKrnlData1) { if (id != DxgKrnlPresentInfo) return; kernel = true; }
                else return;

                int pid = Marshal.ReadInt32(rec, 12);
                long stamp = Marshal.ReadInt64(rec, 16);              // 100 ns units

                // The first field of the runtime's Present event is the swap chain pointer. Tracking each swap
                // chain separately keeps a launcher overlay or a second window from doubling the count.
                long swapChain = 0;
                if (!kernel)
                {
                    int flags = (ushort)Marshal.ReadInt16(rec, 4);
                    int len = (ushort)Marshal.ReadInt16(rec, 86);
                    IntPtr data = Marshal.ReadIntPtr(rec, 88 + IntPtr.Size);
                    int ptrSize = (flags & 0x20 /* EVENT_HEADER_FLAG_32_BIT_HEADER */) != 0 ? 4 : 8;
                    if (data != IntPtr.Zero && len >= ptrSize)
                        swapChain = ptrSize == 8 ? Marshal.ReadInt64(data) : (uint)Marshal.ReadInt32(data);
                }
                Add(pid, kernel ? long.MinValue : swapChain, kernel, stamp);
            }
            catch { }
        }

        void Add(int pid, long key, bool kernel, long stamp)
        {
            long now = Clock.Now;
            lock (dataLock)
            {
                Dictionary<long, Track> chains;
                if (!procs.TryGetValue(pid, out chains)) { chains = new Dictionary<long, Track>(); procs[pid] = chains; }
                Track t;
                if (!chains.TryGetValue(key, out t)) { t = new Track(); t.Kernel = kernel; chains[key] = t; }
                if (stamp <= t.LastStamp) return;   // out of order: already counted past this point
                if (pid == recordPid)
                {
                    List<long> stamps;
                    if (!recording.TryGetValue(key, out stamps)) { stamps = new List<long>(); recording[key] = stamps; recordingKernel[key] = kernel; }
                    stamps.Add(stamp);
                }
                double ms = t.LastStamp == 0 ? 0 : (stamp - t.LastStamp) / 10000.0;
                t.LastStamp = stamp;
                t.LastTick = now;
                if (ms > 0 && ms <= 5000)            // skip the first frame and long pauses
                {
                    var s = new Sample();
                    s.Tick = now;
                    s.Ms = ms;
                    t.Samples.Enqueue(s);
                }
                // 10 s of history: enough for the live 1% low (see LiveLow1Ms).
                while (t.Samples.Count > 0 && (now - t.Samples.Peek().Tick > 10500 || t.Samples.Count > 10000))
                    t.Samples.Dequeue();

                if (now - lastPrune > 5000) { lastPrune = now; PruneLocked(now); }
            }
        }

        void PruneLocked(long now)
        {
            var deadProcs = new List<int>();
            foreach (var kv in procs)
            {
                var deadChains = kv.Value.Where(c => now - c.Value.LastTick > 10000).Select(c => c.Key).ToList();
                foreach (long k in deadChains) kv.Value.Remove(k);
                if (kv.Value.Count == 0) deadProcs.Add(kv.Key);
            }
            foreach (int d in deadProcs) procs.Remove(d);
        }

        // The swap chain that is clearly the game's: a runtime (DXGI/D3D9) one if there is one, else the
        // kernel track; among those, the one with the most frames in the last second.
        Track BestTrackLocked(int pid, long now)
        {
            Dictionary<long, Track> chains;
            if (pid <= 0 || !procs.TryGetValue(pid, out chains)) return null;
            Track best = null;
            int bestScore = -1;
            foreach (Track t in chains.Values)
            {
                if (now - t.LastTick > StaleMs || t.Samples.Count == 0) continue;
                int recent = t.Samples.Count(x => now - x.Tick <= 1000);
                int score = (t.Kernel ? 0 : 1000000) + recent;
                if (score > bestScore) { bestScore = score; best = t; }
            }
            return best;
        }

        // FPS over the most recent `windowMs` of frame time; windowMs = 0 uses only the latest frame.
        // Returns -1 if the process isn't presenting.
        public double GetFps(int pid, int windowMs)
        {
            long now = Clock.Now;
            lock (dataLock)
            {
                Track t = BestTrackLocked(pid, now);
                if (t == null) return -1;
                Sample[] arr = t.Samples.ToArray();
                if (windowMs <= 0) return 1000.0 / arr[arr.Length - 1].Ms;

                double sum = 0;
                int n = 0;
                for (int i = arr.Length - 1; i >= 0; i--)
                {
                    sum += arr[i].Ms;
                    n++;
                    if (sum >= windowMs) break;
                }
                return sum > 0 ? n * 1000.0 / sum : -1;
            }
        }

        public const int LiveLow1Ms = 10000;   // the live 1% low covers this much recent frame time

        // Frame times (ms) of the game's main swap chain covering the last spanMs, oldest first.
        // Null if the process isn't presenting.
        public double[] RecentFrameTimes(int pid, int spanMs)
        {
            long now = Clock.Now;
            lock (dataLock)
            {
                Track t = BestTrackLocked(pid, now);
                if (t == null) return null;
                Sample[] arr = t.Samples.ToArray();
                double sum = 0;
                int first = arr.Length;
                while (first > 0 && sum < spanMs) sum += arr[--first].Ms;
                var result = new double[arr.Length - first];
                for (int i = 0; i < result.Length; i++) result[i] = arr[first + i].Ms;
                return result;
            }
        }

        // Live 1% low: average FPS of the slowest 1% of frames over the last LiveLow1Ms. -1 if unknown.
        public double GetLow1(int pid)
        {
            double[] ft = RecentFrameTimes(pid, LiveLow1Ms);
            if (ft == null || ft.Length < 10) return -1;
            Array.Sort(ft);
            int n = Math.Max(1, (int)Math.Ceiling(ft.Length * 0.01));
            double sum = 0;
            for (int i = ft.Length - n; i < ft.Length; i++) sum += ft[i];
            return 1000.0 * n / sum;
        }

        // Processes drawing frames right now, with their FPS over the last second (for picking a game).
        public List<KeyValuePair<int, double>> ActiveApps()
        {
            var pids = new List<int>();
            long now = Clock.Now;
            lock (dataLock)
                foreach (var kv in procs)
                    if (kv.Value.Values.Any(t => now - t.LastTick <= StaleMs)) pids.Add(kv.Key);
            var result = new List<KeyValuePair<int, double>>();
            foreach (int pid in pids)
            {
                double fps = GetFps(pid, 1000);
                if (fps > 0) result.Add(new KeyValuePair<int, double>(pid, fps));
            }
            return result;
        }

        // Benchmark recording: every frame of one process, kept per swap chain until StopRecording.
        public void StartRecording(int pid)
        {
            lock (dataLock)
            {
                recording.Clear();
                recordingKernel.Clear();
                recordPid = pid;
            }
        }

        public bool IsRecording { get { lock (dataLock) return recordPid > 0; } }

        // Present timestamps (100 ns units) of the game's main swap chain, chosen like the live counter does.
        public List<long> StopRecording()
        {
            lock (dataLock)
            {
                recordPid = -1;
                List<long> best = null;
                int bestScore = -1;
                foreach (var kv in recording)
                {
                    int score = (recordingKernel[kv.Key] ? 0 : 100000000) + kv.Value.Count;
                    if (score > bestScore) { bestScore = score; best = kv.Value; }
                }
                recording.Clear();
                recordingKernel.Clear();
                return best ?? new List<long>();
            }
        }

        // The accepted process that presented most recently (used when only the listed games are shown).
        public int MostRecentPid(Func<int, bool> accept)
        {
            long now = Clock.Now;
            var candidates = new List<KeyValuePair<long, int>>();
            lock (dataLock)
            {
                foreach (var kv in procs)
                {
                    long last = kv.Value.Values.Max(t => t.LastTick);
                    if (now - last <= StaleMs) candidates.Add(new KeyValuePair<long, int>(last, kv.Key));
                }
            }
            foreach (var c in candidates.OrderByDescending(c => c.Key))
                if (accept(c.Value)) return c.Value;
            return -1;
        }

        void OnPumpExited(int gen, int rc)
        {
            lock (runLock)
            {
                if (stopping || gen != generation) return;
                CloseSession();
                running = false;
                status = "Frame event session ended (code " + rc + "). Restarting...";
                ScheduleRestartLocked(2000);
            }
        }

        void ScheduleRestartLocked(int delayMs)
        {
            if (restartTimer != null) restartTimer.Dispose();
            int gen = generation;
            restartTimer = new System.Threading.Timer(_ =>
            {
                lock (runLock) { if (gen == generation && !stopping) LaunchLocked(); }
            }, null, delayMs, Timeout.Infinite);
        }

        // Stopping the session makes ProcessTrace return on its thread; closing the consumer handle frees it.
        void CloseSession()
        {
            if (sessionHandle != 0)
            {
                IntPtr props = NewProperties(0, 0);
                try { Etw.ControlTrace(sessionHandle, null, props, Etw.EVENT_TRACE_CONTROL_STOP); }
                finally { Marshal.FreeHGlobal(props); }
                sessionHandle = 0;
            }
            if (traceHandle != 0)
            {
                Etw.CloseTrace(traceHandle);
                traceHandle = 0;
            }
        }

        void StopLocked()
        {
            stopping = true;
            if (restartTimer != null) { restartTimer.Dispose(); restartTimer = null; }
            CloseSession();
            running = false;
            status = "Stopped";
        }

        public void Stop()
        {
            lock (runLock) { StopLocked(); generation++; }
        }

        public void Dispose()
        {
            Stop();
        }
    }

    // Whole-PC CPU and GPU usage, the same numbers Task Manager shows, sampled once a second on a
    // background thread and only while the overlay is set to show them.
    class SystemStats : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        struct FILETIME { public uint Low, High; public long Value { get { return ((long)High << 32) | Low; } } }

        [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out FILETIME idle, out FILETIME kernel, out FILETIME user);

        readonly System.Threading.Timer timer;
        long lastIdle, lastKernel, lastUser;
        Dictionary<string, CounterSample> lastGpu = new Dictionary<string, CounterSample>();
        PerformanceCounterCategory gpuCategory;
        bool gpuUnavailable;
        volatile bool wantCpu, wantGpu, wantSensors, wantVram;
        int busy;
        readonly GpuSensors sensors = new GpuSensors();

        public volatile int CpuPercent = -1, GpuPercent = -1;   // -1 = not measured (yet)
        public GpuSensors Sensors { get { return sensors; } }

        public SystemStats()
        {
            timer = new System.Threading.Timer(_ => Sample(), null, 0, 1000);
        }

        public void Want(bool cpu, bool gpu, bool gpuSensors, bool vram)
        {
            wantCpu = cpu;
            wantGpu = gpu;
            wantSensors = gpuSensors;
            wantVram = vram;
        }

        void Sample()
        {
            if (Interlocked.Exchange(ref busy, 1) == 1) return;   // previous sample still running
            try
            {
                if (wantCpu) SampleCpu();
                else { CpuPercent = -1; lastKernel = 0; }
                if (wantGpu) SampleGpu();
                else { GpuPercent = -1; lastGpu.Clear(); }
                if (wantSensors) sensors.SampleSensors();
                if (wantVram) sensors.SampleVram();
            }
            catch { }
            finally { busy = 0; }
        }

        void SampleCpu()
        {
            FILETIME idle, kernel, user;
            if (!GetSystemTimes(out idle, out kernel, out user)) return;
            long di = idle.Value - lastIdle, dk = kernel.Value - lastKernel, du = user.Value - lastUser;
            bool first = lastKernel == 0;
            lastIdle = idle.Value; lastKernel = kernel.Value; lastUser = user.Value;
            if (first || dk + du <= 0) return;   // kernel time includes idle time
            CpuPercent = (int)Math.Round(Math.Max(0, Math.Min(100, 100.0 * (dk + du - di) / (dk + du))));
        }

        // "GPU Engine" counters, one per process per engine. Like Task Manager: add up each engine type
        // (3D, Copy, Video Decode...) across processes, and show the busiest type.
        void SampleGpu()
        {
            if (gpuUnavailable) return;
            if (gpuCategory == null)
            {
                if (!PerformanceCounterCategory.Exists("GPU Engine")) { gpuUnavailable = true; return; }
                gpuCategory = new PerformanceCounterCategory("GPU Engine");
            }
            InstanceDataCollection data = gpuCategory.ReadCategory()["Utilization Percentage"];
            if (data == null) return;
            var now = new Dictionary<string, CounterSample>();
            var byType = new Dictionary<string, double>();
            foreach (InstanceData d in data.Values)
            {
                now[d.InstanceName] = d.Sample;
                CounterSample prev;
                if (!lastGpu.TryGetValue(d.InstanceName, out prev)) continue;
                double v = CounterSample.Calculate(prev, d.Sample);
                int at = d.InstanceName.IndexOf("engtype_", StringComparison.Ordinal);
                string type = at >= 0 ? d.InstanceName.Substring(at + 8) : "";
                double sum;
                byType.TryGetValue(type, out sum);
                byType[type] = sum + v;
            }
            bool first = lastGpu.Count == 0;
            lastGpu = now;
            if (!first) GpuPercent = (int)Math.Round(Math.Min(100, byType.Count == 0 ? 0 : byType.Values.Max()));
        }

        public void Dispose()
        {
            timer.Dispose();
            sensors.Dispose();
        }
    }

    // GPU temperature, core clock, power and VRAM, read without touching any game:
    //  - NVIDIA: NVML (nvml.dll, installed with the NVIDIA driver). Power in watts.
    //  - Everything else: the same Windows queries Task Manager uses (D3DKMT "perf data"), which
    //    work when the GPU driver fills them in (WDDM 2.4+). Power there is a percentage.
    //  - VRAM: Windows' "GPU Adapter Memory" counters, for any GPU.
    // Anything the driver doesn't report stays -1 / empty, and the overlay shows "--".
    // Called on SystemStats' background thread only.
    class GpuSensors : IDisposable
    {
        public volatile int TempC = -1, ClockMhz = -1;
        public volatile string Power = "";
        public long VramBytes = -1;

        // ---- NVML (NVIDIA)
        [StructLayout(LayoutKind.Sequential)] struct NvmlMemory { public ulong Total, Free, Used; }
        [DllImport("nvml.dll", EntryPoint = "nvmlInit_v2")] static extern int NvmlInit();
        [DllImport("nvml.dll", EntryPoint = "nvmlShutdown")] static extern int NvmlShutdown();
        [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetHandleByIndex_v2")] static extern int NvmlDevice(uint index, out IntPtr device);
        [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetTemperature")] static extern int NvmlTemp(IntPtr device, int sensor, out uint celsius);
        [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetClockInfo")] static extern int NvmlClock(IntPtr device, int type, out uint mhz);
        [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetPowerUsage")] static extern int NvmlPower(IntPtr device, out uint milliwatts);
        [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetMemoryInfo")] static extern int NvmlMemoryInfo(IntPtr device, out NvmlMemory memory);

        // ---- D3DKMT (any WDDM driver)
        [StructLayout(LayoutKind.Sequential)] struct EnumAdapters2 { public uint NumAdapters; public IntPtr Adapters; }
        [StructLayout(LayoutKind.Sequential)] struct QueryAdapterInfo { public uint Adapter; public int Type; public IntPtr Data; public uint DataSize; }
        [DllImport("gdi32.dll")] static extern int D3DKMTEnumAdapters2(ref EnumAdapters2 e);
        [DllImport("gdi32.dll")] static extern int D3DKMTQueryAdapterInfo(ref QueryAdapterInfo q);
        [DllImport("gdi32.dll")] static extern int D3DKMTCloseAdapter(ref uint adapter);

        const int AdapterInfoSize = 20;   // D3DKMT_ADAPTERINFO
        const int PerfDataSize = 64;      // D3DKMT_ADAPTER_PERFDATA and D3DKMT_NODE_PERFDATA
        // KMTQAITYPE_ADAPTERPERFDATA and KMTQAITYPE_NODEPERFDATA, as in the Windows header (the same values
        // System Informer and LibreHardwareMonitor use). Both structs are 64 bytes, so there's no guessing
        // between values: a wrong one could be accepted and return nonsense. Unsupported means "--".
        const int AdapterPerfType = 62, NodePerfType = 61;

        bool started, nvml;
        IntPtr nvDevice;
        uint[] adapters = new uint[0];
        uint kmtAdapter;
        bool clockUnsupported;
        PerformanceCounterCategory memCategory;

        void Start()
        {
            if (started) return;
            started = true;
            try
            {
                if (File.Exists(Path.Combine(Environment.SystemDirectory, "nvml.dll")) && NvmlInit() == 0 && NvmlDevice(0, out nvDevice) == 0)
                {
                    nvml = true;
                    return;
                }
            }
            catch { }   // no NVIDIA driver, or one built for another CPU architecture
            try { OpenAdapters(); } catch { }
        }

        void OpenAdapters()
        {
            var e = new EnumAdapters2();
            if (D3DKMTEnumAdapters2(ref e) != 0 || e.NumAdapters == 0) return;
            e.Adapters = Marshal.AllocHGlobal((int)e.NumAdapters * AdapterInfoSize);
            try
            {
                if (D3DKMTEnumAdapters2(ref e) != 0) return;
                adapters = new uint[e.NumAdapters];
                for (int i = 0; i < adapters.Length; i++) adapters[i] = (uint)Marshal.ReadInt32(e.Adapters, i * AdapterInfoSize);
            }
            finally { Marshal.FreeHGlobal(e.Adapters); }

            // Use the adapter that reports a temperature (the GPU with sensors), else the first that
            // reports anything. Software and virtual adapters report nothing and are skipped.
            uint fallback = 0;
            foreach (uint a in adapters)
            {
                IntPtr data = QueryPerf(a, AdapterPerfType, 0, 0, false);
                if (data == IntPtr.Zero) continue;
                int temp = Marshal.ReadInt32(data, 56);
                Marshal.FreeHGlobal(data);
                if (temp > 0 && temp < 1500) { kmtAdapter = a; return; }
                if (fallback == 0) fallback = a;
            }
            kmtAdapter = fallback;
        }

        // Runs one perf-data query; returns its buffer (caller frees) or zero if Windows refused it.
        static IntPtr QueryPerf(uint adapter, int type, int first, int second, bool node)
        {
            IntPtr data = Marshal.AllocHGlobal(PerfDataSize);
            Marshal.Copy(new byte[PerfDataSize], 0, data, PerfDataSize);
            Marshal.WriteInt32(data, 0, first);    // NodeOrdinal, or PhysicalAdapterIndex for the adapter query
            if (node) Marshal.WriteInt32(data, 4, second);
            var q = new QueryAdapterInfo { Adapter = adapter, Type = type, Data = data, DataSize = PerfDataSize };
            if (D3DKMTQueryAdapterInfo(ref q) == 0) return data;
            Marshal.FreeHGlobal(data);
            return IntPtr.Zero;
        }

        public void SampleSensors()
        {
            Start();
            if (nvml)
            {
                uint v;
                TempC = NvmlTemp(nvDevice, 0, out v) == 0 ? (int)v : -1;            // NVML_TEMPERATURE_GPU
                ClockMhz = NvmlClock(nvDevice, 0, out v) == 0 ? (int)v : -1;       // NVML_CLOCK_GRAPHICS
                Power = NvmlPower(nvDevice, out v) == 0 ? (v / 1000) + " W" : "";
                return;
            }
            if (kmtAdapter == 0) return;

            IntPtr data = QueryPerf(kmtAdapter, AdapterPerfType, 0, 0, false);
            if (data != IntPtr.Zero)
            {
                int temp = Marshal.ReadInt32(data, 56), power = Marshal.ReadInt32(data, 52);
                TempC = temp > 0 && temp < 1500 ? (int)Math.Round(temp / 10.0) : -1;   // tenths of a degree
                Power = power > 0 && power <= 1000 ? (int)Math.Round(power / 10.0) + "%" : "";   // tenths of a percent
                Marshal.FreeHGlobal(data);
            }

            // Core clock: node 0 is the 3D engine on practically every GPU.
            if (clockUnsupported) return;
            IntPtr node = QueryPerf(kmtAdapter, NodePerfType, 0, 0, true);
            if (node == IntPtr.Zero) { clockUnsupported = true; return; }   // not reported: stop asking
            long hz = Marshal.ReadInt64(node, 8);
            ClockMhz = hz > 0 && hz < 10000000000L ? (int)(hz / 1000000) : -1;
            Marshal.FreeHGlobal(node);
        }

        // Dedicated video memory in use on the busiest GPU. Integrated GPUs (no real dedicated memory)
        // show the system memory they're using instead, like Task Manager's "Shared GPU memory".
        public void SampleVram()
        {
            Start();
            if (nvml)
            {
                NvmlMemory m;
                if (NvmlMemoryInfo(nvDevice, out m) == 0) { Interlocked.Exchange(ref VramBytes, (long)m.Used); return; }
            }
            if (memCategory == null)
            {
                if (!PerformanceCounterCategory.Exists("GPU Adapter Memory")) return;
                memCategory = new PerformanceCounterCategory("GPU Adapter Memory");
            }
            InstanceDataCollectionCollection all = memCategory.ReadCategory();
            long dedicated = MaxOf(all, "Dedicated Usage"), shared = MaxOf(all, "Shared Usage");
            long used = dedicated >= 64L * 1048576 ? dedicated : shared;
            if (used > 0) Interlocked.Exchange(ref VramBytes, used);   // 0 = counters not filled in yet
        }

        // "--" when unknown, "184 MB" below 1 GB, "6.2 GB" above.
        public static string FormatBytes(long bytes)
        {
            if (bytes < 0) return "--";
            if (bytes < 1L << 30) return (bytes >> 20) + " MB";
            return (bytes / (double)(1L << 30)).ToString("0.0", CultureInfo.InvariantCulture) + " GB";
        }

        static long MaxOf(InstanceDataCollectionCollection all, string counter)
        {
            long max = 0;
            if (!all.Contains(counter)) return 0;
            foreach (InstanceData d in all[counter].Values) max = Math.Max(max, d.RawValue);
            return max;
        }

        public void Dispose()
        {
            try { if (nvml) NvmlShutdown(); } catch { }
            for (int i = 0; i < adapters.Length; i++) { try { D3DKMTCloseAdapter(ref adapters[i]); } catch { } }
        }
    }

    static class Etw
    {
        public const uint EVENT_TRACE_REAL_TIME_MODE = 0x100, EVENT_TRACE_USE_MS_FLUSH_TIMER = 0x10;
        public const uint EVENT_TRACE_NO_PER_PROCESSOR_BUFFERING = 0x10000000;
        public const uint WNODE_FLAG_TRACED_GUID = 0x20000, EVENT_TRACE_CONTROL_STOP = 1;
        public const uint PROCESS_TRACE_MODE_REAL_TIME = 0x100, PROCESS_TRACE_MODE_EVENT_RECORD = 0x10000000;
        public const int EVENT_FILTER_TYPE_EVENT_ID = unchecked((int)0x80000200);

        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        public delegate void EventRecordCallback(IntPtr eventRecord);

        [StructLayout(LayoutKind.Sequential)]
        public struct WNODE_HEADER
        {
            public uint BufferSize, ProviderId;
            public ulong HistoricalContext;
            public long TimeStamp;
            public Guid Guid;
            public uint ClientContext, Flags;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct EVENT_TRACE_PROPERTIES
        {
            public WNODE_HEADER Wnode;
            public uint BufferSize, MinimumBuffers, MaximumBuffers, MaximumFileSize, LogFileMode, FlushTimer, EnableFlags;
            public int AgeLimit;
            public uint NumberOfBuffers, FreeBuffers, EventsLost, BuffersWritten, LogBuffersLost, RealTimeBuffersLost;
            public IntPtr LoggerThreadId;
            public uint LogFileNameOffset, LoggerNameOffset;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct ENABLE_TRACE_PARAMETERS
        {
            public uint Version, EnableProperty, ControlFlags;
            public Guid SourceId;
            public IntPtr EnableFilterDesc;
            public uint FilterDescCount;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct EVENT_TRACE_HEADER
        {
            public ushort Size, FieldTypeFlags;
            public uint Version, ThreadId, ProcessId;
            public long TimeStamp;
            public Guid Guid;
            public ulong ProcessorTime;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct EVENT_TRACE
        {
            public EVENT_TRACE_HEADER Header;
            public uint InstanceId, ParentInstanceId;
            public Guid ParentGuid;
            public IntPtr MofData;
            public uint MofLength, ClientContext;
        }

        [StructLayout(LayoutKind.Sequential, Size = 172)]
        public struct TIME_ZONE_INFORMATION { public int Bias; }

        [StructLayout(LayoutKind.Sequential)]
        public struct TRACE_LOGFILE_HEADER
        {
            public uint BufferSize, Version, ProviderVersion, NumberOfProcessors;
            public long EndTime;
            public uint TimerResolution, MaximumFileSize, LogFileMode, BuffersWritten;
            public Guid LogInstanceGuid;
            public IntPtr LoggerName, LogFileName;
            public TIME_ZONE_INFORMATION TimeZone;
            public long BootTime, PerfFreq, StartTime;
            public uint ReservedFlags, BuffersLost;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct EVENT_TRACE_LOGFILE
        {
            public IntPtr LogFileName, LoggerName;
            public long CurrentTime;
            public uint BuffersRead, ProcessTraceMode;
            public EVENT_TRACE CurrentEvent;
            public TRACE_LOGFILE_HEADER LogfileHeader;
            public IntPtr BufferCallback;
            public uint BufferSize, Filled, EventsLost;
            public IntPtr EventRecordCallback;
            public uint IsKernelTrace;
            public IntPtr Context;
        }

        [DllImport("advapi32.dll", EntryPoint = "StartTraceW", CharSet = CharSet.Unicode)]
        public static extern int StartTrace(out long sessionHandle, string sessionName, IntPtr properties);

        [DllImport("advapi32.dll", EntryPoint = "ControlTraceW", CharSet = CharSet.Unicode)]
        public static extern int ControlTrace(long sessionHandle, string sessionName, IntPtr properties, uint controlCode);

        [DllImport("advapi32.dll")]
        public static extern int EnableTraceEx2(long sessionHandle, ref Guid providerId, uint controlCode, byte level,
            ulong matchAnyKeyword, ulong matchAllKeyword, uint timeout, IntPtr enableParameters);

        [DllImport("advapi32.dll", EntryPoint = "OpenTraceW", SetLastError = true)]
        public static extern long OpenTrace(ref EVENT_TRACE_LOGFILE logfile);

        [DllImport("advapi32.dll")]
        public static extern int ProcessTrace(long[] handles, uint count, IntPtr startTime, IntPtr endTime);

        [DllImport("advapi32.dll")]
        public static extern int CloseTrace(long traceHandle);
    }

    // ------------------------------------------------------------------ overlay

    // Borderless, layered, click-through, never-activated window that shows one number.
    class OverlayForm : Form
    {
        const int WS_EX_LAYERED = 0x80000, WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80;
        const int WS_EX_NOACTIVATE = 0x8000000, WS_EX_TOPMOST = 0x8;
        const int WM_NCHITTEST = 0x84, HTTRANSPARENT = -1, WM_HOTKEY = 0x312;
        const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOACTIVATE = 0x10, SWP_NOOWNERZORDER = 0x200;

        public event Action<int> HotkeyPressed;

        IntPtr hBitmap = IntPtr.Zero;
        Size bmpSize = Size.Empty;
        string renderedKey;
        Point lastPos = new Point(int.MinValue, int.MinValue);
        bool shown;

        public OverlayForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            Text = "TinyFPS overlay";
            Location = new Point(-32000, -32000);
            Size = new Size(1, 1);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TOPMOST;
                return cp;
            }
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnPaint(PaintEventArgs e) { }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_NCHITTEST) { m.Result = (IntPtr)HTTRANSPARENT; return; }
            if (m.Msg == WM_HOTKEY) { if (HotkeyPressed != null) HotkeyPressed(m.WParam.ToInt32()); return; }
            base.WndProc(ref m);
        }

        public void HideOverlay()
        {
            if (!shown) return;
            Hide();
            shown = false;
        }

        // lines[0] is drawn at the full font size when firstBig (the FPS line); the rest at 55%.
        // graph: recent frame times in ms for the frame-time graph under the text, or null for none.
        public void Display(string[] lines, bool firstBig, double[] graph, Settings s, Layout layout, Rectangle area)
        {
            bool right = layout.Position == Corner.TopRight || layout.Position == Corner.BottomRight;
            bool bottom = layout.Position == Corner.BottomLeft || layout.Position == Corner.BottomRight;
            string key = string.Join("|", string.Join("\n", lines), firstBig, s.FontName,
                layout.FontSize.ToString(CultureInfo.InvariantCulture), s.Bold, s.TextColor.ToArgb(), s.OpacityPercent, s.Outline, right);
            bool newBitmap = key != renderedKey || graph != null;   // the graph moves every update
            if (newBitmap)
            {
                using (Bitmap bmp = Render(lines, firstBig, graph, s, layout.FontSize, right))
                {
                    IntPtr old = hBitmap;
                    hBitmap = bmp.GetHbitmap(Color.FromArgb(0));
                    bmpSize = bmp.Size;
                    if (old != IntPtr.Zero) Native.DeleteObject(old);
                }
                renderedKey = key;
            }

            int x = right ? area.Right - bmpSize.Width - layout.OffsetX : area.Left + layout.OffsetX;
            int y = bottom ? area.Bottom - bmpSize.Height - layout.OffsetY : area.Top + layout.OffsetY;
            var pos = new Point(x, y);

            if (!shown)
            {
                Show();
                shown = true;
                newBitmap = true;   // Show() can disturb a layered window: always push content after it
            }
            if (newBitmap || pos != lastPos)
            {
                Push(pos);
                lastPos = pos;
            }
        }

        public void EnsureTopmost()
        {
            if (!shown) return;
            Native.SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOOWNERZORDER);
        }

        void Push(Point pos)
        {
            IntPtr screenDc = Native.GetDC(IntPtr.Zero);
            IntPtr memDc = Native.CreateCompatibleDC(screenDc);
            IntPtr oldObj = Native.SelectObject(memDc, hBitmap);
            try
            {
                var dst = new Native.POINT(pos.X, pos.Y);
                var size = new Native.SIZE(bmpSize.Width, bmpSize.Height);
                var src = new Native.POINT(0, 0);
                var blend = new Native.BLENDFUNCTION();
                blend.BlendOp = 0;                // AC_SRC_OVER
                blend.SourceConstantAlpha = 255;
                blend.AlphaFormat = 1;            // AC_SRC_ALPHA
                Native.UpdateLayeredWindow(Handle, screenDc, ref dst, ref size, memDc, ref src, 0, ref blend, 2 /* ULW_ALPHA */);
            }
            finally
            {
                Native.SelectObject(memDc, oldObj);
                Native.DeleteDC(memDc);
                Native.ReleaseDC(IntPtr.Zero, screenDc);
            }
        }

        // Draws the number as a vector path: crisp edges, optional dark outline (RTSS-style), per-pixel alpha.
        FontFamily family;
        string familyFor;

        Bitmap Render(string[] lines, bool firstBig, double[] graph, Settings s, float fontSize, bool rightAlign)
        {
            if (family == null || familyFor != s.FontName)
            {
                if (family != null) family.Dispose();
                family = Fonts.Resolve(s.FontName);
                familyFor = s.FontName;
            }
            FontFamily fam = family;
            FontStyle style = s.Bold ? FontStyle.Bold : FontStyle.Regular;
            if (!fam.IsStyleAvailable(style))
                style = fam.IsStyleAvailable(FontStyle.Regular) ? FontStyle.Regular : FontStyle.Bold;

            int n = lines.Length > 0 || graph == null ? Math.Max(1, lines.Length) : 0;   // graph only: no text lines
            var paths = new GraphicsPath[n];
            var outlines = new float[n];
            var boxes = new RectangleF[n];   // template box per line
            var inks = new RectangleF[n];    // actual text bounds per line
            float width = 0, maxOutline = 0;
            try
            {
                using (var fmt = (StringFormat)StringFormat.GenericTypographic.Clone())
                {
                    for (int i = 0; i < n; i++)
                    {
                        string text = i < lines.Length ? lines[i] : "";
                        float px = i == 0 && firstBig ? fontSize : fontSize * 0.55f;
                        outlines[i] = s.Outline ? Math.Max(1.5f, px * 0.08f) : 0f;
                        maxOutline = Math.Max(maxOutline, outlines[i]);
                        paths[i] = new GraphicsPath();
                        paths[i].AddString(text, fam, (int)style, px, PointF.Empty, fmt);
                        // Digits swapped for '8's fix each line's box and baseline, so numbers don't jitter.
                        char[] t = text.ToCharArray();
                        for (int c = 0; c < t.Length; c++) if (char.IsDigit(t[c])) t[c] = '8';
                        using (var template = new GraphicsPath())
                        {
                            template.AddString(t.Length > 0 ? new string(t) : "8", fam, (int)style, px, PointF.Empty, fmt);
                            boxes[i] = template.GetBounds();
                        }
                        inks[i] = paths[i].GetBounds();
                        if (boxes[i].Width <= 0 || boxes[i].Height <= 0) boxes[i] = new RectangleF(0, 0, px, px);
                        if (inks[i].Width <= 0) inks[i] = boxes[i];
                        width = Math.Max(width, Math.Max(boxes[i].Width, inks[i].Width));
                    }
                }

                if (graph != null) width = Math.Max(width, fontSize * 3f);   // the graph is at least this wide
                int pad = (int)Math.Ceiling(maxOutline) + 2;
                float y = pad;
                for (int i = 0; i < n; i++)
                {
                    RectangleF tb = boxes[i], b = inks[i];
                    // Right corner: the text's right edge hugs the corner. Left corner: its left edge does.
                    float x = rightAlign ? pad + width - b.Right : pad - Math.Min(tb.X, b.X);
                    using (var m = new Matrix())
                    {
                        m.Translate(x, y - tb.Y);
                        paths[i].Transform(m);
                    }
                    y += Math.Max(tb.Height, b.Height) + (i + 1 < n ? tb.Height * 0.35f + outlines[i] : 0);
                }

                // Frame-time graph under the text, as wide as the widest line (at least 3x the font size).
                RectangleF graphBox = RectangleF.Empty;
                if (graph != null)
                {
                    float gh = Math.Max(16f, fontSize * 0.8f), gap = fontSize * 0.25f + maxOutline;
                    graphBox = new RectangleF(pad, y + gap, width, gh);
                    y += gap + gh;
                }

                int w = (int)Math.Ceiling(width) + pad * 2;
                int h = (int)Math.Ceiling(y) + pad;
                var bmp = new Bitmap(Math.Max(1, w), Math.Max(1, h), PixelFormat.Format32bppArgb);
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.Transparent);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.CompositingQuality = CompositingQuality.HighQuality;
                    int alpha = (int)Math.Round(255 * s.OpacityPercent / 100.0);
                    for (int i = 0; i < n; i++)
                    {
                        if (outlines[i] > 0)
                        {
                            using (var pen = new Pen(Color.FromArgb(alpha * 210 / 255, 0, 0, 0), outlines[i] * 2))
                            {
                                pen.LineJoin = LineJoin.Round;
                                g.DrawPath(pen, paths[i]);
                            }
                        }
                        using (var brush = new SolidBrush(Color.FromArgb(alpha, s.TextColor)))
                            g.FillPath(brush, paths[i]);
                    }
                    if (graph != null) DrawGraph(g, graph, graphBox, s, alpha, Math.Max(1.5f, fontSize * 0.05f));
                }
                return bmp;
            }
            finally
            {
                foreach (GraphicsPath p in paths) if (p != null) p.Dispose();
            }
        }

        // Steps the graph's height snaps to, in ms (120, 60, 30, 20, 15, 10, 5, 2 FPS), so it doesn't
        // rescale every update.
        static readonly double[] GraphScales = { 8.33, 16.67, 33.33, 50, 66.67, 100, 200, 500 };

        // Newest frame on the right; each pixel column shows the slowest frame in its slice of time, so a
        // single hitch is never averaged away. Flat line = smooth; spikes = stutter.
        static void DrawGraph(Graphics g, double[] ft, RectangleF box, Settings s, int alpha, float lineWidth)
        {
            int cols = Math.Max(2, (int)box.Width);
            var peak = new double[cols];
            double total = 0;
            foreach (double v in ft) total += v;
            if (ft.Length > 0 && total > 0)
            {
                double t = 0;
                foreach (double v in ft)
                {
                    t += v;
                    int c = Math.Min(cols - 1, (int)(t / total * cols));
                    if (v > peak[c]) peak[c] = v;
                }
                for (int c = 1; c < cols; c++) if (peak[c] == 0) peak[c] = peak[c - 1];   // fewer frames than pixels
                for (int c = cols - 2; c >= 0; c--) if (peak[c] == 0) peak[c] = peak[c + 1];
            }

            double[] sorted = (double[])ft.Clone();
            Array.Sort(sorted);
            double median = sorted.Length > 0 ? sorted[sorted.Length / 2] : 16.67;
            double top = Math.Max(median * 2, sorted.Length > 0 ? sorted[sorted.Length - 1] : 0);
            double scale = GraphScales[GraphScales.Length - 1];
            foreach (double sc in GraphScales) if (sc >= top) { scale = sc; break; }

            var pts = new PointF[cols];
            for (int c = 0; c < cols; c++)
            {
                float frac = (float)Math.Min(1.0, peak[c] / scale);
                pts[c] = new PointF(box.Left + c * box.Width / (cols - 1), box.Bottom - frac * box.Height);
            }

            using (var baseline = new Pen(Color.FromArgb(alpha * 90 / 255, s.TextColor), 1f))
                g.DrawLine(baseline, box.Left, box.Bottom, box.Right, box.Bottom);
            if (s.Outline)
                using (var pen = new Pen(Color.FromArgb(alpha * 210 / 255, 0, 0, 0), lineWidth * 3))
                {
                    pen.LineJoin = LineJoin.Round;
                    g.DrawLines(pen, pts);
                }
            using (var pen = new Pen(Color.FromArgb(alpha, s.TextColor), lineWidth))
            {
                pen.LineJoin = LineJoin.Round;
                g.DrawLines(pen, pts);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (hBitmap != IntPtr.Zero) { Native.DeleteObject(hBitmap); hBitmap = IntPtr.Zero; }
            if (disposing && family != null) { family.Dispose(); family = null; }
            base.Dispose(disposing);
        }
    }

    // ---------------------------------------------------------------- tray app

    class TrayApp : ApplicationContext
    {
        const int HotkeyId = 1, BorderlessHotkeyId = 2, BenchmarkHotkeyId = 3;
        const uint MOD_SHIFT = 0x4, MOD_CONTROL = 0x2, MOD_NOREPEAT = 0x4000;

        Settings settings;
        readonly OverlayForm overlay;
        readonly FpsSource source = new FpsSource();
        readonly NotifyIcon tray;
        readonly System.Windows.Forms.Timer timer;
        readonly ToolStripMenuItem hideItem, statusItem;
        readonly Dictionary<int, KeyValuePair<long, IntPtr>> windowCache = new Dictionary<int, KeyValuePair<long, IntPtr>>();
        readonly Dictionary<int, KeyValuePair<long, string>> exeCache = new Dictionary<int, KeyValuePair<long, string>>();
        SettingsForm settingsForm;
        BorderlessForm borderlessForm;
        readonly System.Windows.Forms.Timer borderlessTimer;
        bool userHidden, exiting;
        int topmostCounter;
        bool exclusiveFullscreen;
        readonly SystemStats stats = new SystemStats();
        readonly ToolStripMenuItem benchItem;
        int shownPid = -1;                  // the game the counter is showing right now
        string benchExe;
        DateTime benchStart;

        public TrayApp()
        {
            settings = Settings.Load();

            overlay = new OverlayForm();
            IntPtr h = overlay.Handle;   // create the window now (hidden) so the hotkey has a target
            overlay.HotkeyPressed += id =>
            {
                if (id == HotkeyId) ToggleHidden();
                else if (id == BorderlessHotkeyId) Borderless.ToggleForeground(settings.BorderlessFill);
                else if (id == BenchmarkHotkeyId) ToggleBenchmark();
            };
            Native.RegisterHotKey(h, HotkeyId, MOD_CONTROL | MOD_SHIFT | MOD_NOREPEAT, (uint)Keys.F10);
            Native.RegisterHotKey(h, BorderlessHotkeyId, MOD_CONTROL | MOD_SHIFT | MOD_NOREPEAT, (uint)Keys.F11);
            Native.RegisterHotKey(h, BenchmarkHotkeyId, MOD_CONTROL | MOD_SHIFT | MOD_NOREPEAT, (uint)Keys.F9);

            var menu = new ContextMenuStrip();
            statusItem = new ToolStripMenuItem("") { Enabled = false };
            hideItem = new ToolStripMenuItem("Hide counter", null, delegate { ToggleHidden(); });
            hideItem.ShortcutKeyDisplayString = "Ctrl+Shift+F10";
            menu.Items.Add(statusItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(new ToolStripMenuItem("Settings...", null, delegate { OpenSettings(); }));
            menu.Items.Add(hideItem);
            var borderlessItem = new ToolStripMenuItem("Borderless windows...", null, delegate { OpenBorderless(); });
            borderlessItem.ShortcutKeyDisplayString = "Ctrl+Shift+F11 = active window";
            menu.Items.Add(borderlessItem);
            menu.Items.Add(new ToolStripSeparator());
            benchItem = new ToolStripMenuItem("Start benchmark", null, delegate { ToggleBenchmark(); });
            benchItem.ShortcutKeyDisplayString = "Ctrl+Shift+F9";
            menu.Items.Add(benchItem);
            menu.Items.Add(new ToolStripMenuItem("Open benchmarks folder", null, delegate { OpenBenchmarkFolder(); }));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(new ToolStripMenuItem("Restart capture", null, delegate { StartSource(); }));
            menu.Items.Add(new ToolStripMenuItem("Help", null, delegate { OpenHelp(); }));
            menu.Items.Add(new ToolStripMenuItem("Exit", null, delegate { Exit(); }));
            menu.Opening += delegate
            {
                statusItem.Text = Shorten(StatusText(), 120);
                hideItem.Checked = userHidden;
                benchItem.Text = source.IsRecording ? "Stop benchmark" : "Start benchmark";
            };

            tray = new NotifyIcon();
            tray.Icon = MakeIcon();
            tray.Text = "TinyFPS";
            tray.ContextMenuStrip = menu;
            tray.DoubleClick += delegate { OpenSettings(); };
            tray.Visible = true;

            timer = new System.Windows.Forms.Timer();
            timer.Interval = 1000 / settings.UpdatesPerSecond;
            timer.Tick += OnTick;

            borderlessTimer = new System.Windows.Forms.Timer();
            borderlessTimer.Interval = 1000;
            borderlessTimer.Tick += delegate { if (!exiting) Borderless.AutoApply(settings.BorderlessList(), settings.BorderlessFill); };
            borderlessTimer.Start();

            Application.ApplicationExit += delegate { Cleanup(); };

            StartSource();
            tray.ShowBalloonTip(3000, "TinyFPS is running",
                "Double-click the tray icon for settings. Ctrl+Shift+F10 hides/shows the counter.", ToolTipIcon.Info);
            timer.Start();
        }

        static string Shorten(string s, int max)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Length <= max ? s : s.Substring(0, max - 3) + "...";
        }

        void StartSource()
        {
            source.Start();
        }

        string ExeOf(int pid)
        {
            if (pid <= 0) return "";
            long now = Clock.Now;
            KeyValuePair<long, string> cached;
            if (exeCache.TryGetValue(pid, out cached) && now - cached.Key < 10000) return cached.Value;
            string exe = "";
            try { using (Process p = Process.GetProcessById(pid)) exe = p.ProcessName + ".exe"; } catch { }
            if (exeCache.Count > 256) exeCache.Clear();
            exeCache[pid] = new KeyValuePair<long, string>(now, exe);
            return exe;
        }

        // Frame events arrive for every app that draws, so the "only these games" filter happens here.
        bool IsListedApp(int pid)
        {
            string exe = ExeOf(pid);
            return settings.AppList().Any(a => string.Equals(a, exe, StringComparison.OrdinalIgnoreCase));
        }

        // Running apps that draw frames, for the settings window's "Pick..." list.
        List<KeyValuePair<string, double>> RunningGames()
        {
            int self = Process.GetCurrentProcess().Id;
            var skip = new[] { "dwm.exe", "explorer.exe", "TinyFPS.exe", "ApplicationFrameHost.exe", "TextInputHost.exe" };
            return source.ActiveApps()
                .Where(a => a.Key != self)
                .Select(a => new KeyValuePair<string, double>(ExeOf(a.Key), a.Value))
                .Where(a => a.Key.Length > 0 && !skip.Contains(a.Key, StringComparer.OrdinalIgnoreCase))
                .GroupBy(a => a.Key, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.OrderByDescending(a => a.Value).First())
                .OrderByDescending(a => a.Value)
                .ToList();
        }

        void OnTick(object sender, EventArgs e)
        {
            if (exiting) return;
            bool preview = settingsForm != null && settingsForm.Visible;
            if (userHidden && !preview) { overlay.HideOverlay(); WriteObs(""); return; }

            int fgPid = Native.ForegroundPid();
            int pid;
            double fps;
            if (settings.ForegroundMode || settings.AppList().Count == 0)
            {
                pid = fgPid;
                fps = source.GetFps(pid, settings.AveragingMs);
            }
            else
            {
                pid = source.MostRecentPid(IsListedApp);
                fps = source.GetFps(pid, settings.AveragingMs);
                if (fps >= 0 && settings.HideWhenNotActive && fgPid != pid && !preview) fps = -1;
            }

            stats.Want(settings.ShowCpu, settings.ShowGpu,
                settings.ShowGpuTemp || settings.ShowGpuClock || settings.ShowGpuPower, settings.ShowVram);
            string fpsText, lowText, cpuText, gpuText, tempText, clockText, vramText, powerText, exe;
            double[] graph = null;
            Rectangle area;
            if (fps >= 0)
            {
                shownPid = pid;
                exe = ExeOf(pid);
                fpsText = ((int)Math.Round(fps)).ToString(CultureInfo.InvariantCulture);
                double low = settings.ShowLow1 ? source.GetLow1(pid) : -1;
                lowText = low >= 0 ? ((int)Math.Round(low)).ToString(CultureInfo.InvariantCulture) : "--";
                cpuText = stats.CpuPercent >= 0 ? stats.CpuPercent + "%" : "--";
                gpuText = stats.GpuPercent >= 0 ? stats.GpuPercent + "%" : "--";
                GpuSensors g = stats.Sensors;
                tempText = g.TempC >= 0 ? g.TempC + "°C" : "--";
                clockText = g.ClockMhz >= 0 ? g.ClockMhz + " MHz" : "--";
                long vram = Interlocked.Read(ref g.VramBytes);
                vramText = GpuSensors.FormatBytes(vram);
                powerText = g.Power.Length > 0 ? g.Power : "--";
                if (settings.ShowGraph) graph = source.RecentFrameTimes(pid, GraphSpanMs);
                area = TargetArea(pid);
            }
            else if (preview)
            {
                // Sample values so settings changes are visible right away, in the layout being edited.
                exe = settingsForm.LayoutExe;
                fpsText = "60";
                lowText = "48";
                cpuText = "25%";
                gpuText = "90%";
                tempText = "65°C";
                clockText = "1980 MHz";
                vramText = "6.2 GB";
                powerText = "180 W";
                if (settings.ShowGraph) graph = SampleGraph();
                area = Screen.PrimaryScreen.Bounds;
            }
            else
            {
                shownPid = -1;
                overlay.HideOverlay();
                WriteObs("");
                return;
            }

            // Each extra line: overlay label, OBS label, value, OBS unit.
            var extras = new List<string[]>();
            if (settings.ShowLow1) extras.Add(new[] { "1% low", "1% low", lowText, " FPS" });
            if (settings.ShowCpu) extras.Add(new[] { "CPU", "CPU", cpuText, "" });
            if (settings.ShowGpu) extras.Add(new[] { "GPU", "GPU", gpuText, "" });
            if (settings.ShowGpuTemp) extras.Add(new[] { "TEMP", "GPU temp", tempText, "" });
            if (settings.ShowGpuClock) extras.Add(new[] { "CLOCK", "GPU clock", clockText, "" });
            if (settings.ShowVram) extras.Add(new[] { "VRAM", "VRAM", vramText, "" });
            if (settings.ShowGpuPower) extras.Add(new[] { "POWER", "GPU power", powerText, "" });

            var lines = new List<string>();
            bool showFps = settings.ShowFps || (extras.Count == 0 && !settings.ShowGraph);
            if (showFps) lines.Add(fpsText);
            foreach (string[] x in extras) lines.Add(x[0] + " " + x[2]);
            if (fps < 0) lines.Add("PREVIEW");   // sample values while settings are open, not a real reading
            if (source.IsRecording)
            {
                if (lines.Count > 0) lines[0] += " REC";
                else lines.Add("REC");
            }
            overlay.Display(lines.ToArray(), showFps, graph, settings, settings.LayoutFor(exe), area);

            if (!preview || fps >= 0)
            {
                var obs = new List<string>();
                if (showFps) obs.Add(fpsText + " FPS");
                foreach (string[] x in extras) obs.Add(x[1] + " " + x[2] + x[3]);   // e.g. "1% low 48 FPS"
                WriteObs(string.Join("\r\n", obs.ToArray()));
            }

            // Fullscreen games often make their own window topmost when they take focus, which puts it above
            // ours. While the game is in front, claim the top spot on every tick instead of once a second.
            bool gameInFront = fps >= 0 && pid == fgPid;
            if (gameInFront || ++topmostCounter >= settings.UpdatesPerSecond)
            {
                topmostCounter = 0;
                overlay.EnsureTopmost();
            }

            // Exclusive fullscreen bypasses the desktop compositor, so no other window can be drawn over it.
            if (gameInFront)
            {
                int state;
                exclusiveFullscreen = Native.SHQueryUserNotificationState(out state) == 0 && state == 3 /* QUNS_RUNNING_D3D_FULL_SCREEN */;
            }
        }

        const int GraphSpanMs = 2500;   // how much recent time the frame-time graph covers

        // A steady 60 FPS with two hitches, so the graph shows up in the settings preview.
        static double[] SampleGraph()
        {
            var ft = new double[150];
            for (int i = 0; i < ft.Length; i++) ft[i] = 16.67 + Math.Sin(i * 0.7) * 1.2;
            ft[60] = 41;
            ft[110] = 29;
            return ft;
        }

        string lastObs;
        string obsFile = Settings.ObsFile;   // a field so tests can point it elsewhere

        // Keeps Documents\TinyFPS\OBS stats.txt in step with the counter, for an OBS "Text (GDI+)" source
        // set to "Read from file". Written only when the text changes, swapped in whole so OBS never
        // reads half a file. Emptied when the counter hides, or once when the option is turned off.
        void WriteObs(string text)
        {
            if (!settings.ObsOutput)
            {
                if (string.IsNullOrEmpty(lastObs)) return;
                text = "";
            }
            if (text == lastObs) return;
            string file = obsFile, tmp = file + ".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                File.WriteAllText(tmp, text, new UTF8Encoding(true));
                if (File.Exists(file)) File.Replace(tmp, file, null);
                else File.Move(tmp, file);
                lastObs = text;
            }
            catch { /* OBS may be reading it right now: try again next update */ }
        }

        void ToggleBenchmark()
        {
            if (source.IsRecording)
            {
                List<long> stamps = source.StopRecording();
                Benchmark.Result r = Benchmark.Analyze(benchExe, benchStart, stamps);
                if (r == null)
                {
                    tray.ShowBalloonTip(5000, "Benchmark", "No frames were recorded.", ToolTipIcon.Warning);
                    return;
                }
                string file;
                try { file = Benchmark.Save(r, stamps, settings.BenchmarkDir); }
                catch (Exception ex)
                {
                    tray.ShowBalloonTip(8000, "Benchmark not saved", ex.Message, ToolTipIcon.Error);
                    return;
                }
                new BenchmarkResultForm(r, file, TargetArea(shownPid > 0 ? shownPid : Native.ForegroundPid())).Show();
                return;
            }

            int pid = shownPid;
            if (pid <= 0 && !settings.ForegroundMode && settings.AppList().Count > 0) pid = source.MostRecentPid(IsListedApp);
            if (pid <= 0)
            {
                tray.ShowBalloonTip(5000, "Benchmark",
                    "No game found. Start the benchmark (Ctrl+Shift+F9) while the FPS counter is showing.", ToolTipIcon.Info);
                return;
            }
            benchExe = ExeOf(pid);
            benchStart = DateTime.Now;
            source.StartRecording(pid);   // the counter shows "REC" while recording
        }

        void OpenBenchmarkFolder()
        {
            try
            {
                Directory.CreateDirectory(settings.BenchmarkDir);
                Process.Start("explorer.exe", "\"" + settings.BenchmarkDir + "\"");
            }
            catch (Exception ex) { MessageBox.Show("Could not open the benchmarks folder: " + ex.Message, "TinyFPS"); }
        }

        static void OpenHelp()
        {
            string readme = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "README.txt");
            try
            {
                if (File.Exists(readme)) Process.Start("notepad.exe", "\"" + readme + "\"");
                else MessageBox.Show("README.txt wasn't found next to TinyFPS.exe. Reinstall TinyFPS to get it back.", "TinyFPS");
            }
            catch { }
        }

        string StatusText()
        {
            return exclusiveFullscreen
                ? source.Status + ". The game is in exclusive fullscreen: Windows lets nothing draw over it. Use windowed or borderless."
                : source.Status;
        }

        // Client area of the game's window, so the counter sits inside the game even when windowed.
        Rectangle TargetArea(int pid)
        {
            IntPtr fg = Native.GetForegroundWindow();
            uint fgPid;
            Native.GetWindowThreadProcessId(fg, out fgPid);
            IntPtr hwnd = (int)fgPid == pid ? fg : MainWindowOf(pid);
            if (hwnd != IntPtr.Zero && Native.IsWindowVisible(hwnd) && !Native.IsIconic(hwnd))
            {
                Native.RECT rc;
                if (Native.GetClientRect(hwnd, out rc) && rc.Right > 100 && rc.Bottom > 100)
                {
                    var p = new Native.POINT(0, 0);
                    Native.ClientToScreen(hwnd, ref p);
                    return new Rectangle(p.X, p.Y, rc.Right, rc.Bottom);
                }
            }
            return Screen.PrimaryScreen.Bounds;
        }

        IntPtr MainWindowOf(int pid)
        {
            long now = Clock.Now;
            KeyValuePair<long, IntPtr> cached;
            if (windowCache.TryGetValue(pid, out cached) && now - cached.Key < 2000) return cached.Value;
            IntPtr hwnd = IntPtr.Zero;
            try { using (Process p = Process.GetProcessById(pid)) hwnd = p.MainWindowHandle; } catch { }
            if (windowCache.Count > 32) windowCache.Clear();
            windowCache[pid] = new KeyValuePair<long, IntPtr>(now, hwnd);
            return hwnd;
        }

        void ToggleHidden()
        {
            userHidden = !userHidden;
            if (userHidden) overlay.HideOverlay();
        }

        void OpenSettings()
        {
            if (settingsForm != null && !settingsForm.IsDisposed)
            {
                settingsForm.Activate();
                return;
            }
            settingsForm = new SettingsForm(() => settings, ApplySettings, StatusText, RunningGames);
            settingsForm.FormClosed += delegate { settingsForm = null; };
            settingsForm.Show();
        }

        void OpenBorderless()
        {
            if (borderlessForm != null && !borderlessForm.IsDisposed)
            {
                borderlessForm.Activate();
                return;
            }
            borderlessForm = new BorderlessForm(() => settings, ApplyBorderless);
            borderlessForm.FormClosed += delegate { borderlessForm = null; };
            borderlessForm.Show();
        }

        void ApplyBorderless(string apps, bool fill)
        {
            Settings s = settings.Clone();
            s.BorderlessApps = apps;
            s.BorderlessFill = fill;
            settings = s;
            Borderless.ResetAutoState();
            try { settings.Save(); }
            catch (Exception ex) { MessageBox.Show("Could not save settings: " + ex.Message, "TinyFPS"); }
        }

        void ApplySettings(Settings s, bool commit)
        {
            settings = s;
            timer.Interval = 1000 / settings.UpdatesPerSecond;
            if (!commit) return;
            try { settings.Save(); }
            catch (Exception ex) { MessageBox.Show("Could not save settings: " + ex.Message, "TinyFPS"); }
            if (source.Status.StartsWith("Stopped", StringComparison.Ordinal)
                || source.Status.StartsWith("Not started", StringComparison.Ordinal))
                StartSource();
        }

        // The app icon (TinyFPS.ico, embedded by build.bat) at the tray's size for this screen's scaling.
        static Icon MakeIcon()
        {
            using (Stream s = typeof(TrayApp).Assembly.GetManifestResourceStream("TinyFPS.ico"))
                return s != null ? new Icon(s, SystemInformation.SmallIconSize) : SystemIcons.Application;
        }

        void Exit()
        {
            Cleanup();
            ExitThread();
        }

        void Cleanup()
        {
            if (exiting) return;
            exiting = true;
            timer.Stop();
            borderlessTimer.Stop();
            try { Native.UnregisterHotKey(overlay.Handle, HotkeyId); } catch { }
            try { Native.UnregisterHotKey(overlay.Handle, BorderlessHotkeyId); } catch { }
            try { Native.UnregisterHotKey(overlay.Handle, BenchmarkHotkeyId); } catch { }
            WriteObs("");   // don't leave the last numbers showing in OBS
            source.Dispose();
            stats.Dispose();
            tray.Visible = false;
            tray.Dispose();
            overlay.Close();
        }
    }

    // --------------------------------------------------------------- benchmarks

    static class Benchmark
    {
        public class Result
        {
            public string Game;
            public DateTime Start;
            public int Frames;
            public double Seconds, AvgFps, Low1, Low01, MaxFrameMs;
        }

        // Average FPS = frames / time. "1% low" = the FPS you'd get if every frame were as slow as the
        // average of the slowest 1% of frames (the usual reviewer definition); same for 0.1%.
        public static Result Analyze(string game, DateTime start, List<long> stamps)
        {
            if (stamps.Count < 3) return null;
            var ms = new double[stamps.Count - 1];
            for (int i = 1; i < stamps.Count; i++) ms[i - 1] = (stamps[i] - stamps[i - 1]) / 10000.0;
            double total = ms.Sum();
            if (total <= 0) return null;
            double[] slowest = ms.OrderByDescending(x => x).ToArray();
            var r = new Result();
            r.Game = string.IsNullOrEmpty(game) ? "game" : game;
            r.Start = start;
            r.Frames = ms.Length;
            r.Seconds = total / 1000.0;
            r.AvgFps = ms.Length * 1000.0 / total;
            r.Low1 = 1000.0 / slowest.Take(Math.Max(1, (int)Math.Ceiling(ms.Length * 0.01))).Average();
            r.Low01 = 1000.0 / slowest.Take(Math.Max(1, (int)Math.Ceiling(ms.Length * 0.001))).Average();
            r.MaxFrameMs = slowest[0];
            return r;
        }

        // One CSV of every frame per run, plus one row per run in Summary.csv. Returns the run's file.
        public static string Save(Result r, List<long> stamps, string folder)
        {
            Directory.CreateDirectory(folder);
            string name = Path.GetFileNameWithoutExtension(r.Game);
            string file = Path.Combine(folder, name + " " + r.Start.ToString("yyyy-MM-dd HH-mm-ss", CultureInfo.InvariantCulture) + ".csv");
            var sb = new StringBuilder();
            sb.AppendLine("Frame,TimeMs,FrameTimeMs,FPS");
            for (int i = 1; i < stamps.Count; i++)
            {
                double t = (stamps[i] - stamps[0]) / 10000.0, ft = (stamps[i] - stamps[i - 1]) / 10000.0;
                sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0},{1:0.000},{2:0.000},{3:0.0}", i, t, ft, ft > 0 ? 1000.0 / ft : 0));
            }
            File.WriteAllText(file, sb.ToString());

            string summary = Path.Combine(folder, "Summary.csv");
            bool header = !File.Exists(summary);
            File.AppendAllText(summary, (header ? "Game,Start,Seconds,Frames,AvgFPS,1%Low,0.1%Low,MaxFrameMs,File\r\n" : "") +
                string.Format(CultureInfo.InvariantCulture, "{0},{1:yyyy-MM-dd HH:mm:ss},{2:0.0},{3},{4:0.0},{5:0.0},{6:0.0},{7:0.0},{8}\r\n",
                    r.Game, r.Start, r.Seconds, r.Frames, r.AvgFps, r.Low1, r.Low01, r.MaxFrameMs, Path.GetFileName(file)));
            return file;
        }
    }

    // Results card shown over the game for a few seconds. Never takes focus, so the game keeps its input.
    // Click it to open the saved CSV's folder.
    class BenchmarkResultForm : Form
    {
        const int WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x8000000, WS_EX_TOPMOST = 0x8;
        readonly System.Windows.Forms.Timer closeTimer = new System.Windows.Forms.Timer();

        public BenchmarkResultForm(Benchmark.Result r, string file, Rectangle area)
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.FromArgb(24, 24, 24);
            ForeColor = Color.White;
            Font = new Font("Consolas", 12f);   // monospace keeps the numbers in a column
            Padding = new Padding(16);
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Cursor = Cursors.Hand;

            var label = new Label();
            label.AutoSize = true;
            label.ForeColor = ForeColor;
            label.BackColor = BackColor;
            label.Text = string.Format(CultureInfo.CurrentCulture,
                "Benchmark: {0}  ({1:0} s, {2:N0} frames)\r\n\r\n" +
                "Average      {3,7:0} FPS\r\n1% low       {4,7:0} FPS\r\n0.1% low     {5,7:0} FPS\r\nWorst frame  {6,7:0.0} ms\r\n\r\n" +
                "Saved in {7}. Click to open.",
                Path.GetFileNameWithoutExtension(r.Game), r.Seconds, r.Frames, r.AvgFps, r.Low1, r.Low01, r.MaxFrameMs,
                Path.GetFileName(Path.GetDirectoryName(file)));
            Controls.Add(label);

            EventHandler open = delegate
            {
                try { Process.Start("explorer.exe", "/select,\"" + file + "\""); } catch { }
                Close();
            };
            Click += open;
            label.Click += open;

            Load += delegate { Location = new Point(area.Left + (area.Width - Width) / 2, area.Top + area.Height / 6); };
            closeTimer.Interval = 15000;
            closeTimer.Tick += delegate { Close(); };
            closeTimer.Start();
            FormClosed += delegate { closeTimer.Dispose(); Font.Dispose(); };
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TOPMOST;
                return cp;
            }
        }

        protected override bool ShowWithoutActivation { get { return true; } }
    }

    // ---------------------------------------------------------------- settings UI

    class SettingsForm : Form
    {
        readonly Settings original;
        readonly Func<Settings> current;
        readonly Action<Settings, bool> apply;

        readonly Func<List<KeyValuePair<string, double>>> runningGames;

        readonly RadioButton rbApps = new RadioButton(), rbForeground = new RadioButton();
        readonly TextBox txtApps = new TextBox(), txtBench = new TextBox();
        readonly CheckBox chkHideInactive = new CheckBox(), chkBold = new CheckBox(), chkOutline = new CheckBox(), chkAutostart = new CheckBox();
        readonly CheckBox chkFps = new CheckBox(), chkCpu = new CheckBox(), chkGpu = new CheckBox();
        readonly CheckBox chkLow1 = new CheckBox(), chkGraph = new CheckBox(), chkObs = new CheckBox();
        readonly CheckBox chkTemp = new CheckBox(), chkClock = new CheckBox(), chkVram = new CheckBox(), chkPower = new CheckBox();
        readonly ComboBox cmbPosition = new ComboBox(), cmbFont = new ComboBox(), cmbLayout = new ComboBox();
        readonly NumericUpDown numX = new NumericUpDown(), numY = new NumericUpDown(), numSize = new NumericUpDown();
        readonly NumericUpDown numOpacity = new NumericUpDown(), numRate = new NumericUpDown(), numWindow = new NumericUpDown();
        readonly Button btnColor = new Button(), btnPick = new Button(), btnResetLayout = new Button();
        readonly Label lblStatus = new Label();
        readonly System.Windows.Forms.Timer statusTimer = new System.Windows.Forms.Timer();
        Color color;
        bool loading, autostartInitial;

        // Layouts being edited: the global one, and each game's own. The combo box picks which one the
        // Position / Offset / Size controls show.
        Layout globalLayout;
        Dictionary<string, Layout> layouts;
        string layoutExe = "";

        static readonly string[] CornerNames = { "Top left", "Top right", "Bottom left", "Bottom right" };
        const string AutoFont = "(Automatic: Unispace, else Consolas)";
        const string AllGames = "All games";

        // The game whose layout is being edited ("" = all games), so the preview uses it.
        public string LayoutExe { get { return layoutExe; } }

        public SettingsForm(Func<Settings> current, Action<Settings, bool> apply, Func<string> statusText,
            Func<List<KeyValuePair<string, double>>> runningGames)
        {
            this.current = current;
            original = current().Clone();
            this.apply = apply;
            this.runningGames = runningGames;

            SuspendLayout();
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = SystemFonts.MessageBoxFont;
            Text = "TinyFPS settings";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            ShowInTaskbar = true;
            TopMost = true;

            var grid = new TableLayoutPanel();
            grid.ColumnCount = 2;
            grid.AutoSize = true;
            grid.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            grid.Padding = new Padding(12);
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            // What to measure
            rbApps.Text = "Only these games:";
            rbApps.AutoSize = true;
            txtApps.Width = 260;
            rbForeground.Text = "Whatever app is in front";
            rbForeground.AutoSize = true;
            chkHideInactive.Text = "Hide when the game isn't the active window";
            chkHideInactive.AutoSize = true;
            btnPick.Text = "Pick...";
            btnPick.AutoSize = true;
            btnPick.Click += delegate { PickGame(); };
            AddRow(grid, "Show counter for", Flow(rbApps, txtApps, btnPick));
            AddRow(grid, "", rbForeground);
            // The two sit in different containers, and Windows only links radio buttons within one
            // container, so make them exclusive by hand: ticking one unticks the other.
            rbApps.CheckedChanged += delegate { if (rbApps.Checked) rbForeground.Checked = false; };
            rbForeground.CheckedChanged += delegate { if (rbForeground.Checked) rbApps.Checked = false; };
            AddRow(grid, "", chkHideInactive);
            AddRow(grid, "", Hint("Comma-separated exe names, e.g. ck3.exe, witcher3.exe. Pick... lists apps drawing frames now."));

            // What the counter shows
            chkFps.Text = "FPS";
            chkCpu.Text = "CPU usage";
            chkGpu.Text = "GPU usage";
            chkLow1.Text = "1% low";
            chkGraph.Text = "Frame-time graph";
            foreach (CheckBox c in new[] { chkFps, chkLow1, chkGraph, chkCpu, chkGpu }) c.AutoSize = true;
            AddRow(grid, "Show", Flow(chkFps, chkLow1, chkGraph));
            AddRow(grid, "", Flow(chkCpu, chkGpu));
            chkTemp.Text = "GPU temperature";
            chkClock.Text = "GPU clock";
            chkVram.Text = "VRAM";
            chkPower.Text = "GPU power";
            foreach (CheckBox c in new[] { chkTemp, chkClock, chkVram, chkPower }) c.AutoSize = true;
            AddRow(grid, "", Flow(chkTemp, chkClock, chkVram, chkPower));
            AddRow(grid, "", Hint("1% low: average FPS of the slowest 1% of frames in the last 10 seconds.\r\nGraph: the last 2.5 seconds of frame times. Spikes are stutters.\r\nGPU temperature, clock and power need a driver that reports them (shows -- if not)."));

            // Layout: global, or per game
            cmbLayout.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbLayout.Width = 200;
            cmbLayout.SelectedIndexChanged += delegate { if (!loading) SelectLayout(); };
            btnResetLayout.Text = "Use All games layout";
            btnResetLayout.AutoSize = true;
            btnResetLayout.Click += delegate { ResetLayout(); };
            AddRow(grid, "Layout for", Flow(cmbLayout, btnResetLayout));
            AddRow(grid, "", Hint("Each game can have its own position and size. Games without one use \"All games\"."));

            cmbPosition.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbPosition.Items.AddRange(CornerNames);
            cmbPosition.Width = 140;
            AddRow(grid, "Position", cmbPosition);

            ConfigNum(numX, 0, 5000, 70);
            ConfigNum(numY, 0, 5000, 70);
            AddRow(grid, "Offset X / Y (px)", Flow(numX, numY));

            ConfigNum(numSize, 6, 400, 70);
            AddRow(grid, "Size (px)", numSize);

            cmbFont.DropDownStyle = ComboBoxStyle.DropDown;
            cmbFont.Width = 260;
            cmbFont.Items.Add(AutoFont);
            cmbFont.Items.AddRange(Fonts.Installed());
            chkBold.Text = "Bold";
            chkBold.AutoSize = true;
            AddRow(grid, "Font", Flow(cmbFont, chkBold));

            btnColor.Width = 70;
            btnColor.FlatStyle = FlatStyle.Flat;
            btnColor.Click += delegate { PickColor(); };
            ConfigNum(numOpacity, 5, 100, 60);
            AddRow(grid, "Color / opacity %", Flow(btnColor, numOpacity));

            chkOutline.Text = "Dark outline (RTSS look, readable on any background)";
            chkOutline.AutoSize = true;
            AddRow(grid, "", chkOutline);

            ConfigNum(numRate, 1, 30, 60);
            AddRow(grid, "Updates per second", numRate);

            ConfigNum(numWindow, 0, 2000, 70);
            numWindow.Increment = 50;
            AddRow(grid, "Averaging window (ms)", numWindow);
            AddRow(grid, "", Hint("0 = latest frame only (most jumpy). 100 with 10 updates/sec counts\r\nevery frame exactly once, so no stutter slips through."));

            // Benchmarks
            txtBench.Width = 260;
            var browseBench = new Button { Text = "Browse...", AutoSize = true };
            browseBench.Click += delegate { BrowseBenchmarkFolder(); };
            var openBench = new Button { Text = "Open", AutoSize = true };
            openBench.Click += delegate
            {
                try { Directory.CreateDirectory(txtBench.Text); Process.Start("explorer.exe", "\"" + txtBench.Text + "\""); }
                catch (Exception ex) { MessageBox.Show(this, "Could not open the folder: " + ex.Message, "TinyFPS"); }
            };
            AddRow(grid, "Benchmarks folder", Flow(txtBench, browseBench, openBench));
            AddRow(grid, "", Hint("Ctrl+Shift+F9 starts and stops a benchmark of the game the counter is showing."));

            // OBS
            chkObs.Text = "Write the stats to a text file for OBS";
            chkObs.AutoSize = true;
            var copyObs = new Button { Text = "Copy file path", AutoSize = true };
            copyObs.Click += delegate { try { Clipboard.SetText(Settings.ObsFile); } catch { } };
            AddRow(grid, "OBS", Flow(chkObs, copyObs));
            AddRow(grid, "", Hint("In OBS, add a \"Text (GDI+)\" source, tick \"Read from file\" and pick this file.\r\nIt shows in recordings and streams, including Game Capture."));

            chkAutostart.Text = "Start with Windows (no UAC prompt)";
            chkAutostart.AutoSize = true;
            AddRow(grid, "", chkAutostart);

            lblStatus.AutoSize = true;
            lblStatus.MaximumSize = new Size(420, 0);
            lblStatus.ForeColor = SystemColors.GrayText;
            AddRow(grid, "Status", lblStatus);

            var ok = new Button { Text = "OK", AutoSize = true };
            var applyBtn = new Button { Text = "Apply", AutoSize = true };
            var cancel = new Button { Text = "Cancel", AutoSize = true };
            ok.Click += delegate { Commit(); Close(); };
            applyBtn.Click += delegate { Commit(); };
            cancel.Click += delegate
            {
                Settings back = this.current().Clone();
                back.CopyCounterFrom(original);
                apply(back, false);
                Close();
            };
            AcceptButton = ok;
            CancelButton = cancel;
            var buttons = Flow(ok, applyBtn, cancel);
            buttons.Anchor = AnchorStyles.Right;
            grid.Controls.Add(buttons, 0, grid.RowCount);
            grid.SetColumnSpan(buttons, 2);
            grid.RowCount++;

            Controls.Add(grid);
            ResumeLayout(false);
            PerformLayout();

            LoadValues(original);
            WireLivePreview();

            statusTimer.Interval = 1000;
            statusTimer.Tick += delegate { lblStatus.Text = statusText(); };
            statusTimer.Start();
            lblStatus.Text = statusText();
            FormClosed += delegate { statusTimer.Stop(); statusTimer.Dispose(); };
        }

        static void ConfigNum(NumericUpDown n, int min, int max, int width)
        {
            n.Minimum = min;
            n.Maximum = max;
            n.Width = width;
        }

        static Label Hint(string text)
        {
            var l = new Label();
            l.Text = text;
            l.AutoSize = true;
            l.ForeColor = SystemColors.GrayText;
            return l;
        }

        static FlowLayoutPanel Flow(params Control[] controls)
        {
            var f = new FlowLayoutPanel();
            f.AutoSize = true;
            f.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            f.WrapContents = false;
            f.Margin = new Padding(0);
            foreach (Control c in controls) f.Controls.Add(c);
            return f;
        }

        static void AddRow(TableLayoutPanel grid, string label, Control control)
        {
            var l = new Label();
            l.Text = label;
            l.AutoSize = true;
            l.Anchor = AnchorStyles.Left;
            l.Margin = new Padding(3, 6, 12, 3);
            grid.Controls.Add(l, 0, grid.RowCount);
            grid.Controls.Add(control, 1, grid.RowCount);
            grid.RowCount++;
        }

        void LoadValues(Settings s)
        {
            loading = true;
            rbApps.Checked = !s.ForegroundMode;
            rbForeground.Checked = s.ForegroundMode;
            txtApps.Text = s.Apps;
            chkHideInactive.Checked = s.HideWhenNotActive;
            chkFps.Checked = s.ShowFps;
            chkCpu.Checked = s.ShowCpu;
            chkGpu.Checked = s.ShowGpu;
            chkLow1.Checked = s.ShowLow1;
            chkTemp.Checked = s.ShowGpuTemp;
            chkClock.Checked = s.ShowGpuClock;
            chkVram.Checked = s.ShowVram;
            chkPower.Checked = s.ShowGpuPower;
            chkGraph.Checked = s.ShowGraph;
            chkObs.Checked = s.ObsOutput;
            globalLayout = s.GlobalLayout();
            layouts = s.Clone().Layouts;
            layoutExe = "";
            FillLayoutList();
            ShowLayout(globalLayout);
            txtBench.Text = s.BenchmarkDir;
            cmbFont.Text = string.IsNullOrEmpty(s.FontName) ? AutoFont : s.FontName;
            chkBold.Checked = s.Bold;
            color = s.TextColor;
            btnColor.BackColor = color;
            numOpacity.Value = s.OpacityPercent;
            chkOutline.Checked = s.Outline;
            numRate.Value = s.UpdatesPerSecond;
            numWindow.Value = s.AveragingMs;
            autostartInitial = Autostart.IsEnabled();
            chkAutostart.Checked = autostartInitial;
            loading = false;
        }

        void WireLivePreview()
        {
            EventHandler live = delegate { if (!loading) apply(Collect(), false); };
            EventHandler layoutLive = delegate { if (!loading) { StoreLayout(); apply(Collect(), false); } };
            cmbPosition.SelectedIndexChanged += layoutLive;
            numX.ValueChanged += layoutLive;
            numY.ValueChanged += layoutLive;
            numSize.ValueChanged += layoutLive;
            cmbFont.SelectedIndexChanged += live;
            cmbFont.Leave += live;
            chkBold.CheckedChanged += live;
            chkFps.CheckedChanged += live;
            chkCpu.CheckedChanged += live;
            chkGpu.CheckedChanged += live;
            chkLow1.CheckedChanged += live;
            foreach (CheckBox c in new[] { chkTemp, chkClock, chkVram, chkPower }) c.CheckedChanged += live;
            chkGraph.CheckedChanged += live;
            chkObs.CheckedChanged += live;
            numOpacity.ValueChanged += live;
            chkOutline.CheckedChanged += live;
            numRate.ValueChanged += live;
            numWindow.ValueChanged += live;
            chkHideInactive.CheckedChanged += live;
        }

        Settings Collect()
        {
            Settings s = current().Clone();
            s.ForegroundMode = rbForeground.Checked;
            s.Apps = txtApps.Text.Trim();
            s.HideWhenNotActive = chkHideInactive.Checked;
            s.ShowFps = chkFps.Checked;
            s.ShowCpu = chkCpu.Checked;
            s.ShowGpu = chkGpu.Checked;
            s.ShowLow1 = chkLow1.Checked;
            s.ShowGpuTemp = chkTemp.Checked;
            s.ShowGpuClock = chkClock.Checked;
            s.ShowVram = chkVram.Checked;
            s.ShowGpuPower = chkPower.Checked;
            s.ShowGraph = chkGraph.Checked;
            s.ObsOutput = chkObs.Checked;
            s.Position = globalLayout.Position;
            s.OffsetX = globalLayout.OffsetX;
            s.OffsetY = globalLayout.OffsetY;
            s.FontSize = globalLayout.FontSize;
            s.Layouts = new Dictionary<string, Layout>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in layouts) s.Layouts[kv.Key] = kv.Value.Clone();
            string bench = txtBench.Text.Trim();
            s.BenchmarkFolder = "";
            if (!string.Equals(bench, s.BenchmarkDir, StringComparison.OrdinalIgnoreCase)) s.BenchmarkFolder = bench;
            string font = cmbFont.Text.Trim();
            s.FontName = font == AutoFont ? "" : font;
            s.Bold = chkBold.Checked;
            s.TextColor = color;
            s.OpacityPercent = (int)numOpacity.Value;
            s.Outline = chkOutline.Checked;
            s.UpdatesPerSecond = (int)numRate.Value;
            s.AveragingMs = (int)numWindow.Value;
            s.Clamp();
            return s;
        }

        void Commit()
        {
            Settings s = Collect();
            apply(s, true);
            CopyInto(s, original);   // "Cancel" after "Apply" keeps what was applied

            if (chkAutostart.Checked != autostartInitial)
            {
                string error = chkAutostart.Checked ? Autostart.Enable() : Autostart.Disable();
                if (error != null) MessageBox.Show(this, error, "TinyFPS");
                autostartInitial = Autostart.IsEnabled();
                chkAutostart.Checked = autostartInitial;
            }
        }

        static void CopyInto(Settings from, Settings to)
        {
            foreach (var field in typeof(Settings).GetFields()) field.SetValue(to, field.GetValue(from));
        }

        // "All games", then every game that has a layout, is listed, or is drawing frames right now.
        void FillLayoutList()
        {
            var games = new List<string>(layouts.Keys);
            games.AddRange(Settings.ExeList(txtApps.Text));
            try { games.AddRange(runningGames().Select(g => g.Key)); } catch { }
            if (layoutExe.Length > 0) games.Add(layoutExe);
            bool was = loading;
            loading = true;
            cmbLayout.Items.Clear();
            cmbLayout.Items.Add(AllGames);
            foreach (string g in games.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(g => g, StringComparer.OrdinalIgnoreCase))
                cmbLayout.Items.Add(layouts.ContainsKey(g) ? g + "  (own layout)" : g);
            cmbLayout.SelectedIndex = 0;
            for (int i = 1; i < cmbLayout.Items.Count; i++)
                if (string.Equals(ItemExe(i), layoutExe, StringComparison.OrdinalIgnoreCase)) cmbLayout.SelectedIndex = i;
            btnResetLayout.Enabled = layoutExe.Length > 0 && layouts.ContainsKey(layoutExe);
            loading = was;
        }

        string ItemExe(int index)
        {
            if (index <= 0) return "";
            string text = (string)cmbLayout.Items[index];
            int at = text.IndexOf("  (", StringComparison.Ordinal);
            return at >= 0 ? text.Substring(0, at) : text;
        }

        void SelectLayout()
        {
            layoutExe = ItemExe(cmbLayout.SelectedIndex);
            Layout own;
            ShowLayout(layoutExe.Length > 0 && layouts.TryGetValue(layoutExe, out own) ? own : globalLayout);
            btnResetLayout.Enabled = layoutExe.Length > 0 && layouts.ContainsKey(layoutExe);
            apply(Collect(), false);   // the preview follows the selected layout
        }

        void ShowLayout(Layout l)
        {
            bool was = loading;
            loading = true;
            cmbPosition.SelectedIndex = (int)l.Position;
            numX.Value = l.OffsetX;
            numY.Value = l.OffsetY;
            numSize.Value = (decimal)Math.Max(6f, Math.Min(400f, l.FontSize));
            loading = was;
        }

        // Saves the Position / Offset / Size controls into the selected layout. Editing a game that had no
        // layout of its own gives it one.
        void StoreLayout()
        {
            var l = new Layout();
            l.Position = (Corner)Math.Max(0, cmbPosition.SelectedIndex);
            l.OffsetX = (int)numX.Value;
            l.OffsetY = (int)numY.Value;
            l.FontSize = (float)numSize.Value;
            if (layoutExe.Length == 0) { globalLayout = l; return; }
            bool isNew = !layouts.ContainsKey(layoutExe);
            layouts[layoutExe] = l;
            if (isNew) FillLayoutList();
        }

        void ResetLayout()
        {
            if (layoutExe.Length == 0) return;
            layouts.Remove(layoutExe);
            FillLayoutList();
            ShowLayout(globalLayout);
            apply(Collect(), false);
        }

        void PickGame()
        {
            var menu = new ContextMenuStrip();
            List<KeyValuePair<string, double>> games;
            try { games = runningGames(); } catch { games = new List<KeyValuePair<string, double>>(); }
            if (games.Count == 0)
                menu.Items.Add(new ToolStripMenuItem("No apps are drawing frames right now. Start the game first.") { Enabled = false });
            foreach (var g in games)
            {
                string exe = g.Key;
                menu.Items.Add(new ToolStripMenuItem(string.Format(CultureInfo.InvariantCulture, "{0}   ({1:0} FPS)", exe, g.Value), null, delegate
                {
                    List<string> apps = Settings.ExeList(txtApps.Text);
                    if (!apps.Any(a => string.Equals(a, exe, StringComparison.OrdinalIgnoreCase))) apps.Add(exe);
                    txtApps.Text = string.Join(", ", apps.ToArray());
                    rbApps.Checked = true;
                    FillLayoutList();
                }));
            }
            menu.Closed += delegate { BeginInvoke((Action)menu.Dispose); };
            menu.Show(btnPick, new Point(0, btnPick.Height));
        }

        void BrowseBenchmarkFolder()
        {
            using (var dlg = new FolderBrowserDialog())
            {
                dlg.Description = "Folder for benchmark results:";
                if (Directory.Exists(txtBench.Text)) dlg.SelectedPath = txtBench.Text;
                if (dlg.ShowDialog(this) == DialogResult.OK) txtBench.Text = dlg.SelectedPath;
            }
        }

        void PickColor()
        {
            using (var dlg = new ColorDialog())
            {
                dlg.FullOpen = true;
                dlg.Color = color;
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                color = dlg.Color;
                btnColor.BackColor = color;
                apply(Collect(), false);
            }
        }
    }

    // ---------------------------------------------------------- borderless windows

    // Does what the Borderless Gaming app does: strips a window's title bar and frame and
    // sizes it to cover its monitor, so a windowed game looks like fullscreen.
    static class Borderless
    {
        public class WindowInfo
        {
            public IntPtr Handle;
            public string Title;
            public string Exe;
            public int Pid;
            public bool IsBorderless;
            public int Width, Height;
        }

        class SavedState { public long Style, ExStyle; public Native.RECT Rect; public bool WasMaximized; }
        class AutoState { public long FirstSeen, LastApply; public int Count; }

        const int GWL_STYLE = -16, GWL_EXSTYLE = -20;
        const long WS_CAPTION = 0x00C00000, WS_THICKFRAME = 0x00040000, WS_SYSMENU = 0x00080000;
        const long WS_MINIMIZEBOX = 0x00020000, WS_MAXIMIZEBOX = 0x00010000, WS_OVERLAPPEDWINDOW = 0x00CF0000;
        const long WS_POPUP = 0x80000000;
        const long WS_EX_DLGMODALFRAME = 0x1, WS_EX_TOOLWINDOW = 0x80, WS_EX_WINDOWEDGE = 0x100;
        const long WS_EX_CLIENTEDGE = 0x200, WS_EX_STATICEDGE = 0x20000;
        const uint SWP_NOZORDER = 0x4, SWP_NOACTIVATE = 0x10, SWP_FRAMECHANGED = 0x20, SWP_SHOWWINDOW = 0x40;
        const uint SWP_NOOWNERZORDER = 0x200;
        const int SW_RESTORE = 9, SW_MAXIMIZE = 3;

        static readonly Dictionary<IntPtr, SavedState> saved = new Dictionary<IntPtr, SavedState>();
        static readonly Dictionary<IntPtr, AutoState> auto = new Dictionary<IntPtr, AutoState>();

        delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        struct MONITORINFO { public int cbSize; public Native.RECT rcMonitor, rcWork; public int dwFlags; }

        [DllImport("user32.dll")] static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder sb, int max);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder sb, int max);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Native.RECT r);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);
        [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr mon, ref MONITORINFO mi);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] static extern IntPtr GetWindowLongPtr64(IntPtr h, int i);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] static extern int GetWindowLong32(IntPtr h, int i);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] static extern IntPtr SetWindowLongPtr64(IntPtr h, int i, IntPtr v);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongW")] static extern int SetWindowLong32(IntPtr h, int i, int v);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int value, int size);

        static long GetLong(IntPtr h, int index)
        {
            return IntPtr.Size == 8 ? GetWindowLongPtr64(h, index).ToInt64() : (uint)GetWindowLong32(h, index);
        }

        static void SetLong(IntPtr h, int index, long value)
        {
            if (IntPtr.Size == 8) SetWindowLongPtr64(h, index, new IntPtr(value));
            else SetWindowLong32(h, index, unchecked((int)value));
        }

        static bool HasFrame(IntPtr h)
        {
            return (GetLong(h, GWL_STYLE) & (WS_CAPTION | WS_THICKFRAME)) != 0;
        }

        static string ExeOf(int pid, Dictionary<int, string> cache)
        {
            string name;
            if (cache.TryGetValue(pid, out name)) return name;
            try { using (Process p = Process.GetProcessById(pid)) name = p.ProcessName + ".exe"; }
            catch { name = "?"; }
            cache[pid] = name;
            return name;
        }

        // Top-level app windows a person would recognize: visible, titled, not owned, not tool windows.
        public static List<WindowInfo> ListWindows()
        {
            var result = new List<WindowInfo>();
            var exeCache = new Dictionary<int, string>();
            int self = Process.GetCurrentProcess().Id;
            EnumWindowsProc cb = (h, l) =>
            {
                if (!Native.IsWindowVisible(h) || GetWindow(h, 4 /* GW_OWNER */) != IntPtr.Zero) return true;
                if ((GetLong(h, GWL_EXSTYLE) & WS_EX_TOOLWINDOW) != 0) return true;
                int cloaked;
                if (DwmGetWindowAttribute(h, 14 /* DWMWA_CLOAKED */, out cloaked, 4) == 0 && cloaked != 0) return true;
                var title = new StringBuilder(256);
                GetWindowText(h, title, title.Capacity);
                if (title.Length == 0) return true;
                var cls = new StringBuilder(64);
                GetClassName(h, cls, cls.Capacity);
                string c = cls.ToString();
                if (c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd") return true;
                Native.RECT r;
                if (!GetWindowRect(h, out r) || r.Right - r.Left < 200 || r.Bottom - r.Top < 150) return true;
                uint pid;
                Native.GetWindowThreadProcessId(h, out pid);
                if ((int)pid == self) return true;
                var w = new WindowInfo();
                w.Handle = h;
                w.Title = title.ToString();
                w.Pid = (int)pid;
                w.Exe = ExeOf((int)pid, exeCache);
                w.IsBorderless = !HasFrame(h);
                w.Width = r.Right - r.Left;
                w.Height = r.Bottom - r.Top;
                result.Add(w);
                return true;
            };
            EnumWindows(cb, IntPtr.Zero);
            GC.KeepAlive(cb);
            return result;
        }

        public static bool IsBorderless(IntPtr h) { return IsWindow(h) && !HasFrame(h); }

        // Returns false when the game refused the requested size.
        public static bool Make(IntPtr h, bool fill)
        {
            if (!IsWindow(h)) return false;
            if (!saved.ContainsKey(h) && HasFrame(h))
            {
                var st = new SavedState();
                st.Style = GetLong(h, GWL_STYLE);
                st.ExStyle = GetLong(h, GWL_EXSTYLE);
                st.WasMaximized = IsZoomed(h);
                GetWindowRect(h, out st.Rect);
                saved[h] = st;
            }

            // Measure the content size before the frame goes away (used when not stretching).
            Native.RECT client;
            Native.GetClientRect(h, out client);
            if (IsZoomed(h)) ShowWindow(h, SW_RESTORE);   // a maximized window ignores the new position

            // WS_POPUP matters: for normal (overlapped) windows Windows asks the app for its min/max size
            // on every resize, and games with a fixed-size window answer "my current size". Popup windows
            // skip that check, so the window can actually be stretched.
            long style = (GetLong(h, GWL_STYLE) & ~(WS_CAPTION | WS_THICKFRAME | WS_SYSMENU | WS_MINIMIZEBOX | WS_MAXIMIZEBOX)) | WS_POPUP;
            long ex = GetLong(h, GWL_EXSTYLE) & ~(WS_EX_DLGMODALFRAME | WS_EX_WINDOWEDGE | WS_EX_CLIENTEDGE | WS_EX_STATICEDGE);
            SetLong(h, GWL_STYLE, style);
            SetLong(h, GWL_EXSTYLE, ex);

            Rectangle target = TargetRect(h, fill, client);
            uint flags = SWP_NOZORDER | SWP_NOOWNERZORDER | SWP_SHOWWINDOW;
            Native.SetWindowPos(h, IntPtr.Zero, target.X, target.Y, target.Width, target.Height, flags | SWP_FRAMECHANGED);
            if (!HasSize(h, target))
                Native.SetWindowPos(h, IntPtr.Zero, target.X, target.Y, target.Width, target.Height, flags);   // second try
            return HasSize(h, target);
        }

        static Rectangle TargetRect(IntPtr h, bool fill, Native.RECT client)
        {
            Native.RECT mon = MonitorRect(h);
            int mw = mon.Right - mon.Left, mh = mon.Bottom - mon.Top;
            if (!fill && client.Right > 0 && client.Bottom > 0 && client.Right < mw && client.Bottom < mh)
                return new Rectangle(mon.Left + (mw - client.Right) / 2, mon.Top + (mh - client.Bottom) / 2, client.Right, client.Bottom);
            return new Rectangle(mon.Left, mon.Top, mw, mh);
        }

        static bool HasSize(IntPtr h, Rectangle target)
        {
            Native.RECT r;
            GetWindowRect(h, out r);
            return r.Right - r.Left == target.Width && r.Bottom - r.Top == target.Height;
        }

        public static bool FillsMonitor(IntPtr h)
        {
            Native.RECT mon = MonitorRect(h);
            return HasSize(h, new Rectangle(mon.Left, mon.Top, mon.Right - mon.Left, mon.Bottom - mon.Top));
        }

        public static Size MonitorSize(IntPtr h)
        {
            Native.RECT mon = MonitorRect(h);
            return new Size(mon.Right - mon.Left, mon.Bottom - mon.Top);
        }

        public static bool MadeByUs(IntPtr h) { return saved.ContainsKey(h); }

        public static void Restore(IntPtr h)
        {
            if (!IsWindow(h)) return;
            SavedState st;
            if (saved.TryGetValue(h, out st))
            {
                SetLong(h, GWL_STYLE, st.Style);
                SetLong(h, GWL_EXSTYLE, st.ExStyle);
                Native.SetWindowPos(h, IntPtr.Zero, st.Rect.Left, st.Rect.Top, st.Rect.Right - st.Rect.Left, st.Rect.Bottom - st.Rect.Top,
                    SWP_FRAMECHANGED | SWP_NOZORDER | SWP_NOOWNERZORDER | SWP_SHOWWINDOW);
                if (st.WasMaximized) ShowWindow(h, SW_MAXIMIZE);
                saved.Remove(h);
            }
            else
            {
                // Not made borderless by this session: give it a normal frame at 80% of the screen, centered.
                SetLong(h, GWL_STYLE, GetLong(h, GWL_STYLE) | WS_OVERLAPPEDWINDOW);
                Native.RECT mon = MonitorRect(h);
                int mw = mon.Right - mon.Left, mh = mon.Bottom - mon.Top;
                int w = mw * 4 / 5, hgt = mh * 4 / 5;
                Native.SetWindowPos(h, IntPtr.Zero, mon.Left + (mw - w) / 2, mon.Top + (mh - hgt) / 2, w, hgt,
                    SWP_FRAMECHANGED | SWP_NOZORDER | SWP_NOOWNERZORDER | SWP_SHOWWINDOW);
            }
            AutoState a;
            if (auto.TryGetValue(h, out a)) a.Count = int.MaxValue;   // don't let auto-apply undo a manual restore
        }

        public static void ToggleForeground(bool fill)
        {
            IntPtr h = Native.GetForegroundWindow();
            if (h == IntPtr.Zero) return;
            uint pid;
            Native.GetWindowThreadProcessId(h, out pid);
            if ((int)pid == Process.GetCurrentProcess().Id) return;
            if (HasFrame(h)) Make(h, fill);
            else if (saved.ContainsKey(h)) Restore(h);   // never add a frame to a game that's genuinely fullscreen
        }

        static Native.RECT MonitorRect(IntPtr h)
        {
            var mi = new MONITORINFO();
            mi.cbSize = Marshal.SizeOf(typeof(MONITORINFO));
            GetMonitorInfo(MonitorFromWindow(h, 2 /* MONITOR_DEFAULTTONEAREST */), ref mi);
            return mi.rcMonitor;
        }

        public static void ResetAutoState() { auto.Clear(); }

        // Called once a second: makes windows of the listed apps borderless shortly after they appear,
        // and re-applies a few times if the game puts its frame back (e.g. after a resolution change).
        public static void AutoApply(List<string> apps, bool fill)
        {
            foreach (IntPtr dead in auto.Keys.Where(k => !IsWindow(k)).ToList()) auto.Remove(dead);
            foreach (IntPtr dead in saved.Keys.Where(k => !IsWindow(k)).ToList()) saved.Remove(dead);
            if (apps.Count == 0) return;

            long now = Clock.Now;
            foreach (WindowInfo w in ListWindows())
            {
                if (!apps.Any(x => string.Equals(x, w.Exe, StringComparison.OrdinalIgnoreCase))) continue;
                Native.RECT r;
                GetWindowRect(w.Handle, out r);
                if (r.Right - r.Left < 640 || r.Bottom - r.Top < 360) continue;   // skip splash screens and dialogs

                AutoState a;
                if (!auto.TryGetValue(w.Handle, out a))
                {
                    a = new AutoState();
                    a.FirstSeen = now;
                    auto[w.Handle] = a;
                }
                if (Native.IsIconic(w.Handle)) continue;
                if (w.IsBorderless && !(fill && MadeByUs(w.Handle) && !FillsMonitor(w.Handle))) continue;
                if (now - a.FirstSeen < 2000) continue;                      // let the game finish creating its window
                if (a.Count >= 5 || (a.Count > 0 && now - a.LastApply < 3000)) continue;
                Make(w.Handle, fill);
                a.Count++;
                a.LastApply = now;
            }
        }
    }

    class BorderlessForm : Form
    {
        readonly Action<string, bool> save;
        readonly ListView list = new ListView();
        readonly TextBox txtApps = new TextBox();
        readonly CheckBox chkFill = new CheckBox();

        public BorderlessForm(Func<Settings> current, Action<string, bool> save)
        {
            this.save = save;

            SuspendLayout();
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = SystemFonts.MessageBoxFont;
            Text = "TinyFPS - borderless windows";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            TopMost = true;

            var grid = new TableLayoutPanel();
            grid.ColumnCount = 1;
            grid.AutoSize = true;
            grid.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            grid.Padding = new Padding(12);

            list.View = View.Details;
            list.FullRowSelect = true;
            list.MultiSelect = false;
            list.HideSelection = false;
            list.Size = new Size(640, 260);
            list.Columns.Add("App", 150);
            list.Columns.Add("Window", 360);
            list.Columns.Add("State", 150);
            list.DoubleClick += delegate { ToggleSelected(); };

            var refresh = Btn("Refresh", delegate { Reload(); });
            var make = Btn("Make borderless", delegate { WithSelected(w => MakeAndReport(w)); });
            var restore = Btn("Restore window", delegate { WithSelected(w => Borderless.Restore(w.Handle)); });
            var always = Btn("Always for this app", delegate { AlwaysForSelected(); });

            txtApps.Width = 640;
            chkFill.Text = "Stretch to fill the screen (unticked: keep the game's size, centered)";
            chkFill.AutoSize = true;

            var saveBtn = Btn("Save", delegate { save(txtApps.Text.Trim(), chkFill.Checked); });
            var close = Btn("Close", delegate { Close(); });
            CancelButton = close;

            grid.Controls.Add(Lbl("Open windows (double-click to toggle):"));
            grid.Controls.Add(list);
            grid.Controls.Add(Row(refresh, make, restore, always));
            grid.Controls.Add(Lbl("Always make these apps borderless (exe names, comma-separated):"));
            grid.Controls.Add(txtApps);
            grid.Controls.Add(chkFill);
            grid.Controls.Add(Hint("Ctrl+Shift+F11 toggles borderless on whatever window is active.\r\n" +
                                   "Set the game itself to Windowed mode first; borderless can't change an exclusive-fullscreen game."));
            var bottom = Row(saveBtn, close);
            bottom.Anchor = AnchorStyles.Right;
            grid.Controls.Add(bottom);
            Controls.Add(grid);
            ResumeLayout(false);
            PerformLayout();

            // Column headers don't scale with DPI on their own.
            using (Graphics g = CreateGraphics())
            {
                float k = g.DpiX / 96f;
                list.Columns[0].Width = (int)(150 * k);
                list.Columns[1].Width = (int)(360 * k);
                list.Columns[2].Width = (int)(150 * k);
            }

            Settings s = current();
            txtApps.Text = s.BorderlessApps;
            chkFill.Checked = s.BorderlessFill;
            Reload();
        }

        static Button Btn(string text, EventHandler click)
        {
            var b = new Button();
            b.Text = text;
            b.AutoSize = true;
            b.Click += click;
            return b;
        }

        static Label Lbl(string text)
        {
            var l = new Label();
            l.Text = text;
            l.AutoSize = true;
            l.Margin = new Padding(3, 8, 3, 3);
            return l;
        }

        static Label Hint(string text)
        {
            Label l = Lbl(text);
            l.ForeColor = SystemColors.GrayText;
            return l;
        }

        static FlowLayoutPanel Row(params Control[] controls)
        {
            var f = new FlowLayoutPanel();
            f.AutoSize = true;
            f.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            f.WrapContents = false;
            f.Margin = new Padding(0);
            foreach (Control c in controls) f.Controls.Add(c);
            return f;
        }

        void Reload()
        {
            IntPtr selected = list.SelectedItems.Count > 0 ? ((Borderless.WindowInfo)list.SelectedItems[0].Tag).Handle : IntPtr.Zero;
            list.BeginUpdate();
            list.Items.Clear();
            foreach (Borderless.WindowInfo w in Borderless.ListWindows().OrderBy(x => x.Exe, StringComparer.OrdinalIgnoreCase))
            {
                string state = (w.IsBorderless ? "Borderless " : "Windowed ") + w.Width + "x" + w.Height;
                var item = new ListViewItem(new[] { w.Exe, w.Title, state });
                item.Tag = w;
                if (w.Handle == selected) item.Selected = true;
                list.Items.Add(item);
            }
            list.EndUpdate();
        }

        void WithSelected(Action<Borderless.WindowInfo> action)
        {
            if (list.SelectedItems.Count == 0)
            {
                MessageBox.Show(this, "Select a window in the list first.", "TinyFPS");
                return;
            }
            action((Borderless.WindowInfo)list.SelectedItems[0].Tag);
            Reload();
        }

        void MakeAndReport(Borderless.WindowInfo w)
        {
            if (Borderless.Make(w.Handle, chkFill.Checked) || !chkFill.Checked) return;
            Size m = Borderless.MonitorSize(w.Handle);
            MessageBox.Show(this,
                w.Exe + " removed its frame but refused to be resized.\r\n\r\n" +
                "Fix: in the game's own settings, set its windowed resolution to " + m.Width + "x" + m.Height +
                " (your screen size). Borderless then fills the screen exactly, with no stretching needed.",
                "TinyFPS");
        }

        void ToggleSelected()
        {
            WithSelected(w =>
            {
                if (Borderless.IsBorderless(w.Handle) && Borderless.MadeByUs(w.Handle)) Borderless.Restore(w.Handle);
                else MakeAndReport(w);
            });
        }

        void AlwaysForSelected()
        {
            WithSelected(w =>
            {
                List<string> apps = Settings.ExeList(txtApps.Text);
                if (!apps.Any(a => string.Equals(a, w.Exe, StringComparison.OrdinalIgnoreCase)))
                {
                    apps.Add(w.Exe);
                    txtApps.Text = string.Join(", ", apps.ToArray());
                }
                save(txtApps.Text.Trim(), chkFill.Checked);
                if (!Borderless.IsBorderless(w.Handle)) MakeAndReport(w);
            });
        }
    }

    // Runs TinyFPS at logon with highest privileges through Task Scheduler, so there's no UAC prompt.
    static class Autostart
    {
        const string TaskName = "TinyFPS";

        static int Schtasks(string args)
        {
            try
            {
                var psi = new ProcessStartInfo("schtasks.exe", args);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                using (Process p = Process.Start(psi))
                {
                    p.StandardOutput.ReadToEnd();
                    p.StandardError.ReadToEnd();
                    p.WaitForExit(10000);
                    return p.ExitCode;
                }
            }
            catch { return -1; }
        }

        public static bool IsEnabled()
        {
            return Schtasks("/Query /TN \"" + TaskName + "\"") == 0;
        }

        public static string Enable()
        {
            string user = WindowsIdentity.GetCurrent().Name;
            string exe = Application.ExecutablePath;
            string xml =
                "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n" +
                "<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">\r\n" +
                "  <Triggers><LogonTrigger><Enabled>true</Enabled><UserId>" + SecurityElement.Escape(user) + "</UserId></LogonTrigger></Triggers>\r\n" +
                "  <Principals><Principal id=\"Author\"><UserId>" + SecurityElement.Escape(user) + "</UserId>" +
                "<LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>\r\n" +
                "  <Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>" +
                "<DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>" +
                "<ExecutionTimeLimit>PT0S</ExecutionTimeLimit><Priority>7</Priority><Enabled>true</Enabled></Settings>\r\n" +
                "  <Actions Context=\"Author\"><Exec><Command>" + SecurityElement.Escape(exe) + "</Command></Exec></Actions>\r\n" +
                "</Task>\r\n";
            string tmp = Path.Combine(Path.GetTempPath(), "TinyFPS_task.xml");
            try
            {
                File.WriteAllText(tmp, xml, Encoding.Unicode);
                int code = Schtasks("/Create /TN \"" + TaskName + "\" /XML \"" + tmp + "\" /F");
                return code == 0 ? null : "Could not create the startup task (schtasks exit code " + code + ").";
            }
            catch (Exception ex) { return "Could not create the startup task: " + ex.Message; }
            finally { try { File.Delete(tmp); } catch { } }
        }

        public static string Disable()
        {
            int code = Schtasks("/Delete /TN \"" + TaskName + "\" /F");
            return code == 0 ? null : "Could not remove the startup task (schtasks exit code " + code + ").";
        }
    }
}
