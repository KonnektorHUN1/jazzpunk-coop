// Jazzpunk Co-op installer. Windows Forms on .NET Framework 4.8 (built into Windows 10/11): one exe, nothing else to install.
// Embedded: BepInEx 5.4.21 x86 (MIT), JazzpunkCoop.dll, the BepInEx entrypoint fix Jazzpunk needs.
//
// GUI by default. Command line (used by the test harness; writes to --log <file>):
//   --find                 print the detected game folder
//   --install <dir>        install into <dir> (game root or its "windows" folder)
//   --uninstall <dir>      remove what --install put there
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("Jazzpunk Co-op Installer")]
[assembly: AssemblyProduct("Jazzpunk Co-op (unofficial fan mod)")]
[assembly: AssemblyVersion("0.4.0.0")]

namespace JazzpunkCoopInstaller
{
    static class Core
    {
        public const string AppId = "250260";
        public const string ModVersion = "0.4.0";
        public const string TestedExeSha256 = "cdf38de9bf3df435255f42577eb53f0f9e2e20a11814cba51500669e959f06ab"; // Steam build 2159353
        public const string Manifest = "jazzpunk_coop_installed.txt";
        public static readonly StringBuilder Log = new StringBuilder();
        public static void L(string s) { Log.AppendLine(s); }

        // ---- finding the game ---------------------------------------------------------------------------
        public static List<string> SteamLibraries()
        {
            var libs = new List<string>();
            var roots = new List<string>();
            foreach (var key in new[] { @"HKEY_CURRENT_USER\Software\Valve\Steam|SteamPath", @"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam|InstallPath", @"HKEY_LOCAL_MACHINE\SOFTWARE\Valve\Steam|InstallPath" })
            {
                var p = key.Split('|');
                try { var v = Registry.GetValue(p[0], p[1], null) as string; if (!string.IsNullOrEmpty(v)) roots.Add(v.Replace('/', '\\')); } catch { }
            }
            foreach (var root in roots)
            {
                if (!libs.Contains(root, StringComparer.OrdinalIgnoreCase)) libs.Add(root);
                string vdf = Path.Combine(root, @"steamapps\libraryfolders.vdf");
                if (!File.Exists(vdf)) continue;
                foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\""))
                {
                    string lib = m.Groups[1].Value.Replace(@"\\", @"\");
                    if (!libs.Contains(lib, StringComparer.OrdinalIgnoreCase)) libs.Add(lib);
                }
            }
            return libs;
        }

