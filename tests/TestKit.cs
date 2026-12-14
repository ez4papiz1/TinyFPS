// A minimal test runner, so tests build with the same csc.exe as TinyFPS and need no downloads.
// Mark a public static method with [Test]; it passes unless it throws. test.bat compiles this with
// the code under test and the test files, and runs it.
//
// Copyright (C) 2026 ez4papiz1. Licensed under the GNU General Public License v3.0
// or (at your option) any later version. See LICENSE.txt.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;

namespace TestKit
{
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class TestAttribute : Attribute { }

    public class AssertException : Exception
    {
        public AssertException(string message) : base(message) { }
    }

    // Thrown by Assert.Skip: the test can't run here (for example it needs admin rights).
    public class SkipException : Exception
    {
        public SkipException(string reason) : base(reason) { }
    }

    public static class Assert
    {
        public static void Skip(string reason) { throw new SkipException(reason); }

        public static void True(bool condition, string what)
        {
            if (!condition) throw new AssertException(what);
        }

        public static void False(bool condition, string what) { True(!condition, what); }

        public static void Equal<T>(T expected, T actual, string what = null)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
                throw new AssertException((what != null ? what + ": " : "") + "expected <" + expected + "> but was <" + actual + ">");
        }

        public static void Near(double expected, double actual, double tolerance, string what = null)
        {
            if (double.IsNaN(actual) || Math.Abs(expected - actual) > tolerance)
                throw new AssertException((what != null ? what + ": " : "") + "expected " + expected + " ± " + tolerance + " but was " + actual);
        }

        public static void Null(object value, string what) { True(value == null, what + ": expected null but was <" + value + ">"); }

        public static void NotNull(object value, string what) { True(value != null, what + ": was null"); }
    }

    public static class Runner
    {
        [STAThread]
        static int Main(string[] args)
        {
            string filter = args.Length > 0 ? args[0] : null;
            var tests = Assembly.GetExecutingAssembly().GetTypes()
                .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Static))
                .Where(m => m.GetCustomAttributes(typeof(TestAttribute), false).Length > 0)
                .Where(m => filter == null || (m.DeclaringType.Name + "." + m.Name).IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0)
                .OrderBy(m => m.DeclaringType.Name).ThenBy(m => m.Name)
                .ToList();

            bool onActions = Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true";
            string suite = Path.GetFileNameWithoutExtension(Assembly.GetExecutingAssembly().Location);
            var failures = new List<string>();
            int skipped = 0;
            var total = Stopwatch.StartNew();
            foreach (MethodInfo test in tests)
            {
                string name = test.DeclaringType.Name + "." + test.Name;
                var sw = Stopwatch.StartNew();
                try
                {
                    test.Invoke(null, null);
                    Console.WriteLine("  PASS  {0} ({1} ms)", name, sw.ElapsedMilliseconds);
                }
                catch (TargetInvocationException tie)
                {
                    Exception ex = tie.InnerException ?? tie;
                    if (ex is SkipException)
                    {
                        skipped++;
                        Console.WriteLine("  SKIP  {0}: {1}", name, ex.Message);
                        continue;
                    }
                    string message = ex is AssertException ? ex.Message : ex.GetType().Name + ": " + ex.Message;
                    failures.Add(name + ": " + message);
                    Console.WriteLine("  FAIL  {0}: {1}", name, message);
                    if (!(ex is AssertException)) Console.WriteLine(Indent(ex.StackTrace));
                    if (onActions) Console.WriteLine("::error title=Test failed: {0}::{1}", name, message.Replace("\r", "").Replace("\n", " "));
                }
            }

            Console.WriteLine();
            int passed = tests.Count - failures.Count - skipped;
            Console.WriteLine("{0}: {1} passed, {2} failed, {3} skipped ({4} ms)", suite, passed, failures.Count, skipped, total.ElapsedMilliseconds);

            string summary = Environment.GetEnvironmentVariable("GITHUB_STEP_SUMMARY");
            if (onActions && !string.IsNullOrEmpty(summary))
            {
                var sb = new StringBuilder();
                sb.AppendLine("### " + suite + ": " + (failures.Count == 0 ? "✅" : "❌") + " " + passed + " passed, " + failures.Count + " failed, " + skipped + " skipped");
                foreach (string f in failures) sb.AppendLine("- " + f);
                File.AppendAllText(summary, sb.ToString());
            }
            // No tests at all is a failure (a broken build of the suite), unless a filter simply matched none here.
            return failures.Count == 0 && (tests.Count > 0 || filter != null) ? 0 : 1;
        }

        static string Indent(string s)
        {
            return string.Join(Environment.NewLine, (s ?? "").Split('\n').Select(l => "        " + l.TrimEnd('\r')).ToArray());
        }
    }

    // Reaching into private members of the code under test.
    public static class Priv
    {
        const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

        public static object Call(object target, string method, params object[] args)
        {
            Type t = target as Type ?? target.GetType();
            MethodInfo m = t.GetMethods(All).First(x => x.Name == method && x.GetParameters().Length == args.Length);
            try { return m.Invoke(target is Type ? null : target, args); }
            catch (TargetInvocationException tie) { throw tie.InnerException; }
        }

        public static object Get(object target, string field)
        {
            Type t = target as Type ?? target.GetType();
            return t.GetField(field, All).GetValue(target is Type ? null : target);
        }

        public static void Set(object target, string field, object value)
        {
            Type t = target as Type ?? target.GetType();
            t.GetField(field, All).SetValue(target is Type ? null : target, value);
        }
    }

    // A temporary folder that deletes itself.
    public sealed class TempDir : IDisposable
    {
        public readonly string Path;

        public TempDir()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "TinyFPS-tests-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(Path);
        }

        public string File(string name) { return System.IO.Path.Combine(Path, name); }

        public void Dispose()
        {
            try { Directory.Delete(Path, true); } catch { }
        }
    }
}
