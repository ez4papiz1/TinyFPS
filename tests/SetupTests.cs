// Unit tests for Setup.cs (the installer and uninstaller). Built and run by test.bat.
//
// Copyright (C) 2026 ez4papiz1. Licensed under the GNU General Public License v3.0
// or (at your option) any later version. See LICENSE.txt.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using TestKit;

namespace TinyFpsSetup.Tests
{
    // When the uninstaller may delete the whole install folder, rather than only TinyFPS's files.
    static class SetupCreatedTests
    {
        const string Folder = @"C:\Program Files\TinyFPS";

        [Test]
        public static void RegisteredWithAnAnswer_UsesIt()
        {
            Assert.True(Uninstaller.SetupCreated(Folder, true, Folder, 1), "created");
            Assert.False(Uninstaller.SetupCreated(Folder, true, Folder, 0), "existed before install");
            Assert.False(Uninstaller.SetupCreated(@"D:\Games\TinyFPS", true, @"D:\Games\TinyFPS", 0), "named TinyFPS but recorded as pre-existing");
        }

        [Test]
        public static void RegisteredElsewhere_IsNotOurs()
        {
            Assert.False(Uninstaller.SetupCreated(Folder, true, @"D:\Other\TinyFPS", 1), "different install location");
        }

        [Test]
        public static void PathsCompareIgnoringCaseAndTrailingSlash()
        {
            Assert.True(Uninstaller.SetupCreated(Folder + @"\", true, @"c:\program files\tinyfps", 1), "case and trailing slash");
        }

        [Test]
        public static void OlderInstallsGoByTheFolderName()
        {
            Assert.True(Uninstaller.SetupCreated(Folder, true, Folder, null), "registered, no CreatedFolder value");
            Assert.True(Uninstaller.SetupCreated(Folder, false, null, null), "not registered at all");
            Assert.False(Uninstaller.SetupCreated(@"D:\MyTools", false, null, null), "a folder with another name");
            Assert.False(Uninstaller.SetupCreated(@"D:\MyTools", true, @"D:\MyTools", null), "registered, other name, no value");
        }
    }

    static class SetupFilesTests
    {
        [Test]
        public static void InstallsTheDocsAndRemovesThemAgain()
        {
            Assert.Equal("README.txt|LICENSE.txt", string.Join("|", Program.DocFiles));
        }

        [Test]
        public static void EmbeddedFilesArePresent()
        {
            // build.bat embeds these; a setup without them would install nothing.
            var names = typeof(Program).Assembly.GetManifestResourceNames();
            foreach (string name in new[] { "TinyFPS.exe", "TinyFPS.ico", "README.txt", "LICENSE.txt" })
                Assert.True(Array.IndexOf(names, name) >= 0, name + " embedded");
        }
    }
}
