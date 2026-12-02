using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace LicenceIssuer
{
    /// <summary>«الإعدادات»: the folders the centre works with (one keys folder for every section), the tools and Python.</summary>
    sealed class SettingsPage : Page
    {
        public override string Title { get { return "الإعدادات"; } }
        public override string Subtitle { get { return "المجلدات التي يعمل بها المركز. تُحفظ في " + Settings.AppDir; } }

        TextBox keysTxt, licencesTxt, quotesTxt, toolsTxt, pythonTxt, vaultUrlTxt;
        Label foundLbl;
        ScrollPage view;

        public override void Build()
        {
            view = new ScrollPage { Dock = DockStyle.Fill };
            var c = view.Content;
            var folders = c.Add(new Card("المجلدات"));
            keysTxt = Path(folders, "مجلد المفاتيح", "كل المفاتيح في مجلد واحد: ملف المفاتيح المشفّر sonbola-keys.sonkeys (مفتاح التراخيص ومفتاح التوقيع) وسر كود المشرف.", true);
            licencesTxt = Path(folders, "مجلد التراخيص", "تُحفظ فيه ملفات .lic وسجل Licences.csv.", true);
            quotesTxt = Path(folders, "مجلد عروض الأسعار", "يُحفظ فيه كل عرض (Word) مع ملف بياناته لفتحه مرة أخرى.", true);

            var tools = c.Add(new Card("الأدوات"));
            toolsTxt = Path(tools, "مجلد مولّد العروض", "فارغ = مجلد price-quote الذي يأتي مع البرنامج، أو مجلد tools في المستودع.", true);
            pythonTxt = Path(tools, "Python", "فارغ = من مسار النظام (py أو python). يُستعمل لبناء عروض الأسعار.", false);
            foundLbl = tools.Add(Theme.Note(""));

            var vault = c.Add(new Card("خزنة المفاتيح على الموقع"));
            vaultUrlTxt = Theme.Input(null, true);
            vault.Add(new Field("العنوان", vaultUrlTxt, "فارغ = " + KeyVaultClient.DefaultUrl + ". https فقط. كلمة مرور ملف المفاتيح لا تُرسل إليه أبداً."));

            var b = c.Add(new HRow { Gap = Theme.Px(10) });
            b.Add(Theme.Primary("حفظ الإعدادات", (s, e) => Save()));
            b.Add(Theme.Secondary("الافتراضي", (s, e) =>
            {
                keysTxt.Text = Settings.DefaultKeysFolder; licencesTxt.Text = Settings.DefaultLicencesFolder; quotesTxt.Text = Settings.DefaultQuotesFolder;
                toolsTxt.Text = pythonTxt.Text = "";
                vaultUrlTxt.Text = KeyVaultClient.DefaultUrl;
            }));

            var about = c.Add(new Card("عن البرنامج"));
            about.Add(Theme.Label(
                "مركز إدارة سنبلة " + MainForm.Version + "\n" +
                "يعمل وحده دون برنامج سنبلة: يتحقق من التراخيص والتواقيع بالمفاتيح العامة نفسها التي يحملها البرنامج (ProgramKeys.cs، ويثبّت تطابقها اختبار).\n" +
                "لا يُرسل أي مفتاح أو سر إلى أي مكان، ولا يعرض محتواه.", Theme.Body(9.5f)));
            Controls.Add(view);
        }

        static TextBox Path(Card card, string label, string hint, bool folder)
        {
            var t = Theme.Input(null, true);
            var r = new HRow { Gap = Theme.Px(8) };
            r.Add(t, 1);
            r.Add(Theme.Secondary("اختيار…", (s, e) =>
            {
                if (folder)
                    using (var d = new FolderBrowserDialog { SelectedPath = Directory.Exists(t.Text) ? t.Text : "", ShowNewFolderButton = true })
                    { if (d.ShowDialog(t.FindForm()) == DialogResult.OK) t.Text = d.SelectedPath; }
                else
                    using (var d = new OpenFileDialog { Filter = "python.exe|python.exe;py.exe|البرامج (*.exe)|*.exe" })
                    { if (d.ShowDialog(t.FindForm()) == DialogResult.OK) t.Text = d.FileName; }
            }));
            card.Add(new Field(label, r, hint));
            return t;
        }

        public override void Opened(object arg)
        {
            keysTxt.Text = Settings.KeysFolder; licencesTxt.Text = Settings.Folder; quotesTxt.Text = Settings.QuotesFolder;
            toolsTxt.Text = Settings.ToolsFolder; pythonTxt.Text = Settings.PythonPath;
            vaultUrlTxt.Text = string.IsNullOrWhiteSpace(Settings.KeyVaultUrl) ? KeyVaultClient.DefaultUrl : Settings.KeyVaultUrl;
            ShowFound();
        }

        void ShowFound()
        {
            string tools = RepoTools.FindToolsFolder(), py = RepoTools.FindPython();
            foundLbl.Text = "مولّد العروض من: " + (tools ?? "لم يُعثر عليه") + "\nPython المستعمل: " + (py ?? "لم يُعثر عليه");
            foundLbl.ForeColor = tools != null && py != null ? Theme.Muted : Theme.Red;
            Ui.Relayout(foundLbl);
        }

        void Save()
        {
            string keys = keysTxt.Text.Trim(), lic = licencesTxt.Text.Trim(), quotes = quotesTxt.Text.Trim(), tools = toolsTxt.Text.Trim(), py = pythonTxt.Text.Trim();
            if (keys.Length == 0 || lic.Length == 0 || quotes.Length == 0) { Shell.Warn("مجلد المفاتيح والتراخيص وعروض الأسعار مطلوبة."); return; }
            if (!Directory.Exists(keys) && !Shell.Ask("مجلد المفاتيح غير موجود:\n" + keys + "\nالحفظ على أي حال؟")) return;
            if (tools.Length > 0 && !File.Exists(System.IO.Path.Combine(tools, RepoTools.QuoteScript))) { Shell.Warn("هذا المجلد لا يحتوي " + RepoTools.QuoteScript + "."); return; }
            if (py.Length > 0 && !File.Exists(py)) { Shell.Warn("ملف Python غير موجود: " + py); return; }
            string vaultUrl = vaultUrlTxt.Text.Trim();
            if (vaultUrl.Length == 0) vaultUrl = KeyVaultClient.DefaultUrl;
            try { new KeyVaultClient(vaultUrl); }
            catch (ArgumentException ex) { Shell.Warn(ex.Message); return; }
            Settings.KeysFolder = keys; Settings.Folder = lic; Settings.QuotesFolder = quotes; Settings.ToolsFolder = tools; Settings.PythonPath = py;
            Settings.KeyVaultUrl = vaultUrl;
            try { Settings.Save(); Shell.Toast("حُفظت الإعدادات."); }
            catch (Exception ex) { Shell.Warn("تعذّر الحفظ: " + ex.Message); return; }
            Shell.RefreshBadges();
            ShowFound();
        }
    }
}
