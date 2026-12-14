// Unit tests for TinyFPS.cs. Built and run by test.bat.
//
// Copyright (C) 2026 ez4papiz1. Licensed under the GNU General Public License v3.0
// or (at your option) any later version. See LICENSE.txt.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Windows.Forms;
using TestKit;

namespace TinyFps.Tests
{
    static class SettingsTests
    {
        [Test]
        public static void ExeList_AddsExeTrimsAndSplits()
        {
            List<string> list = Settings.ExeList(" ck3 , witcher3.exe ;\"game.exe\";; ");
            Assert.Equal("ck3.exe|witcher3.exe|game.exe", string.Join("|", list.ToArray()));
        }

        [Test]
        public static void ExeList_EmptyOrNull()
        {
            Assert.Equal(0, Settings.ExeList("").Count);
            Assert.Equal(0, Settings.ExeList(null).Count);
        }

        [Test]
        public static void SaveAndLoad_RoundTripEverySetting()
        {
            using (var dir = new TempDir())
            {
                var s = new Settings();
                s.Position = Corner.BottomRight;
                s.OffsetX = 33; s.OffsetY = 44;
                s.FontName = "Consolas"; s.FontSize = 52.5f; s.Bold = false;
                s.TextColor = Color.FromArgb(255, 0, 255);
                s.OpacityPercent = 70; s.Outline = false;
                s.ForegroundMode = true; s.Apps = "a.exe, b.exe"; s.HideWhenNotActive = false;
                s.UpdatesPerSecond = 20; s.AveragingMs = 250;
                s.ShowFps = false; s.ShowCpu = true; s.ShowGpu = true; s.ShowGpuTemp = true; s.ShowGpuClock = true;
                s.ShowVram = true; s.ShowGpuPower = true; s.ShowLow1 = true; s.ShowGraph = true; s.ObsOutput = true;
                s.BenchmarkFolder = @"D:\Bench";
                s.Layouts["ck3.exe"] = Layout.Parse("TopRight,1,2,30");
                s.BorderlessApps = "x.exe"; s.BorderlessFill = false;

                string file = dir.File("settings.ini");
                s.Save(file);
                Settings l = Settings.Load(file);

                foreach (var f in typeof(Settings).GetFields().Where(f => f.Name != "Layouts" && f.Name != "TextColor"))
                    Assert.Equal(Convert.ToString(f.GetValue(s)), Convert.ToString(f.GetValue(l)), f.Name);
                Assert.Equal(s.TextColor.ToArgb(), l.TextColor.ToArgb(), "TextColor");
                Assert.Equal("TopRight,1,2,30", l.LayoutFor("ck3.exe").ToString(), "per-game layout");
            }
        }

        [Test]
        public static void Load_MissingFileGivesDefaults()
        {
            using (var dir = new TempDir())
            {
                Settings s = Settings.Load(dir.File("nope.ini"));
                Assert.Equal("ck3.exe", s.Apps);
                Assert.True(s.ShowFps && !s.ShowCpu && !s.ShowGraph && !s.ObsOutput, "only FPS is on by default");
            }
        }

        [Test]
        public static void Load_BadValuesFallBackOrClamp()
        {
            using (var dir = new TempDir())
            {
                string file = dir.File("settings.ini");
                File.WriteAllLines(file, new[] { "OffsetX=abc", "OffsetY=-50", "FontSize=9999", "Color=#zzzzzz", "Opacity=0",
                                                 "UpdatesPerSecond=1000", "Position=Middle", "Layout.bad.exe=nonsense", "no equals sign", "=x" });
                Settings s = Settings.Load(file);
                var d = new Settings();
                Assert.Equal(d.OffsetX, s.OffsetX, "unparseable number keeps the default");
                Assert.Equal(0, s.OffsetY, "negative offset clamps to 0");
                Assert.Equal(400f, s.FontSize, "font size clamps to 400");
                Assert.Equal(d.TextColor.ToArgb(), s.TextColor.ToArgb(), "bad color keeps the default");
                Assert.Equal(5, s.OpacityPercent, "opacity clamps to 5");
                Assert.Equal(30, s.UpdatesPerSecond, "updates clamp to 30");
                Assert.Equal(d.Position, s.Position, "unknown corner keeps the default");
                Assert.Equal(0, s.Layouts.Count, "bad layout line is ignored");
            }
        }

