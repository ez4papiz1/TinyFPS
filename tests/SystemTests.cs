// End-to-end tests: the real installer and uninstaller, and the real frame-event reader against
// real DirectX frames. They need admin rights, so test.bat runs them only when it runs as admin;
// GitHub Actions always does. Locally they skip themselves if TinyFPS is installed or running, so
// they never touch your own install.
//
// Copyright (C) 2026 ez4papiz1. Licensed under the GNU General Public License v3.0
// or (at your option) any later version. See LICENSE.txt.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using TestKit;

namespace TinyFps.SystemTests
{
    static class Env
    {
        public const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\TinyFPS";

        public static bool OnActions { get { return Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true"; } }

        // Skips locally; on GitHub Actions a test that can't run is a failure, so nothing passes by accident.
        public static void SkipUnless(bool condition, string reason)
        {
            if (condition) return;
            if (OnActions) throw new AssertException("can't run on GitHub Actions: " + reason);
            Assert.Skip(reason);
        }

        public static void RequireAdmin()
        {
            bool admin = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);
            SkipUnless(admin, "needs admin rights (run test.bat as administrator)");
        }

        // Installing, or taking over the frame event session, would disturb a real TinyFPS on this PC.
        public static void RequireNotRunning()
        {
            if (OnActions) return;
            bool running = Process.GetProcessesByName("TinyFPS").Length > 0;
            SkipUnless(!running, "TinyFPS is running; exit it first so the test doesn't close it");
        }

        public static bool Registered()
        {
            using (RegistryKey k = Registry.LocalMachine.OpenSubKey(UninstallKey)) return k != null;
        }

        public static object RegValue(string name)
        {
            using (RegistryKey k = Registry.LocalMachine.OpenSubKey(UninstallKey)) return k == null ? null : k.GetValue(name);
        }
    }