        public static string FindGame()
        {
            foreach (var lib in SteamLibraries())
            {
                string acf = Path.Combine(lib, @"steamapps\appmanifest_" + AppId + ".acf");
                string dir = null;
                if (File.Exists(acf))
                {
                    var m = Regex.Match(File.ReadAllText(acf), "\"installdir\"\\s+\"([^\"]+)\"");
                    if (m.Success) dir = Path.Combine(lib, @"steamapps\common\" + m.Groups[1].Value);
                }
                if (dir == null) dir = Path.Combine(lib, @"steamapps\common\Jazzpunk");
                string w = WindowsDir(dir);
                if (w != null) return dir;
            }
            try
            {
                var v = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Steam App " + AppId, "InstallLocation", null) as string;
                if (!string.IsNullOrEmpty(v) && WindowsDir(v) != null) return v;
            }
            catch { }
            return null;
        }

        // Accepts the game root (…\Jazzpunk) or its "windows" folder; returns the folder that holds jazzpunk.exe.
        public static string WindowsDir(string dir)
        {
            if (string.IsNullOrEmpty(dir)) return null;
            if (File.Exists(Path.Combine(dir, "jazzpunk.exe"))) return dir;
            string w = Path.Combine(dir, "windows");
            if (File.Exists(Path.Combine(w, "jazzpunk.exe"))) return w;
            return null;
        }

        public static string Sha256(string file)
        {
            using (var s = File.OpenRead(file)) using (var h = SHA256.Create())
                return BitConverter.ToString(h.ComputeHash(s)).Replace("-", "").ToLowerInvariant();
        }

        public static string InstalledVersion(string w)
        {
            string m = Path.Combine(w, Manifest);
            if (!File.Exists(m)) return null;
            foreach (var line in File.ReadAllLines(m)) if (line.StartsWith("# version ")) return line.Substring(10);
            return "?";
        }

        static Stream Res(string name)
        {
            var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
            if (s == null) throw new Exception("missing embedded resource " + name);
            return s;
        }

        // ---- install / uninstall ------------------------------------------------------------------------
        public static void Install(string w)
        {
            var created = new List<string>();
            bool hadBepInEx = File.Exists(Path.Combine(w, @"BepInEx\core\BepInEx.dll"));
            bool ours = File.Exists(Path.Combine(w, Manifest));
            L("Installing into " + w + (hadBepInEx ? (ours ? " (updating a previous Jazzpunk Co-op install)" : " (BepInEx already present: its core is replaced by 5.4.21, other plugins are kept)") : ""));

            using (var zip = new ZipArchive(Res("BepInEx_x86_5.4.21.0.zip"), ZipArchiveMode.Read))
                foreach (var e in zip.Entries)
                {
                    if (string.IsNullOrEmpty(e.Name)) continue; // directory
                    string dest = Path.Combine(w, e.FullName.Replace('/', '\\'));
                    Directory.CreateDirectory(Path.GetDirectoryName(dest));
                    bool existed = File.Exists(dest);
                    e.ExtractToFile(dest, true);
                    if (!existed || ours) created.Add(e.FullName.Replace('/', '\\'));
                }

            Directory.CreateDirectory(Path.Combine(w, @"BepInEx\plugins"));
            using (var src = Res("JazzpunkCoop.dll")) using (var dst = File.Create(Path.Combine(w, @"BepInEx\plugins\JazzpunkCoop.dll"))) src.CopyTo(dst);
            created.Add(@"BepInEx\plugins\JazzpunkCoop.dll");
            using (var src = Res("BepInEx-LICENSE.txt")) using (var dst = File.Create(Path.Combine(w, @"BepInEx\LICENSE-BepInEx.txt"))) src.CopyTo(dst);
            created.Add(@"BepInEx\LICENSE-BepInEx.txt");

            // Jazzpunk (Unity 4.7.2) crashes with BepInEx's default entrypoint (UnityEngine.dll Application..cctor).
            string cfg = Path.Combine(w, @"BepInEx\config\BepInEx.cfg");
            Directory.CreateDirectory(Path.GetDirectoryName(cfg));
            if (!File.Exists(cfg)) created.Add(@"BepInEx\config\BepInEx.cfg");
            SetEntrypoint(cfg);

            var sb = new StringBuilder();
            sb.AppendLine("# Jazzpunk Co-op installer manifest: files the installer created (removed again by Uninstall)");
            sb.AppendLine("# version " + ModVersion);
            sb.AppendLine("# bepinex_was_present " + (hadBepInEx && !ours));
            foreach (var c in created) sb.AppendLine(c);
            File.WriteAllText(Path.Combine(w, Manifest), sb.ToString());
            L("Installed " + created.Count + " files. BepInEx entrypoint set to Assembly-CSharp.dll / SteamManager.Awake.");
        }

        public static void SetEntrypoint(string cfg)
        {
            var lines = File.Exists(cfg) ? new List<string>(File.ReadAllLines(cfg)) : new List<string>();
            int sec = lines.FindIndex(x => x.Trim() == "[Preloader.Entrypoint]");
            if (sec < 0) { lines.Add(""); lines.Add("[Preloader.Entrypoint]"); sec = lines.Count - 1; }
            int end = lines.FindIndex(sec + 1, x => x.Trim().StartsWith("["));
            if (end < 0) end = lines.Count;
            var want = new Dictionary<string, string> { { "Assembly", "Assembly-CSharp.dll" }, { "Type", "SteamManager" }, { "Method", "Awake" } };
            foreach (var k in new List<string>(want.Keys))
            {
                int i = lines.FindIndex(sec + 1, end - sec - 1, x => Regex.IsMatch(x, "^\\s*" + k + "\\s*="));
                if (i >= 0) lines[i] = k + " = " + want[k];
                else { lines.Insert(end, k + " = " + want[k]); end++; }
            }
            File.WriteAllLines(cfg, lines.ToArray());
        }

        public static void Uninstall(string w)
        {
            string m = Path.Combine(w, Manifest);
            if (!File.Exists(m)) throw new Exception("Jazzpunk Co-op is not installed here (no " + Manifest + ").");
            bool bepWasThere = false; int n = 0;
            foreach (var line in File.ReadAllLines(m))
            {
                if (line.StartsWith("# bepinex_was_present ")) bepWasThere = line.EndsWith("True");
                if (line.StartsWith("#") || line.Trim().Length == 0) continue;
                string f = Path.Combine(w, line);
                if (File.Exists(f)) { File.Delete(f); n++; }
            }
            File.Delete(m);
            if (bepWasThere) { string cfg = Path.Combine(w, @"BepInEx\config\BepInEx.cfg"); if (File.Exists(cfg)) L("Note: BepInEx was installed before; its config keeps the Jazzpunk entrypoint fix."); }
            foreach (var d in new[] { @"BepInEx\plugins", @"BepInEx\core", @"BepInEx\config", @"BepInEx\cache", @"BepInEx\patchers", @"BepInEx" })
            {
                string p = Path.Combine(w, d);
                if (Directory.Exists(p) && Directory.GetFileSystemEntries(p).Length == 0) Directory.Delete(p);
            }
            // Leftovers BepInEx writes at runtime (logs, cache, our settings) stay only if BepInEx was there before.
            if (!bepWasThere)
            {
                string cache = Path.Combine(w, @"BepInEx\cache"); // runtime caches BepInEx regenerates
                if (Directory.Exists(cache)) foreach (var f in Directory.GetFiles(cache)) { File.Delete(f); n++; }
                foreach (var f in new[] { @"BepInEx\LogOutput.log", @"BepInEx\config\jazzpunk.coop.cfg", @"BepInEx\cache\coop_human_model.bin", @"BepInEx\cache\harmony_interop_cache.dat", @"BepInEx\config\BepInEx.cfg" })
                { string p = Path.Combine(w, f); if (File.Exists(p)) { File.Delete(p); n++; } }
                foreach (var d in new[] { @"BepInEx\cache", @"BepInEx\config", @"BepInEx\plugins", @"BepInEx\core", @"BepInEx\patchers", @"BepInEx" })
                { string p = Path.Combine(w, d); if (Directory.Exists(p) && Directory.GetFileSystemEntries(p).Length == 0) Directory.Delete(p); }
            }
            L("Removed " + n + " files.");
        }
    }

