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
                    // the keys file's password: one window for every setup of the call (docs\TWO-KEYS.md); a window only if needed
                    return ReleaseSigner.RunCommandLine(args, stdout, stderr, ProgramKeys.Update, path =>
                    {
                        Application.EnableVisualStyles();
                        Application.SetCompatibleTextRenderingDefault(false);
                        return KeyPrompt.Unlock(null, path, "توقيع إصدار البرنامج من سطر الأوامر: أدخل كلمة مرور ملف المفاتيح مرة واحدة لكل المثبّتات.");
                    });
            }
            // the decrypted keys live only in this run: dropped when the centre closes
            AppDomain.CurrentDomain.ProcessExit += (s, e) => SigningKeys.Close();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            var form = new MainForm();
            form.OpenFromArgs(args);
            Application.Run(form);
            return 0;
        }
    }
}
