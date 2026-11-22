using System;
using System.IO;
using System.Windows.Forms;

namespace LicenceIssuer
{
    /// <summary>The parts both signing pages share: a file box with «اختيار», the output box, a log and the result.</summary>
    abstract class SigningPage : Page
    {
        protected ScrollPage View;
        protected Banner KeyBanner;
        protected Card ResultCard;
        protected Label ResultTitle;
        protected TextBox ResultPath, LogTxt;
        protected Button SignBtn;
        protected string LastPath;

        protected abstract string KeyPath { get; }
        protected abstract string KeyProgramPublic { get; }
        protected abstract string KeyTitle { get; }

        protected static HRow PathRow(TextBox box, string filter, Action<string> picked, bool save = false)
        {
            var r = new HRow { Gap = Theme.Px(8) };
            r.Add(box, 1);
            r.Add(Theme.Secondary("اختيار…", (s, e) =>
            {
                FileDialog d = save ? (FileDialog)new SaveFileDialog { OverwritePrompt = true } : new OpenFileDialog();
                using (d)
                {
                    d.Filter = filter; d.RestoreDirectory = true;
                    try { if (box.Text.Length > 0) { d.InitialDirectory = Path.GetDirectoryName(Path.GetFullPath(box.Text)); d.FileName = Path.GetFileName(box.Text); } } catch { }
                    if (d.ShowDialog(box.FindForm()) == DialogResult.OK) { box.Text = d.FileName; if (picked != null) picked(d.FileName); }
                }
            }));
            return r;
        }

        protected void AddResult(VStack c, string hint)
        {
            ResultCard = c.Add(new Card(null, null, Theme.GreenLight, Theme.GreenSoft));
            ResultTitle = ResultCard.Add(Theme.Label("", Theme.Section(), Theme.Green));
            ResultCard.Add(Theme.Label(hint, Theme.Body(9.5f), Theme.GreenDark));
            ResultPath = new TextBox { ReadOnly = true, BorderStyle = BorderStyle.None, BackColor = Theme.GreenLight, RightToLeft = RightToLeft.No, Font = Theme.Body(9.5f) };
            ResultCard.Add(ResultPath);
            var b = ResultCard.Add(new HRow { Gap = Theme.Px(8) });
            b.Add(Theme.Primary("فتح المجلد", (s, e) => { if (LastPath != null) RepoTools.OpenFolderOf(LastPath); }));
            b.Add(Theme.Secondary("نسخ المسار", (s, e) => { if (LastPath != null) Shell.Copy(LastPath, "نُسخ المسار."); }));
            ResultCard.Visible = false;

            var log = c.Add(new Card("سجل التنفيذ"));
            LogTxt = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Font = Theme.Mono(9f), RightToLeft = RightToLeft.No, BorderStyle = BorderStyle.None, BackColor = Theme.CardBack, Height = Theme.Px(150) };
            log.Add(LogTxt);
        }

        protected void ShowResult(bool ok, string title, string path, string log)
        {
            LastPath = ok ? path : null;
            ResultCard.Visible = ok;
            ResultTitle.Text = title;
            ResultPath.Text = path ?? "";
            LogTxt.Text = (log ?? "").Replace("\r\n", "\n").Replace("\n", "\r\n");
            View.Content.Relayout();
            if (ok) View.ScrollControlIntoView(ResultCard);
        }