    // ---- GUI, styled after the game's menu: black, red-orange, white highlight --------------------------
    class MainForm : Form
    {
        static readonly Color Orange = Color.FromArgb(226, 59, 18), Bg = Color.FromArgb(18, 18, 18), Panel = Color.FromArgb(32, 32, 32);
        TextBox _path; Label _status; Button _install, _uninstall, _launch;

        public MainForm()
        {
            Text = "Jazzpunk Co-op Installer " + Core.ModVersion;
            ClientSize = new Size(640, 400); FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false;
            BackColor = Bg; ForeColor = Color.White; Font = new Font("Segoe UI", 10f);
            StartPosition = FormStartPosition.CenterScreen;

            var title = new Label { Text = "JAZZPUNK CO-OP", Font = new Font("Impact", 30f), ForeColor = Orange, AutoSize = true, Location = new Point(24, 16) };
            var sub = new Label { Text = "Unofficial fan mod: online co-op for Jazzpunk: Director's Cut (Steam). Not affiliated with Necrophone Games.", AutoSize = false, Size = new Size(590, 40), Location = new Point(28, 74), ForeColor = Color.Gainsboro };
            var lbl = new Label { Text = "Game folder", AutoSize = true, Location = new Point(28, 126), ForeColor = Orange, Font = new Font("Segoe UI Semibold", 10f) };
            _path = new TextBox { Location = new Point(28, 150), Size = new Size(470, 26), BackColor = Panel, ForeColor = Color.White, BorderStyle = BorderStyle.FixedSingle };
            var browse = Btn("Browse...", new Point(508, 148), 104);
            var find = Btn("Find automatically", new Point(28, 186), 170);
            _install = Btn("Install", new Point(28, 236), 170, true);
            _uninstall = Btn("Uninstall", new Point(208, 236), 130);
            _launch = Btn("Launch from Steam", new Point(348, 236), 170);
            _status = new Label { Location = new Point(28, 286), Size = new Size(590, 100), ForeColor = Color.Gainsboro };
            Controls.AddRange(new Control[] { title, sub, lbl, _path, browse, find, _install, _uninstall, _launch, _status });

            browse.Click += (s, e) => { using (var d = new FolderBrowserDialog { Description = "Choose the Jazzpunk folder (…\\steamapps\\common\\Jazzpunk)" }) if (d.ShowDialog() == DialogResult.OK) { _path.Text = d.SelectedPath; Refresh_(); } };
            find.Click += (s, e) => AutoFind();
            _path.TextChanged += (s, e) => Refresh_();
            _install.Click += (s, e) => Do(true);
            _uninstall.Click += (s, e) => Do(false);
            _launch.Click += (s, e) => { try { Process.Start("steam://rungameid/" + Core.AppId); } catch (Exception ex) { _status.Text = "Could not start Steam: " + ex.Message; } };
            AutoFind();
        }

