using System;
using System.Windows.Forms;

namespace LicenceIssuer
{
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Settings.Load();
            var form = new MainForm();
            form.OpenFromArgs(args);
            Application.Run(form);
        }
    }
}
