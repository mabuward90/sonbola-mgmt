using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace LicenceIssuer
{
    /// <summary>
    /// The tools the centre still runs: the price quote generator (price-quote\build-quote.py in this repository, Python). It is
    /// copied beside the program at build (price-quote\), so the output folder works on any PC; in the repository it is also
    /// found by walking up from the program to the repository's root, or it is the folder set in «الإعدادات». No PowerShell
    /// script is run any more (owner, 2026-11-18: the centre is the reference, the scripts were deleted).
    /// </summary>
    public static class RepoTools
    {
        public const string QuoteScript = @"price-quote\build-quote.py";

        static bool HasTools(string dir) { return dir != null && File.Exists(Path.Combine(dir, QuoteScript)); }

        /// <summary>The folder holding price-quote\build-quote.py: the one set in the settings, beside the program, or this repository's root.</summary>
        public static string FindToolsFolder()
        {
            if (Settings.ToolsFolder.Length > 0 && HasTools(Settings.ToolsFolder)) return Settings.ToolsFolder;
            try
            {
                string here = AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);
                for (var d = new DirectoryInfo(here); d != null; d = d.Parent)
                    if (HasTools(d.FullName)) return d.FullName;
            }
            catch { }
            return null;
        }

        /// <summary>
        /// Sonbola Desktop's repository (the folder holding «Project 1» and «docs»): an ancestor of the program, or a «digital_gate»
        /// folder beside one (the two repositories are cloned side by side); null on a PC without it.
        /// </summary>
        public static string DesktopRepository()
        {
            // a worktree of the desktop under work names itself (the tests of a branch, 2026-11-27); the folder must be a repository
            string named = Environment.GetEnvironmentVariable("SONBOLA_DESKTOP_REPO");
            if (!string.IsNullOrWhiteSpace(named) && Directory.Exists(Path.Combine(named, "Project 1")) && Directory.Exists(Path.Combine(named, "docs"))) return named;
            try
            {
                for (var d = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory); d != null; d = d.Parent)
                    foreach (var c in new[] { d.FullName, Path.Combine(d.FullName, "digital_gate") })
                        if (Directory.Exists(Path.Combine(c, "Project 1")) && Directory.Exists(Path.Combine(c, "docs"))) return c;
            }
            catch { }
            return null;
        }

        public static string Script(string name)
        {
            string t = FindToolsFolder();
            return t == null ? null : Path.Combine(t, name);
        }

        /// <summary>Sonbola Desktop's docs folder (DesktopRepository), or null on a PC without that repository.</summary>
        public static string DocsFolder()
        {
            string repo = DesktopRepository();
            return repo == null ? null : Path.Combine(repo, "docs");
        }

        /// <summary>python on the PATH (py launcher first), or the one set in «الإعدادات»; null when none.</summary>
        public static string FindPython()
        {
            if (Settings.PythonPath.Length > 0 && File.Exists(Settings.PythonPath)) return Settings.PythonPath;
            foreach (var name in new[] { "py.exe", "python.exe" })
            {
                foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
                {
                    try
                    {
                        string p = Path.Combine(dir.Trim().Trim('"'), name);
                        // the Microsoft Store stub (WindowsApps\python.exe) opens the Store instead of running anything
                        if (File.Exists(p) && p.IndexOf("WindowsApps", StringComparison.OrdinalIgnoreCase) < 0) return p;
                    }
                    catch { }
                }
            }
            return null;
        }

        public sealed class Result
        {
            public int ExitCode;
            public string Output = "", Error = "";
            public bool Ok { get { return ExitCode == 0; } }
            public string All { get { return (Output + (Error.Length > 0 ? Environment.NewLine + Error : "")).Trim(); } }
        }

        /// <summary>Runs a program off the UI thread with no window; UTF-8 output; never throws (the failure is in Result).</summary>
        public static Task<Result> RunAsync(string exe, string arguments, string workingDir = null, int timeoutMs = 120000)
        {
            return Task.Run(() =>
            {
                var r = new Result();
                try
                {
                    var psi = new ProcessStartInfo(exe, arguments)
                    {
                        UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
                        StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
                        WorkingDirectory = workingDir ?? Path.GetTempPath(),
                    };
                    psi.EnvironmentVariables["PYTHONIOENCODING"] = "utf-8";
                    psi.EnvironmentVariables["PYTHONUTF8"] = "1";
                    using (var p = Process.Start(psi))
                    {
                        var outTask = p.StandardOutput.ReadToEndAsync();
                        var errTask = p.StandardError.ReadToEndAsync();
                        if (!p.WaitForExit(timeoutMs)) { try { p.Kill(); } catch { } r.ExitCode = -1; r.Error = "انتهت المهلة ولم ينتهِ الأمر."; return r; }
                        r.ExitCode = p.ExitCode; r.Output = outTask.Result; r.Error = errTask.Result;
                    }
                }
                catch (Exception ex) { r.ExitCode = -1; r.Error = ex.Message; }
                return r;
            });
        }

        public static void OpenFolderOf(string path)
        {
            try
            {
                if (File.Exists(path)) Process.Start("explorer.exe", "/select,\"" + path + "\"");
                else if (Directory.Exists(path)) Process.Start("explorer.exe", "\"" + path + "\"");
            }
            catch { }
        }

        public static void OpenFile(string path)
        {
            try { if (File.Exists(path)) Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); } catch { }
        }
    }
}