        [Test]
        public static void Clone_CopiesLayoutsDeeply()
        {
            var s = new Settings();
            s.Layouts["ck3.exe"] = Layout.Parse("TopLeft,10,10,40");
            Settings c = s.Clone();
            c.Layouts["ck3.exe"].OffsetX = 999;
            c.Layouts["other.exe"] = Layout.Parse("TopLeft,0,0,40");
            Assert.Equal(10, s.Layouts["ck3.exe"].OffsetX, "original layout unchanged");
            Assert.Equal(1, s.Layouts.Count, "original has no new layout");
        }

        [Test]
        public static void LayoutFor_IgnoresCaseAndFallsBackToGlobal()
        {
            var s = new Settings();
            s.Layouts["ck3.exe"] = Layout.Parse("BottomLeft,5,6,70");
            Assert.Equal("BottomLeft,5,6,70", s.LayoutFor("CK3.EXE").ToString());
            Assert.Equal(s.GlobalLayout().ToString(), s.LayoutFor("other.exe").ToString());
            Assert.Equal(s.GlobalLayout().ToString(), s.LayoutFor("").ToString());
        }

        [Test]
        public static void BenchmarkDir_DefaultsToDocumentsAndHonoursCustom()
        {
            var s = new Settings();
            Assert.True(s.BenchmarkDir.EndsWith(@"TinyFPS\Benchmarks"), "default ends in TinyFPS\\Benchmarks: " + s.BenchmarkDir);
            s.BenchmarkFolder = @"D:\Elsewhere";
            Assert.Equal(@"D:\Elsewhere", s.BenchmarkDir);
        }
    }

    static class LayoutTests
    {
        [Test]
        public static void Parse_RoundTrips()
        {
            Assert.Equal("BottomRight,30,40,55.5", Layout.Parse("BottomRight,30,40,55.5").ToString());
        }

        [Test]
        public static void Parse_RejectsBadInput()
        {
            foreach (string bad in new[] { "", "nonsense", "TopLeft,1,2", "Middle,1,2,3", "TopLeft,x,2,3", "TopLeft,1,2,3,4" })
                Assert.Null(Layout.Parse(bad), "'" + bad + "'");
        }

        [Test]
        public static void Parse_ClampsValues()
        {
            Assert.Equal("TopLeft,0,5000,400", Layout.Parse("TopLeft,-5,99999,1000").ToString());
            Assert.Equal("TopLeft,0,0,6", Layout.Parse("TopLeft,0,0,1").ToString());
        }
    }

    static class FpsSourceTests
    {
        // Feeds frames into the source the way the ETW callback does: timestamps in 100 ns units.
        static long Feed(FpsSource src, int pid, long swapChain, bool kernel, long stamp, params double[] frameMs)
        {
            foreach (double ms in frameMs)
            {
                stamp += (long)(ms * 10000);
                Priv.Call(src, "Add", pid, kernel ? long.MinValue : swapChain, kernel, stamp);
            }
            return stamp;
        }

        static double[] Repeat(double ms, int count) { return Enumerable.Repeat(ms, count).ToArray(); }

        [Test]
        public static void GetFps_SteadyRate()
        {
            var src = new FpsSource();
            Feed(src, 42, 1, false, 1000000, Repeat(10, 100));
            Assert.Near(100, src.GetFps(42, 100), 0.01, "100 ms window");
            Assert.Near(100, src.GetFps(42, 0), 0.01, "latest frame only");
        }

        [Test]
        public static void GetFps_LatestFrameOnlyFollowsLastFrame()
        {
            var src = new FpsSource();
            long t = Feed(src, 42, 1, false, 1000000, Repeat(10, 20));
            Feed(src, 42, 1, false, t, 20);
            Assert.Near(50, src.GetFps(42, 0), 0.01);
        }

