// TinyFPS setup and uninstaller, in one exe.
//
// Run as TinyFPS-Setup.exe it shows a small install wizard. It copies itself into the install folder
// as Uninstall.exe, and run under that name it removes everything again. TinyFPS.exe and the icon are
// embedded by build.bat. Same C# 5 / .NET Framework 4.x compiler as TinyFPS itself.
//
// Copyright (C) 2026 ez4papiz1. Licensed under the GNU General Public License v3.0
// or (at your option) any later version. See LICENSE.txt.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("TinyFPS Setup")]
[assembly: AssemblyProduct("TinyFPS")]
[assembly: AssemblyVersion("1.2.0.0")]
[assembly: AssemblyFileVersion("1.2.0.0")]

namespace TinyFpsSetup
{
    static class Program
    {
        public const string AppName = "TinyFPS";
        public const string Version = "1.2.0";
        public const string AppExe = "TinyFPS.exe";
        public const string UninstallExe = "Uninstall.exe";
        public static readonly string[] DocFiles = { "README.txt", "LICENSE.txt" };
        public const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\TinyFPS";

        // Command line, for scripts, package managers and the end-to-end tests:
        //   TinyFPS-Setup.exe /silent [/dir=<folder>] [/nodesktop]   install with no window; exit code 0 = ok
        //   Uninstall.exe /quiet                                    uninstall with no questions or messages
        // Silent failures are written to %TEMP%\TinyFPS-Setup.log or TinyFPS-Uninstall.log.
        [STAThread]
        static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            string self = Application.ExecutablePath;
            bool quiet = HasArg(args, "/quiet") || HasArg(args, "/silent");

            if (args.Length >= 2 && args[0] == "/uninstall-from-temp")
                Uninstaller.Run(args[1], self, quiet);
            else if (Path.GetFileName(self).StartsWith("Uninstall", StringComparison.OrdinalIgnoreCase))
                Uninstaller.Start(Path.GetDirectoryName(self), self, quiet);
            else if (quiet)
                return SilentInstall(args);
            else
                Application.Run(new SetupForm());
            return 0;
        }

        static int SilentInstall(string[] args)
        {
            try
            {
                string dir = ArgValue(args, "/dir=") ?? SetupForm.DefaultFolder();
                string folder = Path.GetFullPath(dir.Trim().Trim('"')).TrimEnd('\\');
                if (folder.Length <= 3) throw new ArgumentException("Install folder must not be a drive's root: " + folder);
                if (AppIsRunning()) CloseRunningApp();
                SetupForm.Install(folder, !HasArg(args, "/nodesktop"));
                return 0;
            }
            catch (Exception ex)
            {
                Log("TinyFPS-Setup.log", "Install failed: " + ex.Message);
                return 1;
            }
        }