        Button Btn(string text, Point at, int w, bool primary = false)
        {
            var b = new Button { Text = text, Location = at, Size = new Size(w, 34), FlatStyle = FlatStyle.Flat, BackColor = primary ? Orange : Panel, ForeColor = Color.White, Cursor = Cursors.Hand };
            b.FlatAppearance.BorderColor = Orange; b.FlatAppearance.MouseOverBackColor = primary ? Color.FromArgb(240, 90, 50) : Color.FromArgb(60, 60, 60);
            return b;
        }

        void AutoFind()
        {
            string g = Core.FindGame();
            if (g != null) { _path.Text = g; } else _status.Text = "Jazzpunk was not found automatically. Use Browse to pick the game folder.";
            Refresh_();
        }

        void Refresh_()
        {
            string w = Core.WindowsDir(_path.Text.Trim());
            _install.Enabled = w != null; _uninstall.Enabled = w != null && Core.InstalledVersion(w) != null;
            if (w == null) { if (_path.Text.Length > 0) _status.Text = "jazzpunk.exe not found in this folder."; return; }
            string v = Core.InstalledVersion(w);
            string hash = Core.Sha256(Path.Combine(w, "jazzpunk.exe"));
            _status.Text = "Found Jazzpunk. " + (v != null ? "Jazzpunk Co-op " + v + " is installed (Install updates it)." : "Jazzpunk Co-op is not installed yet.") +
                (hash == Core.TestedExeSha256 ? "" : "\nWarning: this jazzpunk.exe is not the build the mod was tested with (Steam build 2159353). It may still work.");
            _install.Text = v != null ? "Update" : "Install";
        }

        void Do(bool install)
        {
            string w = Core.WindowsDir(_path.Text.Trim());
            if (w == null) return;
            if (Process.GetProcessesByName("jazzpunk").Length > 0) { _status.Text = "Close Jazzpunk first."; return; }
            Core.Log.Length = 0;
            try
            {
                if (install) Core.Install(w); else Core.Uninstall(w);
                _status.Text = Core.Log + (install ? "\nDone. Launch Jazzpunk from Steam, then pick Multiplayer in the main menu." : "\nDone. Jazzpunk is back to normal.");
                Refresh_lite(w);
            }
            catch (UnauthorizedAccessException)
            {
                if (MessageBox.Show(this, "Windows needs administrator rights to write to this folder. Restart the installer as administrator?", "Jazzpunk Co-op", MessageBoxButtons.YesNo) == DialogResult.Yes)
                {
                    try { Process.Start(new ProcessStartInfo(Application.ExecutablePath) { Verb = "runas", UseShellExecute = true }); Close(); } catch { }
                }
            }
            catch (Exception ex) { _status.Text = "Failed: " + ex.Message; }
        }

        void Refresh_lite(string w)
        {
            string v = Core.InstalledVersion(w);
            _install.Text = v != null ? "Update" : "Install"; _uninstall.Enabled = v != null;
        }
    }

    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            if (args.Length == 0)
            {
                Application.EnableVisualStyles();
                Application.Run(new MainForm());
                return 0;
            }
            string log = null; int rc = 0;
            for (int i = 0; i < args.Length - 1; i++) if (args[i] == "--log") log = args[i + 1];
            try
            {
                if (args[0] == "--find") { string g = Core.FindGame(); Core.L("FOUND " + (g ?? "<none>")); rc = g != null ? 0 : 2; }
                else if (args[0] == "--install" || args[0] == "--uninstall")
                {
                    string w = Core.WindowsDir(args[1]);
                    if (w == null) { Core.L("ERROR jazzpunk.exe not found in " + args[1]); rc = 2; }
                    else
                    {
                        Core.L("EXE_SHA256 " + Core.Sha256(Path.Combine(w, "jazzpunk.exe")) + (Core.Sha256(Path.Combine(w, "jazzpunk.exe")) == Core.TestedExeSha256 ? " (tested build)" : " (untested build)"));
                        if (args[0] == "--install") Core.Install(w); else Core.Uninstall(w);
                        Core.L("OK");
                    }
                }
                else { Core.L("usage: --find | --install <dir> | --uninstall <dir> [--log <file>]"); rc = 1; }
            }
            catch (Exception ex) { Core.L("ERROR " + ex); rc = 3; }
            if (log != null) File.WriteAllText(log, Core.Log.ToString());
            return rc;
        }
    }

    static class Ext
    {
        public static bool Contains(this List<string> l, string s, StringComparer c) { foreach (var x in l) if (c.Equals(x, s)) return true; return false; }
    }
}