        [Test]
        public static void UnknownProcess_GivesNoReading()
        {
            var src = new FpsSource();
            Feed(src, 42, 1, false, 1000000, Repeat(10, 50));
            Assert.Equal(-1.0, src.GetFps(7, 100), "fps");
            Assert.Equal(-1.0, src.GetLow1(7), "1% low");
            Assert.Null(src.RecentFrameTimes(7, 1000), "frame times");
        }

        [Test]
        public static void Low1_IsAverageOfSlowestOnePercent()
        {
            var src = new FpsSource();
            var frames = new List<double>();
            for (int i = 0; i < 1000; i++) frames.Add(i % 100 == 50 ? 50 : 10);   // 10 slow frames = 1%
            Feed(src, 42, 1, false, 1000000, frames.ToArray());
            Assert.Near(20, src.GetLow1(42), 0.01);
        }

        [Test]
        public static void Low1_NeedsTenFrames()
        {
            var src = new FpsSource();
            Feed(src, 42, 1, false, 1000000, Repeat(10, 6));   // first event only sets the start: 5 intervals
            Assert.Equal(-1.0, src.GetLow1(42));
        }

        [Test]
        public static void OutOfOrderEventsAreIgnored()
        {
            var src = new FpsSource();
            Priv.Call(src, "Add", 42, 1L, false, 1000000L);
            Priv.Call(src, "Add", 42, 1L, false, 1100000L);   // +10 ms
            Priv.Call(src, "Add", 42, 1L, false, 1050000L);   // earlier than the last one: ignored
            Priv.Call(src, "Add", 42, 1L, false, 1200000L);   // +10 ms after the newest
            double[] ft = src.RecentFrameTimes(42, 10000);
            Assert.Equal("10|10", string.Join("|", ft.Select(x => x.ToString("0")).ToArray()));
        }

        [Test]
        public static void LongPausesAreNotFrames()
        {
            var src = new FpsSource();
            long t = Feed(src, 42, 1, false, 1000000, Repeat(10, 5));
            Feed(src, 42, 1, false, t, 6000, 10);   // a 6 s loading screen, then a normal frame
            Assert.False(src.RecentFrameTimes(42, 100000).Any(x => x > 5000), "no frame over 5 s");
        }

        [Test]
        public static void PrefersRuntimeEventsOverKernel()
        {
            var src = new FpsSource();
            Feed(src, 42, 0, true, 1000000, Repeat(5, 200));     // kernel: 200 FPS (e.g. two presents per frame)
            Feed(src, 42, 7, false, 1000000, Repeat(16.667, 60)); // DXGI: 60 FPS
            Assert.Near(60, src.GetFps(42, 200), 0.5);
        }

        [Test]
        public static void PicksTheBusiestSwapChain()
        {
            var src = new FpsSource();
            Feed(src, 42, 1, false, 1000000, Repeat(16.667, 60));   // the game, 60 FPS
            Feed(src, 42, 2, false, 1000000, Repeat(50, 20));       // a launcher overlay, 20 FPS
            Assert.Near(60, src.GetFps(42, 200), 0.5);
        }

        [Test]
        public static void RecentFrameTimes_CoversTheSpan()
        {
            var src = new FpsSource();
            Feed(src, 42, 1, false, 1000000, Repeat(10, 300));
            Assert.Equal(10, src.RecentFrameTimes(42, 100).Length);
        }

        [Test]
        public static void Recording_KeepsOnlyTheGamesMainSwapChain()
        {
            var src = new FpsSource();
            src.StartRecording(42);
            Assert.True(src.IsRecording, "recording");
            Feed(src, 42, 1, false, 1000000, Repeat(10, 10));
            Feed(src, 42, 2, false, 1000000, Repeat(30, 3));
            Feed(src, 99, 1, false, 1000000, Repeat(10, 50));   // another app
            List<long> stamps = src.StopRecording();
            Assert.False(src.IsRecording, "stopped");
            Assert.Equal(10, stamps.Count, "frames of swap chain 1");
        }