        public static bool HasArg(string[] args, string name)
        {
            foreach (string a in args) if (string.Equals(a, name, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        static string ArgValue(string[] args, string prefix)
        {
            foreach (string a in args)
                if (a.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return a.Substring(prefix.Length);
            return null;
        }

        // Where silent installs and uninstalls report what went wrong.
        public static void Log(string file, string message)
        {
            try { File.AppendAllText(Path.Combine(Path.GetTempPath(), file), DateTime.Now.ToString("s") + "  " + message + Environment.NewLine); }
            catch { }
        }

        public static Icon LoadIcon(int size)
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("TinyFPS.ico"))
                return s == null ? SystemIcons.Application : new Icon(s, size, size);
        }

        public static string ProgramsShortcut
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), AppName + ".lnk"); }
        }

        public static string DesktopShortcut
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory), AppName + ".lnk"); }
        }

        // Closes a running TinyFPS and the frame event session it leaves open when it can't exit cleanly.
        public static void CloseRunningApp()
        {
            foreach (Process p in Process.GetProcessesByName("TinyFPS"))
            {
                try { p.Kill(); p.WaitForExit(5000); } catch { }
                p.Dispose();
            }
            RunHidden("logman.exe", "stop TinyFPS -ets");
        }

        public static bool AppIsRunning()
        {
            Process[] ps = Process.GetProcessesByName("TinyFPS");
            foreach (Process p in ps) p.Dispose();
            return ps.Length > 0;
        }

        public static void RunHidden(string exe, string args)
        {
            try
            {
                var psi = new ProcessStartInfo(exe, args);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                using (Process p = Process.Start(psi)) p.WaitForExit(10000);
            }
            catch { }
        }
    }

    // ------------------------------------------------------------------ install

    class SetupForm : Form
    {
        readonly Label title = new Label(), subtitle = new Label();
        readonly Panel pageFolder = new Panel(), pageDone = new Panel();
        readonly TextBox txtFolder = new TextBox();
        readonly CheckBox chkDesktop = new CheckBox(), chkLaunch = new CheckBox();
        readonly Label lblDone = new Label();
        readonly Button btnNext = new Button(), btnCancel = new Button();
        bool installed;

        public SetupForm()
        {
            SuspendLayout();
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = SystemFonts.MessageBoxFont;
            Text = Program.AppName + " Setup";
            Icon = Program.LoadIcon(32);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = true;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(500, 330);

            // White header with title, subtitle and the app icon, like a classic Windows wizard.
            var header = new Panel { Dock = DockStyle.Top, Height = 70, BackColor = Color.White };
            title.Font = new Font(Font.FontFamily, 11f, FontStyle.Bold);
            title.AutoSize = true;
            title.Location = new Point(18, 14);
            subtitle.AutoSize = true;
            subtitle.Location = new Point(20, 40);
            var logo = new PictureBox { Size = new Size(48, 48), Location = new Point(436, 11), SizeMode = PictureBoxSizeMode.Zoom };
            logo.Image = Program.LoadIcon(48).ToBitmap();
            header.Controls.AddRange(new Control[] { title, subtitle, logo });
            var headerLine = new Label { Dock = DockStyle.Top, Height = 1, BorderStyle = BorderStyle.Fixed3D };

            // Bottom button bar
            var footerLine = new Label { BorderStyle = BorderStyle.Fixed3D, Location = new Point(0, 280), Size = new Size(500, 2) };
            btnNext.Size = new Size(88, 27);
            btnNext.Location = new Point(300, 292);
            btnNext.Click += delegate { Next(); };
            btnCancel.Text = "Cancel";
            btnCancel.Size = new Size(88, 27);
            btnCancel.Location = new Point(396, 292);
            btnCancel.Click += delegate { Close(); };
            AcceptButton = btnNext;
            CancelButton = btnCancel;

            // Page 1: where to install
            pageFolder.Location = new Point(0, 72);
            pageFolder.Size = new Size(500, 206);
            var intro = new Label
            {
                Text = "Setup will install TinyFPS in the following folder. To install in a different folder, click Browse.",
                Location = new Point(20, 18), Size = new Size(460, 36)
            };
            txtFolder.Location = new Point(20, 62);
            txtFolder.Size = new Size(366, 23);
            txtFolder.Text = DefaultFolder();
            var browse = new Button { Text = "Browse...", Location = new Point(396, 60), Size = new Size(88, 27) };
            browse.Click += delegate { Browse(); };
            chkDesktop.Text = "Create a desktop shortcut";
            chkDesktop.Checked = true;
            chkDesktop.AutoSize = true;
            chkDesktop.Location = new Point(20, 104);
            var note = new Label
            {
                Text = "A Start menu shortcut and an uninstaller are added too. TinyFPS needs administrator rights to read frame timing from Windows.",
                Location = new Point(20, 140), Size = new Size(460, 40), ForeColor = SystemColors.GrayText
            };
            pageFolder.Controls.AddRange(new Control[] { intro, txtFolder, browse, chkDesktop, note });

            // Page 2: done
            pageDone.Location = pageFolder.Location;
            pageDone.Size = pageFolder.Size;
            pageDone.Visible = false;
            lblDone.Location = new Point(20, 18);
            lblDone.Size = new Size(460, 80);
            chkLaunch.Text = "Open TinyFPS now";
            chkLaunch.Checked = true;
            chkLaunch.AutoSize = true;
            chkLaunch.Location = new Point(20, 110);
            pageDone.Controls.AddRange(new Control[] { lblDone, chkLaunch });

            Controls.AddRange(new Control[] { pageFolder, pageDone, footerLine, btnNext, btnCancel, headerLine, header });
            ResumeLayout(false);
            ShowFolderPage();
        }

        internal static string DefaultFolder()
        {
            // Reinstall / update: keep the folder it's already in.
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(Program.UninstallKey))
                {
                    string loc = k == null ? null : k.GetValue("InstallLocation") as string;
                    if (!string.IsNullOrEmpty(loc)) return loc;
                }
            }
            catch { }
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Program.AppName);
        }

        void ShowFolderPage()
        {
            title.Text = "Choose install location";
            subtitle.Text = "Choose the folder in which to install TinyFPS " + Program.Version + ".";
            btnNext.Text = "Install";
        }

        void ShowDonePage(string folder)
        {
            installed = true;
            title.Text = "Installation complete";
            subtitle.Text = "TinyFPS is installed on your computer.";
            lblDone.Text = "TinyFPS was installed in:\r\n" + folder + "\r\n\r\n" +
                           "It runs in the system tray, next to the clock. Double-click its icon there for settings.";
            pageFolder.Visible = false;
            pageDone.Visible = true;
            btnNext.Text = "Finish";
            btnCancel.Visible = false;
            CancelButton = btnNext;
        }

        void Browse()
        {
            using (var dlg = new FolderBrowserDialog())
            {
                dlg.Description = "Select the folder to install TinyFPS in:";
                dlg.SelectedPath = Directory.Exists(txtFolder.Text) ? txtFolder.Text : Path.GetDirectoryName(txtFolder.Text);
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                string path = dlg.SelectedPath;
                // Like most installers: picking "C:\Tools" means "C:\Tools\TinyFPS".
                if (!string.Equals(Path.GetFileName(path.TrimEnd('\\')), Program.AppName, StringComparison.OrdinalIgnoreCase))
                    path = Path.Combine(path, Program.AppName);
                txtFolder.Text = path;
            }
        }

        void Next()
        {
            if (installed)
            {
                if (chkLaunch.Checked)
                {
                    try { Process.Start(Path.Combine(txtFolder.Text, Program.AppExe)); }
                    catch (Exception ex) { MessageBox.Show(this, "Could not start TinyFPS: " + ex.Message, Text); }
                }
                Close();
                return;
            }

            string folder = txtFolder.Text.Trim().TrimEnd('\\');
            bool valid;
            try { valid = folder.Length > 3 && Path.IsPathRooted(folder) && Path.GetFullPath(folder) == folder; }
            catch { valid = false; }
            if (!valid)
            {
                MessageBox.Show(this, "Please enter a full folder path, for example C:\\Program Files\\TinyFPS.", Text);
                return;
            }

            if (Program.AppIsRunning())
            {
                if (MessageBox.Show(this, "TinyFPS is running. Setup will close it to continue.", Text,
                        MessageBoxButtons.OKCancel, MessageBoxIcon.Information) != DialogResult.OK) return;
                Program.CloseRunningApp();
            }

            UseWaitCursor = true;
            btnNext.Enabled = btnCancel.Enabled = false;
            try
            {
                Install(folder, chkDesktop.Checked);
                txtFolder.Text = folder;
                ShowDonePage(folder);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "TinyFPS could not be installed:\r\n\r\n" + ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                UseWaitCursor = false;
                btnNext.Enabled = btnCancel.Enabled = true;
            }
        }

        internal static void Install(string folder, bool desktopShortcut)
        {
            // Remember whether this folder is Setup's own, so the uninstaller knows it may remove all of
            // it. Reinstalling over an earlier install keeps the earlier answer.
            bool createdFolder = !Directory.Exists(folder) || Uninstaller.SetupCreated(folder);
            Directory.CreateDirectory(folder);
            string app = Path.Combine(folder, Program.AppExe);
            string uninstaller = Path.Combine(folder, Program.UninstallExe);

            using (Stream src = Assembly.GetExecutingAssembly().GetManifestResourceStream(Program.AppExe))
            {
                if (src == null) throw new InvalidOperationException("This setup file is damaged (TinyFPS.exe is missing from it).");
                using (FileStream dst = WriteWithRetry(app)) src.CopyTo(dst);
            }
            foreach (string doc in Program.DocFiles)
            {
                using (Stream src = Assembly.GetExecutingAssembly().GetManifestResourceStream(doc))
                {
                    if (src == null) continue;
                    using (FileStream dst = WriteWithRetry(Path.Combine(folder, doc))) src.CopyTo(dst);
                }
            }
            string self = Application.ExecutablePath;
            if (!string.Equals(Path.GetFullPath(self), Path.GetFullPath(uninstaller), StringComparison.OrdinalIgnoreCase))
                File.Copy(self, uninstaller, true);

            Shortcut.Create(Program.ProgramsShortcut, app, "Minimal FPS counter");
            if (desktopShortcut) Shortcut.Create(Program.DesktopShortcut, app, "Minimal FPS counter");
            else if (File.Exists(Program.DesktopShortcut)) File.Delete(Program.DesktopShortcut);

            // Shows TinyFPS in Settings > Apps > Installed apps, with an Uninstall button.
            using (RegistryKey k = Registry.LocalMachine.CreateSubKey(Program.UninstallKey))
            {
                k.SetValue("DisplayName", Program.AppName);
                k.SetValue("DisplayVersion", Program.Version);
                k.SetValue("DisplayIcon", app + ",0");
                k.SetValue("InstallLocation", folder);
                k.SetValue("CreatedFolder", createdFolder ? 1 : 0, RegistryValueKind.DWord);
                k.SetValue("UninstallString", "\"" + uninstaller + "\"");
                k.SetValue("QuietUninstallString", "\"" + uninstaller + "\" /quiet");
                k.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"));
                k.SetValue("NoModify", 1, RegistryValueKind.DWord);
                k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                k.SetValue("Publisher", "ez4papiz1");
                k.SetValue("URLInfoAbout", "https://github.com/ez4papiz1/TinyFPS");
                long bytes = Directory.GetFiles(folder).Where(f => new[] { Program.AppExe, Program.UninstallExe }.Concat(Program.DocFiles)
                    .Contains(Path.GetFileName(f), StringComparer.OrdinalIgnoreCase)).Sum(f => new FileInfo(f).Length);
                k.SetValue("EstimatedSize", (int)(bytes / 1024), RegistryValueKind.DWord);
            }
        }

        // An app that was just closed can hold its exe for a moment.
        static FileStream WriteWithRetry(string path)
        {
            for (int i = 0; ; i++)
            {
                try { return new FileStream(path, FileMode.Create, FileAccess.Write); }
                catch (IOException) { if (i >= 20) throw; Thread.Sleep(250); }
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!installed && e.CloseReason == CloseReason.UserClosing && btnNext.Enabled &&
                MessageBox.Show(this, "Are you sure you want to cancel TinyFPS Setup?", Text,
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                e.Cancel = true;
            base.OnFormClosing(e);
        }
    }

    static class Shortcut
    {
        // Uses the Windows Script Host shell object, which every Windows install has.
        public static void Create(string lnkPath, string target, string description)
        {
            Type shellType = Type.GetTypeFromProgID("WScript.Shell");
            object shell = Activator.CreateInstance(shellType);
            object lnk = null;
            try
            {
                lnk = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath });
                Type t = lnk.GetType();
                t.InvokeMember("TargetPath", BindingFlags.SetProperty, null, lnk, new object[] { target });
                t.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, lnk, new object[] { Path.GetDirectoryName(target) });
                t.InvokeMember("Description", BindingFlags.SetProperty, null, lnk, new object[] { description });
                t.InvokeMember("IconLocation", BindingFlags.SetProperty, null, lnk, new object[] { target + ",0" });
                t.InvokeMember("Save", BindingFlags.InvokeMethod, null, lnk, null);
            }
            finally
            {
                if (lnk != null) Marshal.FinalReleaseComObject(lnk);
                Marshal.FinalReleaseComObject(shell);
            }
        }
    }

    // ---------------------------------------------------------------- uninstall

    static class Uninstaller
    {
        // Step 1, from the install folder: confirm, then hand over to a temp copy, because a running exe
        // can't delete itself or the folder it's in.
        public static void Start(string folder, string self, bool quiet)
        {
            if (!quiet && MessageBox.Show("Do you want to completely remove TinyFPS from your computer?", "TinyFPS Uninstall",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            string temp = Path.Combine(Path.GetTempPath(), "TinyFPS-uninstall-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".exe");
            try
            {
                File.Copy(self, temp, true);
                var psi = new ProcessStartInfo(temp, "/uninstall-from-temp \"" + folder + "\"" + (quiet ? " /quiet" : ""));
                psi.UseShellExecute = false;
                psi.WorkingDirectory = Path.GetTempPath();   // not the install folder, or it can't be deleted
                Process.Start(psi).Dispose();
            }
            catch (Exception ex)
            {
                if (quiet) Program.Log("TinyFPS-Uninstall.log", "Uninstall failed: " + ex.Message);
                else MessageBox.Show("TinyFPS could not be removed: " + ex.Message, "TinyFPS Uninstall", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        // Whether Setup made this install folder itself. Installs from before this was recorded count
        // the folder as Setup's own when it's named TinyFPS, which is what Setup always names it.
        public static bool SetupCreated(string folder)
        {
            bool registered = false;
            string loc = null;
            object created = null;
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(Program.UninstallKey))
                {
                    if (k != null)
                    {
                        registered = true;
                        loc = k.GetValue("InstallLocation") as string;
                        created = k.GetValue("CreatedFolder");
                    }
                }
            }
            catch { }
            return SetupCreated(folder, registered, loc, created);
        }

        // The decision itself, kept apart from the registry so it can be tested:
        //  - registered for this folder with a CreatedFolder value: that value
        //  - registered for a different folder: no (this folder isn't TinyFPS's install)
        //  - not registered, or no CreatedFolder value (older installs): yes if it's named TinyFPS
        public static bool SetupCreated(string folder, bool registered, string installLocation, object createdFolder)
        {
            string f = folder.TrimEnd('\\');
            if (registered)
            {
                if (!string.Equals((installLocation ?? "").TrimEnd('\\'), f, StringComparison.OrdinalIgnoreCase)) return false;
                if (createdFolder is int) return (int)createdFolder == 1;
            }
            return string.Equals(Path.GetFileName(f), Program.AppName, StringComparison.OrdinalIgnoreCase);
        }

        // Step 2, from the temp copy. Removes the whole install folder when Setup created it; in a folder
        // you chose that already existed, it removes only Setup's files and leaves everything else.
        public static void Run(string folder, string self, bool quiet)
        {
            string error = null;
            bool folderLeft = false;
            try
            {
                Directory.SetCurrentDirectory(Path.GetTempPath());   // a folder we're "in" can't be deleted
                bool ownFolder = SetupCreated(folder);
                Program.CloseRunningApp();
                Program.RunHidden("schtasks.exe", "/Delete /TN TinyFPS /F");   // "Start with Windows" task

                foreach (string lnk in new[] { Program.DesktopShortcut, Program.ProgramsShortcut })
                    try { if (File.Exists(lnk)) File.Delete(lnk); } catch { }

                foreach (string name in new[] { Program.AppExe, Program.UninstallExe }.Concat(Program.DocFiles))
                    DeleteWithRetry(Path.Combine(folder, name));
                try
                {
                    LeaveFolderInExplorer(folder);
                    if (ownFolder) DeleteFolderWithRetry(folder, true);
                    else if (Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any()) DeleteFolderWithRetry(folder, false);
                }
                catch { folderLeft = true; }   // something has a file in it open: still finish the uninstall

                Registry.LocalMachine.DeleteSubKeyTree(Program.UninstallKey, false);
            }
            catch (Exception ex) { error = ex.Message; }

            if (quiet)
            {
                if (error != null) Program.Log("TinyFPS-Uninstall.log", "Uninstall incomplete: " + error);
                else if (folderLeft) Program.Log("TinyFPS-Uninstall.log", "Removed, but the folder " + folder + " is in use and was left behind.");
            }
            else if (error == null)
                MessageBox.Show("TinyFPS was removed from your computer." +
                    (folderLeft ? "\r\n\r\nThe folder " + folder + " couldn't be removed because something is using it. You can delete it yourself." : "") +
                    "\r\n\r\nYour settings were kept in %APPDATA%\\TinyFPS, in case you reinstall.",
                    "TinyFPS Uninstall", MessageBoxButtons.OK, MessageBoxIcon.Information);
            else
                MessageBox.Show("TinyFPS could not be removed completely: " + error, "TinyFPS Uninstall",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);

            // Delete this temp copy once it has exited.
            var psi = new ProcessStartInfo("cmd.exe", "/c ping -n 3 127.0.0.1 >nul & del /f /q \"" + self + "\"");
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            try { Process.Start(psi).Dispose(); } catch { }
        }

        // A File Explorer window showing the install folder (say, the one Uninstall.exe was started from)
        // keeps it on screen after it's deleted, so it looks like it wasn't. Send such windows to the
        // parent folder first, through the shell's own list of open windows. Best effort only.
        static void LeaveFolderInExplorer(string folder)
        {
            string target = Path.GetFullPath(folder).TrimEnd('\\');
            string parent = Path.GetDirectoryName(target);
            if (string.IsNullOrEmpty(parent)) return;
            object shell = null, windows = null;
            bool moved = false;
            try
            {
                shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
                windows = Com(shell, "Windows", BindingFlags.InvokeMethod);
                int count = (int)Com(windows, "Count", BindingFlags.GetProperty);
                for (int i = 0; i < count; i++)
                {
                    object w = null;
                    try
                    {
                        w = Com(windows, "Item", BindingFlags.InvokeMethod, i);
                        if (w == null) continue;
                        string url = Com(w, "LocationURL", BindingFlags.GetProperty) as string;
                        if (string.IsNullOrEmpty(url) || !url.StartsWith("file:", StringComparison.OrdinalIgnoreCase)) continue;
                        string shown = new Uri(url).LocalPath.TrimEnd('\\');
                        if (!string.Equals(shown, target, StringComparison.OrdinalIgnoreCase) &&
                            !shown.StartsWith(target + "\\", StringComparison.OrdinalIgnoreCase)) continue;
                        Com(w, "Navigate2", BindingFlags.InvokeMethod, parent);
                        moved = true;
                    }
                    catch { }
                    finally { if (w != null && Marshal.IsComObject(w)) Marshal.ReleaseComObject(w); }
                }
            }
            catch { }
            finally
            {
                if (windows != null && Marshal.IsComObject(windows)) Marshal.ReleaseComObject(windows);
                if (shell != null && Marshal.IsComObject(shell)) Marshal.ReleaseComObject(shell);
            }
            if (moved) Thread.Sleep(500);   // let Explorer let go of the folder
        }

        static object Com(object target, string name, BindingFlags kind, params object[] args)
        {
            return target.GetType().InvokeMember(name, kind, null, target, args);
        }

        // An Explorer window showing the folder can hold it for a moment.
        static void DeleteFolderWithRetry(string folder, bool withContents)
        {
            for (int i = 0; Directory.Exists(folder); i++)
            {
                try { Directory.Delete(folder, withContents); }
                catch (Exception) { if (i >= 20) throw; Thread.Sleep(250); }
            }
        }

        // The uninstaller we were started from may take a moment to exit and release Uninstall.exe.
        static void DeleteWithRetry(string path)
        {
            for (int i = 0; File.Exists(path); i++)
            {
                try { File.Delete(path); }
                catch (Exception) { if (i >= 40) throw; Thread.Sleep(250); }
            }
        }
    }
}
