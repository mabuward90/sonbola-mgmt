using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LicenceIssuer
{
    static class Program
    {
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool AttachConsole(int processId);
        const int AttachParentProcess = -1;

        [STAThread]
        static int Main(string[] args)
        {
            Settings.Load();
            // the build script's signing step (installer\build-installer.ps1, 2026-11-27): no window, the parent's console, an exit code
            if (ReleaseSigner.IsCommandLine(args))
            {
                AttachConsole(AttachParentProcess);
                using (var stdout = new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true })
                using (var stderr = new StreamWriter(Console.OpenStandardError()) { AutoFlush = true })
                    return ReleaseSigner.RunCommandLine(args, stdout, stderr, ProgramKeys.Update);
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            var form = new MainForm();
            form.OpenFromArgs(args);
            Application.Run(form);
            return 0;
        }
    }
}