        [Test]
        public static void MostRecentPid_RespectsTheFilter()
        {
            var src = new FpsSource();
            Feed(src, 10, 1, false, 1000000, Repeat(10, 5));
            Feed(src, 20, 1, false, 1000000, Repeat(10, 5));
            Assert.Equal(10, src.MostRecentPid(pid => pid == 10));
            Assert.Equal(-1, src.MostRecentPid(pid => false));
        }
    }

    static class BenchmarkTests
    {
        static List<long> Stamps(params double[] frameMs)
        {
            var stamps = new List<long> { 0 };
            foreach (double ms in frameMs) stamps.Add(stamps[stamps.Count - 1] + (long)(ms * 10000));
            return stamps;
        }

        [Test]
        public static void Analyze_Math()
        {
            var frames = new List<double>();
            for (int i = 0; i < 1000; i++) frames.Add(i % 100 == 50 ? 50 : 10);
            Benchmark.Result r = Benchmark.Analyze("ck3.exe", new DateTime(2026, 1, 1), Stamps(frames.ToArray()));
            Assert.Equal(1000, r.Frames, "frames");
            Assert.Near(10.4, r.Seconds, 0.001, "seconds");
            Assert.Near(1000 / 10.4, r.AvgFps, 0.01, "average");
            Assert.Near(20, r.Low1, 0.01, "1% low");
            Assert.Near(20, r.Low01, 0.01, "0.1% low");
            Assert.Near(50, r.MaxFrameMs, 0.001, "worst frame");
        }

        [Test]
        public static void Analyze_TooFewFrames()
        {
            Assert.Null(Benchmark.Analyze("x.exe", DateTime.Now, Stamps(10)), "one frame");
            Assert.Null(Benchmark.Analyze("x.exe", DateTime.Now, new List<long>()), "none");
        }

        [Test]
        public static void Save_WritesCsvAndOneSummaryHeader()
        {
            using (var dir = new TempDir())
            {
                List<long> stamps = Stamps(Enumerable.Repeat(16.0, 100).ToArray());
                Benchmark.Result r = Benchmark.Analyze("ck3.exe", new DateTime(2026, 1, 1, 12, 0, 0), stamps);
                string file = Benchmark.Save(r, stamps, dir.Path);
                Benchmark.Save(r, stamps, dir.Path);
                Assert.Equal("ck3 2026-01-01 12-00-00.csv", Path.GetFileName(file));
                string[] csv = File.ReadAllLines(file);
                Assert.Equal("Frame,TimeMs,FrameTimeMs,FPS", csv[0]);
                Assert.Equal(101, csv.Length, "header + 100 frames");
                string[] summary = File.ReadAllLines(Path.Combine(dir.Path, "Summary.csv"));
                Assert.Equal(3, summary.Length, "header once + 2 runs");
                Assert.True(summary[1].StartsWith("ck3.exe,2026-01-01 12:00:00,1.6,100,62.5,"), summary[1]);
            }
        }
    }

    static class GpuSensorsTests
    {
        [Test]
        public static void FormatBytes()
        {
            Assert.Equal("--", GpuSensors.FormatBytes(-1));
            Assert.Equal("184 MB", GpuSensors.FormatBytes(184L << 20));
            Assert.Equal("1.0 GB", GpuSensors.FormatBytes(1L << 30));
            Assert.Equal("6.2 GB", GpuSensors.FormatBytes((long)(6.2 * (1L << 30))));
        }
    }

    static class OverlayTests
    {
        static Size Render(string[] lines, double[] graph, bool right = false)
        {
            using (var ov = new OverlayForm())
            using (var bmp = (Bitmap)Priv.Call(ov, "Render", lines, true, graph, new Settings(), 40f, right))
                return bmp.Size;
        }

        [Test]
        public static void DigitsDontChangeTheSize()
        {
            Assert.Equal(Render(new[] { "888" }, null), Render(new[] { "111" }, null), "no jitter between numbers");
        }