        public override void Opened(object arg)
        {
            string why = null;
            try
            {
                if (!File.Exists(KeyPath)) why = KeyTitle + " غير موجود في مجلد المفاتيح: " + KeyPath;
                else if (!LicenceCore.MatchesPublic(LicenceCore.ReadKey(KeyPath), KeyProgramPublic)) why = KeyTitle + " لا يطابق المفتاح العام الذي يحمله برنامج سنبلة: سيرفض البرنامج ما يُوقّع به.";
            }
            catch (Exception ex) { why = "تعذّرت قراءة " + KeyTitle + ": " + ex.Message; }
            KeyBanner.Message.Text = why ?? ""; KeyBanner.Visible = why != null;
            SignBtn.Enabled = why == null;
            View.Content.Relayout();
        }
    }

    /// <summary>
    /// «التقارير الخاصة» (docs\CUSTOM-REPORTS.md): a report definition (.json) signed into a .sonrpt package by
    /// CustomReportSigner (every check of the definition, the reference since the script was deleted), then checked with the program's key.
    /// </summary>
    sealed class CustomReportsPage : SigningPage
    {
        public override string Title { get { return "توقيع التقارير الخاصة"; } }
        public override string Subtitle { get { return "تعريف تقرير (.json) ← حزمة موقّعة (.sonrpt) تستوردها الشركة في مركز التقارير."; } }
        protected override string KeyPath { get { return Keys.CustomReportsPrivate; } }
        protected override string KeyProgramPublic { get { return ProgramKeys.CustomReports; } }
        protected override string KeyTitle { get { return "مفتاح التقارير الخاصة"; } }

        TextBox defTxt, outTxt;
        Label summaryLbl;

        public override void Build()
        {
            View = new ScrollPage { Dock = DockStyle.Fill };
            var c = View.Content;
            KeyBanner = c.Add(new Banner("", -1, Theme.Secondary("المفاتيح", (s, e) => Shell.Navigate("keys"))));

            var card = c.Add(new Card("التعريف"));
            defTxt = Theme.Input("ملف تعريف التقرير .json", true);
            card.Add(new Field("ملف التعريف", PathRow(defTxt, "تعريف تقرير (*.json)|*.json", p => Picked(p))));
            summaryLbl = card.Add(Theme.Label("", Theme.Body(9.5f), Theme.Muted));
            outTxt = Theme.Input("بجانب التعريف: <code>-v<version>.sonrpt", true);
            card.Add(new Field("الحزمة الموقّعة", PathRow(outTxt, "حزمة تقرير (*.sonrpt)|*.sonrpt", null, true)));
            var b = card.Add(new HRow { Gap = Theme.Px(8) });
            SignBtn = b.Add(Theme.Primary("توقيع التقرير", async (s, e) => await Sign()));
            b.Add(Theme.Secondary("دليل التقارير الخاصة", (s, e) => OpenDoc("CUSTOM-REPORTS.md")));

            AddResult(c, "تحقّق منها مفتاح سنبلة العام. ترسلها للشركة فتستوردها من «إدارة التقارير الخاصة» أو تضعها في مجلد CustomReports بجانب البرنامج.");
            Controls.Add(View);
        }

        void Picked(string path)
        {
            var s = CustomReportSigner.Read(path);
            if (s.Error != null) { summaryLbl.Text = s.Error; summaryLbl.ForeColor = Theme.Red; }
            else
            {
                summaryLbl.ForeColor = Theme.Muted;
                summaryLbl.Text = "الرمز: " + s.Code + "  ·  " + s.NameAr + (string.IsNullOrEmpty(s.NameEn) ? "" : " (" + s.NameEn + ")") + "  ·  الإصدار " + s.Version
                    + "  ·  الصيغة " + s.Format + (s.HasLayout ? " (بتصميم سجل)" : "") + (s.HasProcedureFile ? "  ·  الإجراء من ملف" : "");
                outTxt.Text = CustomReportSigner.DefaultOut(path, s);
            }
            Ui.Relayout(summaryLbl);
        }

        async System.Threading.Tasks.Task Sign()
        {
            string def = defTxt.Text.Trim();
            if (!File.Exists(def)) { Shell.Warn("اختر ملف تعريف التقرير."); return; }
            string outPath = outTxt.Text.Trim();
            if (outPath.Length == 0) outPath = CustomReportSigner.DefaultOut(def, CustomReportSigner.Read(def));
            if (File.Exists(outPath) && !Shell.Ask("الحزمة موجودة مسبقاً:\n" + outPath + "\nاستبدالها؟")) return;
            SignBtn.Enabled = false; UseWaitCursor = true;
            ShowResult(false, "", null, "جارٍ التوقيع…");
            try
            {
                var o = await CustomReportSigner.SignAsync(def, outPath);
                ShowResult(o.Ok, o.Ok ? "✓ وُقّعت الحزمة " + Path.GetFileName(o.Path) : "", o.Path, (o.Message ?? "") + "\r\n\r\n" + (o.Log ?? ""));
                if (o.Ok) Shell.Toast("وُقّع التقرير."); else Shell.Warn(o.Message);
            }
            catch (Exception ex) { Shell.Warn("تعذّر التوقيع: " + ex.Message); }
            finally { SignBtn.Enabled = true; UseWaitCursor = false; }
        }

        internal static void OpenDoc(string name)
        {
            string docs = RepoTools.DocsFolder();
            string path = docs != null ? Path.Combine(docs, name) : null;
            if (path != null && File.Exists(path)) RepoTools.OpenFile(path);
            else MessageBox.Show("الدليل موجود في مستودع سنبلة (docs\\" + name + "). هذا الجهاز ليس فيه المستودع.", "مركز إدارة سنبلة", MessageBoxButtons.OK, MessageBoxIcon.Information, MessageBoxDefaultButton.Button1, MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
        }
    }

    /// <summary>
    /// «تحديثات قاعدة البيانات»: a migration section (.sql) signed into &lt;name&gt;.update.json - DbPatchSigner,
    /// the reference - checked with the program's DbPatches key before it is written. It is uploaded on the admin site.
    /// </summary>
    sealed class DbPatchPage : SigningPage
    {
        public override string Title { get { return "توقيع تحديثات قاعدة البيانات"; } }
        public override string Subtitle { get { return "قسم ترحيل (.sql) ← ملف تحديث موقّع (.update.json) يُرفع على موقع الإدارة."; } }
        protected override string KeyPath { get { return Keys.DbPatchPrivate; } }
        protected override string KeyProgramPublic { get { return ProgramKeys.DbPatch; } }
        protected override string KeyTitle { get { return "مفتاح تحديثات قاعدة البيانات"; } }

        TextBox sqlTxt, nameTxt, minTxt, maxTxt, notesTxt, outTxt;
        Label sqlInfo;

        public override void Build()
        {
            View = new ScrollPage { Dock = DockStyle.Fill };
            var c = View.Content;
            KeyBanner = c.Add(new Banner("", -1, Theme.Secondary("المفاتيح", (s, e) => Shell.Navigate("keys"))));

            var card = c.Add(new Card("التحديث"));
            sqlTxt = Theme.Input("ملف .sql (قسم من db\\migrations)", true);
            card.Add(new Field("ملف SQL", PathRow(sqlTxt, "SQL (*.sql)|*.sql", p => Picked(p))));
            sqlInfo = card.Add(Theme.Note(""));
            nameTxt = Theme.Input("0123_what_it_does.sql", true);
            nameTxt.TextChanged += (s, e) => { if (sqlTxt.Text.Length > 0) outTxt.Text = DbPatchSigner.DefaultOut(Req()); };
            minTxt = Theme.Input("مثال 4.2.0.0 (اختياري)", true);
            maxTxt = Theme.Input("اختياري", true);
            var r = card.Add(new HRow { Gap = Theme.Px(14) });
            r.Add(new Field("اسم التحديث", nameTxt, "أربعة أرقام ثم _ ثم الاسم، وينتهي بـ .sql"), 50);
            r.Add(new Field("أقل إصدار", minTxt), 25);
            r.Add(new Field("أعلى إصدار", maxTxt), 25);
            notesTxt = Theme.Input("ماذا يغيّر هذا التحديث (يظهر في موقع الإدارة)");
            card.Add(new Field("ملاحظات", notesTxt));
            outTxt = Theme.Input("بجانب ملف SQL", true);
            card.Add(new Field("الملف الموقّع", PathRow(outTxt, "تحديث موقّع (*.update.json)|*.update.json", null, true)));
            var b = card.Add(new HRow { Gap = Theme.Px(8) });
            SignBtn = b.Add(Theme.Primary("توقيع التحديث", (s, e) => Sign()));

            AddResult(c, "تحقّق منه مفتاح سنبلة العام. ارفعه من موقع الإدارة (التحديثات) لتطبّقه نسخ الزبائن.");
            Controls.Add(View);
        }

        DbPatchSigner.Request Req()
        {
            return new DbPatchSigner.Request
            {
                SqlPath = sqlTxt.Text.Trim(), Name = nameTxt.Text.Trim(), MinVersion = minTxt.Text.Trim(), MaxVersion = maxTxt.Text.Trim(),
                Notes = notesTxt.Text.Trim(), Out = outTxt.Text.Trim().Length > 0 ? outTxt.Text.Trim() : null,
            };
        }

        void Picked(string path)
        {
            nameTxt.Text = Path.GetFileName(path);
            try { var fi = new FileInfo(path); sqlInfo.Text = "الحجم " + (fi.Length / 1024.0).ToString("0.#") + " ك.ب  ·  آخر تعديل " + fi.LastWriteTime.ToString("yyyy-MM-dd HH:mm"); }
            catch { sqlInfo.Text = ""; }
            outTxt.Text = DbPatchSigner.DefaultOut(Req());
            Ui.Relayout(sqlInfo);
        }

        void Sign()
        {
            var r = Req();
            if (!File.Exists(r.SqlPath)) { Shell.Warn("اختر ملف SQL."); return; }
            string err = DbPatchSigner.Validate(r);
            if (err != null) { Shell.Warn(err); return; }
            if (r.Out == null) r.Out = DbPatchSigner.DefaultOut(r);
            if (File.Exists(r.Out) && !Shell.Ask("الملف موجود مسبقاً:\n" + r.Out + "\nاستبداله؟")) return;
            try
            {
                string path = DbPatchSigner.Sign(r, LicenceCore.ReadKey(Keys.DbPatchPrivate));
                ShowResult(true, "✓ وُقّع التحديث " + DbPatchSigner.NameOf(r), path, "وُقّع " + r.SqlPath + "\r\nإلى " + path + "\r\nوتحقق منه مفتاح البرنامج العام (DbPatches).");
                Shell.Toast("وُقّع التحديث.");
            }
            catch (Exception ex) { ShowResult(false, "", null, ex.Message); Shell.Warn("تعذّر التوقيع: " + ex.Message); }
        }
    }
}
