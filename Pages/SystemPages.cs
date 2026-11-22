using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace LicenceIssuer
{
    /// <summary>
    /// «المفاتيح»: every file of the keys folder, what it is for and whether it is the key Sonbola carries - never its contents -
    /// and a backup of the whole folder (a USB stick): losing the licence key stops licences for good.
    /// </summary>
    sealed class KeysPage : Page
    {
        public override string Title { get { return "المفاتيح"; } }
        public override string Subtitle { get { return "كل ملفات مجلد المفاتيح وحالتها، والنسخ الاحتياطي. لا يُعرض محتوى أي مفتاح."; } }

        DataGridView grid;
        Label folderLbl, summaryChip, backupLbl;
        List<KeyInventory.Entry> entries = new List<KeyInventory.Entry>();

        public override void Build()
        {
            var v = new VStack { Dock = DockStyle.Fill, Padding = Theme.Px(24, 20, 24, 16), Gap = Theme.Px(14), BackColor = Theme.Back };
            summaryChip = Theme.Chip();
            var head = v.Add(new Card("مجلد المفاتيح", summaryChip));
            folderLbl = head.Add(Theme.Label("", Theme.Body(9.5f)));
            folderLbl.RightToLeft = RightToLeft.No; folderLbl.TextAlign = ContentAlignment.TopRight;
            backupLbl = head.Add(Theme.Note(""));
            var b = head.Add(new HRow { Gap = Theme.Px(8) });
            b.Add(Theme.Primary("نسخة احتياطية…", (s, e) => Backup()));
            b.Add(Theme.Secondary("فتح المجلد", (s, e) => { if (Directory.Exists(Keys.Folder)) RepoTools.OpenFile(Keys.Folder); else Shell.Toast("المجلد غير موجود.", false); }));
            b.Add(Theme.Secondary("تحديث", (s, e) => Fill()));
            b.Add(Theme.Secondary("إنشاء مفتاح ناقص…", (s, e) => MakeMissing()));
            b.Add(Theme.Secondary("تغيير المجلد", (s, e) => Shell.Navigate("settings")));

            var list = v.Add(new Card("الملفات"), fill: true);
            grid = new DataGridView();
            Theme.StyleGrid(grid);
            grid.VirtualMode = true;
            string[] cols = { "المفتاح", "الملف", "الحالة", "يُستعمل في", "آخر تعديل" };
            int[] widths = { 200, 210, 150, 0, 140 };
            for (int i = 0; i < cols.Length; i++)
            {
                var col = new DataGridViewTextBoxColumn { HeaderText = cols[i], SortMode = DataGridViewColumnSortMode.NotSortable };
                if (widths[i] > 0) col.Width = Theme.Px(widths[i]); else col.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
                grid.Columns.Add(col);
            }
            grid.Columns[1].DefaultCellStyle.Font = Theme.Mono(9f);
            grid.CellValueNeeded += (s, e) => { if (e.RowIndex < entries.Count) e.Value = Cell(entries[e.RowIndex], e.ColumnIndex); };
            grid.CellFormatting += (s, e) =>
            {
                if (e.RowIndex >= entries.Count || e.ColumnIndex != 2) return;
                var en = entries[e.RowIndex];
                e.CellStyle.ForeColor = en.Good ? Theme.Green : en.Known != null && en.Known.Critical ? Theme.Red : Theme.Amber;
                e.CellStyle.Font = Theme.Semi(9.5f);
            };
            list.Add(grid, fill: true);
            list.Add(Theme.Note("«مطابق لسنبلة»: المفتاح الخاص هو نصف المفتاح العام الذي يحمله البرنامج، فيقبل البرنامج ما يُوقَّع به. ملفات لا يعرفها المركز تظهر باسمها فقط."));
            Controls.Add(v);
        }

        static string Cell(KeyInventory.Entry e, int col)
        {
            switch (col)
            {
                case 0: return e.Known != null ? e.Known.Title : "ملف آخر";
                case 1: return e.Known != null ? e.Known.File : e.Name;
                case 2: return e.StateText;
                case 3: return e.Known != null ? e.Known.Purpose : "";
                default: return e.Modified.HasValue ? e.Modified.Value.ToString("yyyy-MM-dd HH:mm") : "";
            }
        }

        public override void Opened(object arg)
        {
            Fill();
            if (arg as string == "backup") BeginInvoke(new Action(Backup));
        }

        void Fill()
        {
            entries = KeyInventory.Scan(Keys.Folder);
            grid.RowCount = 0; grid.RowCount = entries.Count; grid.Invalidate();
            folderLbl.Text = Keys.Folder + (Directory.Exists(Keys.Folder) ? "" : "   (غير موجود)");
            var critical = entries.Where(e => e.Known != null && e.Known.Critical).ToList();
            int bad = critical.Count(e => !e.Good);
            Theme.SetChip(summaryChip, bad == 0 ? 1 : -1, bad == 0 ? "✓ المفاتيح الأساسية سليمة" : "✗ " + bad + " من المفاتيح الأساسية فيها مشكلة");
            backupLbl.Text = Settings.LastKeysBackup.HasValue
                ? "آخر نسخة احتياطية من هذا البرنامج: " + Settings.LastKeysBackup.Value.ToString("yyyy-MM-dd HH:mm") + ". احفظ النسخة خارج هذا الجهاز (ذاكرة USB في مكان آمن)."
                : "لم تُؤخذ نسخة احتياطية من هذا البرنامج بعد. ضياع مفتاح التراخيص يعني أن كل رخصة جديدة تحتاج إصدار برنامج جديد.";
            Ui.Relayout(backupLbl);
            Shell.RefreshBadges();
        }

        /// <summary>
        /// A signing key that is missing (it was licence-keygen.ps1 / dbpatch-keygen.ps1): made only where there is none - the
        /// centre never replaces a key, since everything signed with the old one would stop being accepted.
        /// </summary>
        void MakeMissing()
        {
            var missing = KeyInventory.Catalog.Where(k => k.ProgramPublicKey != null)
                .Where(k => !File.Exists(System.IO.Path.Combine(Keys.Folder, k.File))).ToList();
            if (missing.Count == 0) { Shell.Toast("مفاتيح التوقيع كلها موجودة. المركز لا يستبدل مفتاحاً موجوداً."); return; }
            foreach (var k in missing)
            {
                if (!Shell.Ask("«" + k.Title + "» غير موجود في مجلد المفاتيح.\n\nإنشاء مفتاح جديد؟ برنامج سنبلة لن يقبل ما يُوقَّع به حتى يوضع نصفه العام "
                    + "في البرنامج ويُبنى من جديد. إن كان المفتاح القديم في نسخة احتياطية فأعده منها بدلاً من ذلك.")) continue;
                try
                {
                    var n = KeyInventory.Generate(Keys.Folder, k);
                    Shell.Copy(n.PublicXml, "نُسخ المفتاح العام الجديد.");
                    Shell.Warn("أُنشئ " + k.Title + ":\n" + n.PrivatePath + "\n\nنُسخ نصفه العام إلى الحافظة (وهو أيضاً في "
                        + System.IO.Path.GetFileName(n.PublicPath) + "). ضعه:\n" + n.Where + "\n\nثم خذ نسخة احتياطية من مجلد المفاتيح.");
                }
                catch (Exception ex) { Shell.Warn("تعذّر إنشاء المفتاح: " + ex.Message); }
            }
            Fill();
        }

        void Backup()
        {
            if (!Directory.Exists(Keys.Folder)) { Shell.Warn("مجلد المفاتيح غير موجود: " + Keys.Folder); return; }
            using (var d = new FolderBrowserDialog { Description = "اختر مكان النسخة (ذاكرة USB مثلاً). يُنشأ فيه مجلد DigitalGate-keys-<التاريخ>.", ShowNewFolderButton = true })
            {
                if (d.ShowDialog(FindForm()) != DialogResult.OK) return;
                if (Path.GetFullPath(d.SelectedPath).StartsWith(Path.GetFullPath(Keys.Folder), StringComparison.OrdinalIgnoreCase)) { Shell.Warn("اختر مكاناً خارج مجلد المفاتيح نفسه."); return; }
                try
                {
                    string dest = KeyInventory.Backup(Keys.Folder, d.SelectedPath, DateTime.Now);
                    Settings.LastKeysBackup = DateTime.Now; Settings.Save();
                    Fill();
                    Shell.Toast("نُسخ مجلد المفاتيح إلى " + dest);
                }
                catch (Exception ex) { Shell.Warn("تعذّر النسخ: " + ex.Message); }
            }
        }
    }

    /// <summary>«الإعدادات»: the folders the centre works with (one keys folder for every section), the tools and Python.</summary>
    sealed class SettingsPage : Page
    {
        public override string Title { get { return "الإعدادات"; } }
        public override string Subtitle { get { return "المجلدات التي يعمل بها المركز. تُحفظ في " + Settings.AppDir; } }

        TextBox keysTxt, licencesTxt, quotesTxt, toolsTxt, pythonTxt;
        Label foundLbl;
        ScrollPage view;

        public override void Build()
        {
            view = new ScrollPage { Dock = DockStyle.Fill };
            var c = view.Content;
            var folders = c.Add(new Card("المجلدات"));
            keysTxt = Path(folders, "مجلد المفاتيح", "كل المفاتيح في مجلد واحد: التراخيص، سر كود المشرف، التقارير الخاصة، تحديثات قاعدة البيانات.", true);
            licencesTxt = Path(folders, "مجلد التراخيص", "تُحفظ فيه ملفات .lic وسجل Licences.csv.", true);
            quotesTxt = Path(folders, "مجلد عروض الأسعار", "يُحفظ فيه كل عرض (Word) مع ملف بياناته لفتحه مرة أخرى.", true);

            var tools = c.Add(new Card("الأدوات"));
            toolsTxt = Path(tools, "مجلد مولّد العروض", "فارغ = مجلد price-quote الذي يأتي مع البرنامج، أو مجلد tools في المستودع.", true);
            pythonTxt = Path(tools, "Python", "فارغ = من مسار النظام (py أو python). يُستعمل لبناء عروض الأسعار.", false);
            foundLbl = tools.Add(Theme.Note(""));

            var b = c.Add(new HRow { Gap = Theme.Px(10) });
            b.Add(Theme.Primary("حفظ الإعدادات", (s, e) => Save()));
            b.Add(Theme.Secondary("الافتراضي", (s, e) =>
            {
                keysTxt.Text = Settings.DefaultKeysFolder; licencesTxt.Text = Settings.DefaultLicencesFolder; quotesTxt.Text = Settings.DefaultQuotesFolder;
                toolsTxt.Text = pythonTxt.Text = "";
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
            Settings.KeysFolder = keys; Settings.Folder = lic; Settings.QuotesFolder = quotes; Settings.ToolsFolder = tools; Settings.PythonPath = py;
            try { Settings.Save(); Shell.Toast("حُفظت الإعدادات."); }
            catch (Exception ex) { Shell.Warn("تعذّر الحفظ: " + ex.Message); return; }
            Shell.RefreshBadges();
            ShowFound();
        }
    }
}