        [Test]
        public static void LeftAndRightAlignedAreTheSameSize()
        {
            string[] lines = { "144", "CPU 23%", "GPU 87%" };
            Assert.Equal(Render(lines, null, false), Render(lines, null, true));
        }

        [Test]
        public static void GraphAddsHeightAndHandlesEdgeCases()
        {
            Size text = Render(new[] { "60" }, null);
            Size withGraph = Render(new[] { "60" }, Enumerable.Repeat(16.7, 150).ToArray());
            Assert.True(withGraph.Height > text.Height, "graph adds height");
            Render(new string[0], new[] { 16.7, 40.0 });          // graph only
            Render(new[] { "60" }, new double[0]);                 // no frames yet
            Render(new[] { "60" }, new[] { 16.7 });                // a single frame
        }
    }

    static class ObsTests
    {
        static TrayApp App(Settings s, string file)
        {
            var app = (TrayApp)FormatterServices.GetUninitializedObject(typeof(TrayApp));
            Priv.Set(app, "settings", s);
            Priv.Set(app, "obsFile", file);
            return app;
        }

        [Test]
        public static void WritesOnlyWhenTurnedOn()
        {
            using (var dir = new TempDir())
            {
                string file = dir.File("OBS stats.txt");
                Priv.Call(App(new Settings(), file), "WriteObs", "144 FPS");
                Assert.False(File.Exists(file), "off: no file");
                var on = new Settings(); on.ObsOutput = true;
                Priv.Call(App(on, file), "WriteObs", "144 FPS\r\nCPU 23%");
                Assert.Equal("144 FPS\r\nCPU 23%", File.ReadAllText(file));
                Assert.False(File.Exists(file + ".tmp"), "no temp file left");
            }
        }

        [Test]
        public static void BlanksWhenHiddenAndOnceWhenTurnedOff()
        {
            using (var dir = new TempDir())
            {
                string file = dir.File("OBS stats.txt");
                var s = new Settings(); s.ObsOutput = true;
                TrayApp app = App(s, file);
                Priv.Call(app, "WriteObs", "60 FPS");
                Priv.Call(app, "WriteObs", "");
                Assert.Equal("", File.ReadAllText(file), "hidden");
                Priv.Call(app, "WriteObs", "61 FPS");
                Settings off = s.Clone(); off.ObsOutput = false;
                Priv.Set(app, "settings", off);
                Priv.Call(app, "WriteObs", "62 FPS");
                Assert.Equal("", File.ReadAllText(file), "turned off");
            }
        }
    }

    static class SettingsFormTests
    {
        static SettingsForm Form(Settings s)
        {
            Settings live = s;
            return new SettingsForm(() => live, (x, commit) => { live = x; }, () => "",
                () => new List<KeyValuePair<string, double>>());
        }

        [Test]
        public static void ShowCounterForOptionsAreExclusive()
        {
            using (SettingsForm f = Form(new Settings()))
            {
                var apps = (RadioButton)Priv.Get(f, "rbApps");
                var front = (RadioButton)Priv.Get(f, "rbForeground");
                Assert.True(apps.Checked && !front.Checked, "starts on 'Only these games'");
                front.Checked = true;
                Assert.True(!apps.Checked && front.Checked, "ticking 'in front' unticks 'these games'");
                apps.Checked = true;
                Assert.True(apps.Checked && !front.Checked, "and back");
            }
        }

        [Test]
        public static void CollectReadsTheControls()
        {
            using (SettingsForm f = Form(new Settings()))
            {
                ((RadioButton)Priv.Get(f, "rbForeground")).Checked = true;
                ((CheckBox)Priv.Get(f, "chkGraph")).Checked = true;
                ((NumericUpDown)Priv.Get(f, "numSize")).Value = 64;
                var s = (Settings)Priv.Call(f, "Collect");
                Assert.True(s.ForegroundMode, "foreground mode");
                Assert.True(s.ShowGraph, "graph");
                Assert.Equal(64f, s.FontSize, "size");
            }
        }
    }
}