    static class InstallTests
    {
        static string ProgramsShortcut { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), "TinyFPS.lnk"); } }
        static string DesktopShortcut { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory), "TinyFPS.lnk"); } }

        static string Setup()
        {
            string setup = Path.GetFullPath("TinyFPS-Setup.exe");
            Env.SkipUnless(File.Exists(setup), "TinyFPS-Setup.exe not found; run build.bat first");
            return setup;
        }

        static void Prepare()
        {
            Env.RequireAdmin();
            if (!Env.OnActions && Env.Registered()) Assert.Skip("TinyFPS is installed on this PC; uninstall it first so the test can't remove it");
            Env.RequireNotRunning();
        }

        static int Run(string exe, string args)
        {
            var psi = new ProcessStartInfo(exe, args);
            psi.UseShellExecute = false;
            psi.WorkingDirectory = Path.GetTempPath();
            using (Process p = Process.Start(psi))
            {
                Assert.True(p.WaitForExit(60000), Path.GetFileName(exe) + " " + args + " didn't finish within a minute");
                return p.ExitCode;
            }
        }

        static void Install(string folder, string extra = "")
        {
            int code = Run(Setup(), "/silent \"/dir=" + folder + "\" " + extra);
            string log = Path.Combine(Path.GetTempPath(), "TinyFPS-Setup.log");
            Assert.Equal(0, code, "setup exit code" + (File.Exists(log) ? " (log: " + File.ReadAllText(log).Trim() + ")" : ""));
        }

        // Uninstall.exe hands the work to a copy of itself in %TEMP% and exits, so wait for the result.
        static void Uninstall(string folder)
        {
            Assert.Equal(0, Run(Path.Combine(folder, "Uninstall.exe"), "/quiet"), "uninstaller exit code");
            WaitFor(() => !Env.Registered() && !File.Exists(Path.Combine(folder, "TinyFPS.exe")), "the uninstall to finish");
        }

        static void WaitFor(Func<bool> done, string what, int ms = 30000)
        {
            var sw = Stopwatch.StartNew();
            while (!done())
            {
                Assert.True(sw.ElapsedMilliseconds < ms, "timed out waiting for " + what);
                Thread.Sleep(200);
            }
        }

        // Leaves the machine as it was even when a test fails halfway.
        static void CleanUp(TempDir dir)
        {
            try { if (Env.Registered()) Registry.LocalMachine.DeleteSubKeyTree(Env.UninstallKey, false); } catch { }
            foreach (string lnk in new[] { ProgramsShortcut, DesktopShortcut }) try { File.Delete(lnk); } catch { }
            dir.Dispose();
        }

        [Test]
        public static void InstallsAndUninstallsCompletely()
        {
            Prepare();
            var dir = new TempDir();
            try
            {
                string folder = Path.Combine(dir.Path, "TinyFPS");
                Install(folder);

                foreach (string f in new[] { "TinyFPS.exe", "Uninstall.exe", "README.txt", "LICENSE.txt" })
                    Assert.True(File.Exists(Path.Combine(folder, f)), f + " installed");
                Assert.True(File.Exists(ProgramsShortcut), "Start menu shortcut");
                Assert.True(File.Exists(DesktopShortcut), "desktop shortcut");
                string version = FileVersionInfo.GetVersionInfo(Setup()).FileVersion;
                Assert.Equal(version, Env.RegValue("DisplayVersion") + ".0", "Installed apps version matches the setup");
                Assert.Equal(folder, Env.RegValue("InstallLocation") as string, "install location");
                Assert.Equal(1, Env.RegValue("CreatedFolder"), "Setup created the folder");
                Assert.Equal("\"" + folder + "\\Uninstall.exe\" /quiet", Env.RegValue("QuietUninstallString") as string, "quiet uninstall command");

                File.WriteAllText(Path.Combine(folder, "something else.log"), "x");   // must not stop the folder going
                Uninstall(folder);

                WaitFor(() => !Directory.Exists(folder), "the install folder to be removed", 10000);
                Assert.False(File.Exists(ProgramsShortcut), "Start menu shortcut removed");
                Assert.False(File.Exists(DesktopShortcut), "desktop shortcut removed");
            }
            finally { CleanUp(dir); }
        }

        [Test]
        public static void NoDesktopOptionSkipsTheDesktopShortcut()
        {
            Prepare();
            var dir = new TempDir();
            try
            {
                string folder = Path.Combine(dir.Path, "TinyFPS");
                Install(folder, "/nodesktop");
                Assert.True(File.Exists(ProgramsShortcut), "Start menu shortcut");
                Assert.False(File.Exists(DesktopShortcut), "no desktop shortcut");
                Uninstall(folder);
            }
            finally { CleanUp(dir); }
        }

        [Test]
        public static void ExistingFolderKeepsItsOtherFiles()
        {
            Prepare();
            var dir = new TempDir();
            try
            {
                string folder = Path.Combine(dir.Path, "MyTools");
                Directory.CreateDirectory(folder);
                File.WriteAllText(Path.Combine(folder, "my-notes.txt"), "keep me");
                Install(folder);
                Assert.Equal(0, Env.RegValue("CreatedFolder"), "folder existed before install");

                Uninstall(folder);
                Thread.Sleep(1000);
                Assert.True(File.Exists(Path.Combine(folder, "my-notes.txt")), "the user's file is still there");
                Assert.Equal("my-notes.txt", string.Join(",", Directory.GetFiles(folder).Select(Path.GetFileName).ToArray()), "only TinyFPS's files removed");
            }
            finally { CleanUp(dir); }
        }

        [Test]
        public static void ReinstallKeepsOwnershipOfTheFolder()
        {
            Prepare();
            var dir = new TempDir();
            try
            {
                string folder = Path.Combine(dir.Path, "TinyFPS");
                Install(folder);
                Install(folder);   // an update over the existing install
                Assert.Equal(1, Env.RegValue("CreatedFolder"), "still Setup's folder after reinstalling");
                Uninstall(folder);
                WaitFor(() => !Directory.Exists(folder), "the install folder to be removed", 10000);
            }
            finally { CleanUp(dir); }
        }

        [Test]
        public static void SilentInstallRefusesADriveRoot()
        {
            Prepare();
            Assert.Equal(1, Run(Setup(), "/silent /dir=C:\\"), "exit code");   // unquoted: \" would escape the quote
            Assert.False(Env.Registered(), "nothing registered");
        }
    }

    // Draws real DirectX frames at a known rate in this process and checks TinyFPS's frame-event
    // reader (the same code the app uses) counts them right. Uses the GPU if there is one, else
    // Windows' software renderer (WARP), so it also runs on GitHub's GPU-less machines.
    static class FrameCountingTests
    {
        [StructLayout(LayoutKind.Sequential)]
        struct SwapChainDesc
        {
            public uint Width, Height, RefreshNumerator, RefreshDenominator;
            public int Format, ScanlineOrdering, Scaling;
            public uint SampleCount, SampleQuality, BufferUsage, BufferCount;
            public IntPtr OutputWindow;
            public int Windowed, SwapEffect;
            public uint Flags;
        }

        [DllImport("d3d11.dll")]
        static extern int D3D11CreateDeviceAndSwapChain(IntPtr adapter, int driverType, IntPtr software, uint flags,
            IntPtr featureLevels, uint featureLevelCount, uint sdkVersion, ref SwapChainDesc desc,
            out IntPtr swapChain, out IntPtr device, out int featureLevel, out IntPtr context);

        [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint ms);
        [DllImport("winmm.dll")] static extern uint timeEndPeriod(uint ms);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        delegate int PresentFn(IntPtr swapChain, uint syncInterval, uint flags);

        const int TargetFps = 50, FrameMs = 1000 / TargetFps;

        [Test]
        public static void CountsRealDirectXFramesAtTheRightRate()
        {
            Env.RequireAdmin();
            Env.RequireNotRunning();   // the reader takes over the "TinyFPS" event session

            using (var src = new FpsSource())
            {
                src.Start();
                var sw = Stopwatch.StartNew();
                while (src.Status != "Reading frame events")
                {
                    Assert.True(sw.ElapsedMilliseconds < 10000, "frame event session didn't start: " + src.Status);
                    Thread.Sleep(50);
                }

                string error = null;
                int presented = 0;
                var presenter = new Thread(() =>
                {
                    try { presented = Present(4000); }
                    catch (Exception ex) { error = ex.Message; }
                });
                presenter.SetApartmentState(ApartmentState.STA);
                presenter.Start();

                Thread.Sleep(3000);   // let a few seconds of frames arrive
                int pid = Process.GetCurrentProcess().Id;
                double fps = src.GetFps(pid, 1000);
                double[] frames = src.RecentFrameTimes(pid, 2000);
                presenter.Join();

                Assert.Null(error, "drawing frames");
                Assert.True(presented > 100, "presented " + presented + " frames");
                Assert.True(fps > 0, "TinyFPS saw no frames from this process (status: " + src.Status + ")");
                Assert.Near(TargetFps, fps, TargetFps * 0.25, "FPS over the last second");
                Assert.True(frames.Length >= TargetFps, "frame times over 2 s: " + frames.Length);
                Assert.Equal(-1.0, src.GetFps(pid + 100000, 1000), "another process has no reading");
            }
        }

        // Opens a small window with a D3D11 swap chain and presents an empty frame every 20 ms.
        static int Present(int durationMs)
        {
            using (var form = new Form())
            {
                form.FormBorderStyle = FormBorderStyle.None;
                form.ShowInTaskbar = false;
                form.StartPosition = FormStartPosition.Manual;
                form.Bounds = new Rectangle(0, 0, 64, 64);
                form.Show();
                Application.DoEvents();

                var desc = new SwapChainDesc();
                desc.Width = 64; desc.Height = 64;
                desc.Format = 28;            // DXGI_FORMAT_R8G8B8A8_UNORM
                desc.SampleCount = 1;
                desc.BufferUsage = 0x20;     // DXGI_USAGE_RENDER_TARGET_OUTPUT
                desc.BufferCount = 1;
                desc.OutputWindow = form.Handle;
                desc.Windowed = 1;
                desc.SwapEffect = 0;         // DXGI_SWAP_EFFECT_DISCARD

                IntPtr swapChain = IntPtr.Zero, device = IntPtr.Zero, context = IntPtr.Zero;
                int level, hr = -1;
                foreach (int driver in new[] { 1, 5 })   // D3D_DRIVER_TYPE_HARDWARE, then _WARP
                {
                    hr = D3D11CreateDeviceAndSwapChain(IntPtr.Zero, driver, IntPtr.Zero, 0, IntPtr.Zero, 0, 7 /* D3D11_SDK_VERSION */,
                        ref desc, out swapChain, out device, out level, out context);
                    if (hr >= 0) break;
                }
                if (hr < 0) throw new Exception("couldn't create a D3D11 swap chain (0x" + hr.ToString("X8") + ")");

                try
                {
                    // IDXGISwapChain::Present is slot 8 of its vtable (3 IUnknown + 4 IDXGIObject + 1 IDXGIDeviceSubObject).
                    IntPtr vtable = Marshal.ReadIntPtr(swapChain);
                    var present = (PresentFn)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(vtable, 8 * IntPtr.Size), typeof(PresentFn));

                    timeBeginPeriod(1);
                    int frames = 0;
                    var sw = Stopwatch.StartNew();
                    for (long next = FrameMs; sw.ElapsedMilliseconds < durationMs; next += FrameMs)
                    {
                        Application.DoEvents();
                        present(swapChain, 0, 0);
                        frames++;
                        while (sw.ElapsedMilliseconds < next) Thread.Sleep(1);
                    }
                    timeEndPeriod(1);
                    return frames;
                }
                finally
                {
                    if (context != IntPtr.Zero) Marshal.Release(context);
                    if (swapChain != IntPtr.Zero) Marshal.Release(swapChain);
                    if (device != IntPtr.Zero) Marshal.Release(device);
                }
            }
        }
    }
}
