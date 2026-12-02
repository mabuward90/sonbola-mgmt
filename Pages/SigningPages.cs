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

        /// <summary>The key this page signs with: the release key for every page here (docs\TWO-KEYS.md).</summary>
        protected virtual SigningKeys.Role KeyRole { get { return SigningKeys.Role.Release; } }

        /// <summary>The red strip of a key that is not at hand, with «إدخال كلمة المرور» or «المفاتيح».</summary>
        protected Banner MakeKeyBanner()
        {
            Button action = null;
            action = Theme.Secondary("المفاتيح", (s, e) => { if (SigningKeys.NeedsPassword) Shell.Unlock(); else Shell.Navigate("keys"); });
            KeyBannerAction = action;
            return new Banner("", -1, action);
        }
        protected Button KeyBannerAction;

        internal static void SetText(Button b, string text)
        {
            if (b == null || b.Text == text) return;
            b.Text = text;
            b.Width = TextRenderer.MeasureText(text, b.Font).Width + Theme.Px(32);
            if (b.Parent != null) Ui.Relayout(b.Parent);
        }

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
            string why = SigningKeys.Why(KeyRole);
            SetText(KeyBannerAction, SigningKeys.NeedsPassword ? "إدخال كلمة المرور" : "المفاتيح");
            KeyBanner.Message.Text = why ?? ""; KeyBanner.Visible = why != null;
            SignBtn.Enabled = why == null;
            View.Content.Relayout();
        }
    }

    /// <summary>
    /// «التقارير الخاصة» (docs\CUSTOM-REPORTS.md): a report definition (.json) signed into a .sonrpt package by
    /// CustomReportSigner (every check of the definition, the reference since the script was deleted), signed with the RELEASE key
    /// (docs/TWO-KEYS.md) and checked with the program's release key. Such a package opens on 1.7.9 or later.
    /// </summary>
    sealed class CustomReportsPage : SigningPage
    {
        public override string Title { get { return "توقيع التقارير الخاصة"; } }
        public override string Subtitle { get { return "تعريف تقرير (.json) ← حزمة موقّعة (.sonrpt) تستوردها الشركة في مركز التقارير."; } }

        TextBox defTxt, outTxt;
        Label summaryLbl;

        public override void Build()
        {
            View = new ScrollPage { Dock = DockStyle.Fill };
            var c = View.Content;
            KeyBanner = c.Add(MakeKeyBanner());

            var card = c.Add(new Card("التعريف"));
            defTxt = Theme.Input("ملف تعريف التقرير .json", true);
            card.Add(new Field("ملف التعريف", PathRow(defTxt, "تعريف تقرير (*.json)|*.json", p => Picked(p))));
            summaryLbl = card.Add(Theme.Label("", Theme.Body(9.5f), Theme.Muted));
            outTxt = Theme.Input("بجانب التعريف: <code>-v<version>.sonrpt", true);
            card.Add(new Field("الحزمة الموقّعة", PathRow(outTxt, "حزمة تقرير (*.sonrpt)|*.sonrpt", null, true)));
            var b = card.Add(new HRow { Gap = Theme.Px(8) });
            SignBtn = b.Add(Theme.Primary("توقيع التقرير", async (s, e) => await Sign()));
            b.Add(Theme.Secondary("دليل التقارير الخاصة", (s, e) => OpenDoc("CUSTOM-REPORTS.md")));
            card.Add(Theme.Note("يُوقَّع بمفتاح التوقيع (مفتاح الإصدارات). لا يفتح التقرير إلا في سنبلة 1.7.9 فما فوق: النسخ من 1.7.5 إلى 1.7.8 ترفضه حتى يحدّثها التحديث التلقائي."));

            AddResult(c, "تحقّق منها مفتاح سنبلة العام (مفتاح التوقيع)، وتُفتح في سنبلة 1.7.9 فما فوق. ترسلها للشركة فتستوردها من «إدارة التقارير الخاصة» أو تضعها في مجلد CustomReports بجانب البرنامج.");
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
                var o = await CustomReportSigner.SignAsync(def, outPath, SigningKeys.Get(SigningKeys.Role.Release));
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
    /// the reference - signed with the RELEASE key (docs/TWO-KEYS.md), min_version 1.7.9.0 at least, checked with the program's
    /// release key before it is written. It is uploaded on the admin site.
    /// </summary>
    sealed class DbPatchPage : SigningPage
    {
        public override string Title { get { return "توقيع تحديثات قاعدة البيانات"; } }
        public override string Subtitle { get { return "قسم ترحيل (.sql) ← ملف تحديث موقّع (.update.json) يُرفع على موقع الإدارة."; } }

        TextBox sqlTxt, nameTxt, minTxt, maxTxt, notesTxt, outTxt;
        Label sqlInfo;

        public override void Build()
        {
            View = new ScrollPage { Dock = DockStyle.Fill };
            var c = View.Content;
            KeyBanner = c.Add(MakeKeyBanner());

            var card = c.Add(new Card("التحديث"));
            sqlTxt = Theme.Input("ملف .sql (قسم من db\\migrations)", true);
            card.Add(new Field("ملف SQL", PathRow(sqlTxt, "SQL (*.sql)|*.sql", p => Picked(p))));
            sqlInfo = card.Add(Theme.Note(""));
            nameTxt = Theme.Input("0123_what_it_does.sql", true);
            nameTxt.TextChanged += (s, e) => { if (sqlTxt.Text.Length > 0) outTxt.Text = DbPatchSigner.DefaultOut(Req()); };
            minTxt = Theme.Input(DbPatchSigner.FirstVersionWithReleaseKey + " على الأقل", true);
            maxTxt = Theme.Input("اختياري", true);
            var r = card.Add(new HRow { Gap = Theme.Px(14) });
            r.Add(new Field("اسم التحديث", nameTxt, "أربعة أرقام ثم _ ثم الاسم، وينتهي بـ .sql"), 50);
            r.Add(new Field("أقل إصدار", minTxt, "فارغ أو أقل = " + DbPatchSigner.FirstVersionWithReleaseKey), 25);
            r.Add(new Field("أعلى إصدار", maxTxt), 25);
            notesTxt = Theme.Input("ماذا يغيّر هذا التحديث (يظهر في موقع الإدارة)");
            card.Add(new Field("ملاحظات", notesTxt));
            outTxt = Theme.Input("بجانب ملف SQL", true);
            card.Add(new Field("الملف الموقّع", PathRow(outTxt, "تحديث موقّع (*.update.json)|*.update.json", null, true)));
            var b = card.Add(new HRow { Gap = Theme.Px(8) });
            SignBtn = b.Add(Theme.Primary("توقيع التحديث", (s, e) => Sign()));

            card.Add(Theme.Note("يُوقَّع بمفتاح التوقيع (مفتاح الإصدارات). النسخ من 1.7.5 إلى 1.7.8 لا تعرفه، فيُكتب أقل إصدار " + DbPatchSigner.FirstVersionWithReleaseKey + " على الأقل: يصل التحديث إلى من حدّثه التحديث التلقائي إلى 1.7.9 فما فوق. إصدار أعلى تكتبه يبقى كما هو."));
            AddResult(c, "تحقّق منه مفتاح سنبلة العام (مفتاح التوقيع). ارفعه من موقع الإدارة (التحديثات) لتطبّقه نسخ الزبائن من 1.7.9 فما فوق.");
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
                string path = DbPatchSigner.Sign(r, SigningKeys.Get(SigningKeys.Role.Release));
                minTxt.Text = r.MinVersion;
                ShowResult(true, "✓ وُقّع التحديث " + DbPatchSigner.NameOf(r), path, "وُقّع " + r.SqlPath + "\r\nإلى " + path + "\r\nبمفتاح التوقيع، أقل إصدار " + r.MinVersion + "، وتحقق منه مفتاح البرنامج العام (UpdateSignature).");
                Shell.Toast("وُقّع التحديث.");
            }
            catch (Exception ex) { ShowResult(false, "", null, ex.Message); Shell.Warn("تعذّر التوقيع: " + ex.Message); }
        }
    }

    /// <summary>
    /// «توقيع إصدار البرنامج» (2026-11-27, the 1.7.7 audit's first item): a setup (Sonbola-Update-*.exe / Sonbola-Setup-*.exe) signed
    /// with the release key («مفتاح التوقيع»: the keys file, or update-signing-private.xml before the migration) into a .sig beside it (ReleaseSigner). The signature goes beside the fingerprint on the admin
    /// site's release page; the program installs nothing without it. installer\build-installer.ps1 does the same through the command
    /// line (--sign-release) - this page is for a setup signed by hand, or to see a signature again.
    /// </summary>
    sealed class ReleasePage : SigningPage
    {
        public override string Title { get { return "توقيع إصدار البرنامج"; } }
        public override string Subtitle { get { return "ملف المثبّت (.exe) ← توقيع RSA يُلصق مع البصمة في صفحة الإصدار على موقع الإدارة. منذ 1.7.8 لا تثبّت نسخ الزبائن إصداراً بلا توقيع صحيح."; } }

        TextBox setupTxt, versionTxt, outTxt, sigTxt;
        Label setupInfo;

        public override void Build()
        {
            View = new ScrollPage { Dock = DockStyle.Fill };
            var c = View.Content;
            KeyBanner = c.Add(MakeKeyBanner());

            var card = c.Add(new Card("الإصدار"));
            setupTxt = Theme.Input(@"installer\Output\Sonbola-Update-<الإصدار>.exe", true);
            card.Add(new Field("ملف المثبّت", PathRow(setupTxt, "مثبّت (*.exe)|*.exe", p => Picked(p)), "ملف التحديث الذي ينزّله البرنامج، أو المثبّت الكامل: لكلٍّ توقيعه."));
            setupInfo = card.Add(Theme.Note(""));
            versionTxt = Theme.Input("1.7.8.0", true);
            card.Add(new Field("رقم الإصدار", versionTxt, "كما يُكتب في صفحة الإصدار على موقع الإدارة (أربعة أجزاء). يُقرأ من الملف، ويدخل في التوقيع نفسه."));
            outTxt = Theme.Input("بجانب المثبّت: <الملف>.sig", true);
            card.Add(new Field("ملف التوقيع", PathRow(outTxt, "توقيع (*.sig)|*.sig", null, true)));
            var b = card.Add(new HRow { Gap = Theme.Px(8) });
            SignBtn = b.Add(Theme.Primary("توقيع الإصدار", (s, e) => Sign()));
            b.Add(Theme.Secondary("دليل التحديث التلقائي", (s, e) => CustomReportsPage.OpenDoc("AUTO-UPDATE.md")));

            AddResult(c, "الصق التوقيع في خانة «توقيع ملف التحديث» (أو «توقيع المثبّت الكامل») في صفحة الإصدار على موقع الإدارة، مع البصمة. الموقع يتحقق منه قبل الحفظ.");
            sigTxt = new TextBox { ReadOnly = true, BorderStyle = BorderStyle.None, BackColor = Theme.GreenLight, RightToLeft = RightToLeft.No, Font = Theme.Mono(9f), Multiline = true, Height = Theme.Px(64), ScrollBars = ScrollBars.Vertical };
            ResultCard.Add(sigTxt);
            var copy = ResultCard.Add(new HRow { Gap = Theme.Px(8) });
            copy.Add(Theme.Primary("نسخ التوقيع", (s, e) => { if (sigTxt.Text.Length > 0) Shell.Copy(sigTxt.Text, "نُسخ التوقيع."); }));
            Controls.Add(View);
        }

        void Picked(string path)
        {
            try
            {
                var fi = new FileInfo(path);
                string fv = System.Diagnostics.FileVersionInfo.GetVersionInfo(path).FileVersion;
                string v = ReleaseSigner.NormalizeVersion(fv);
                if (v != null) versionTxt.Text = v;
                setupInfo.Text = "الحجم " + (fi.Length / 1048576.0).ToString("0.#") + " م.ب  ·  آخر تعديل " + fi.LastWriteTime.ToString("yyyy-MM-dd HH:mm")
                               + (v == null ? "  ·  الملف لا يحمل رقم إصدار: اكتبه" : "");
            }
            catch { setupInfo.Text = ""; }
            outTxt.Text = ReleaseSigner.DefaultOut(path);
            Ui.Relayout(setupInfo);
        }

        void Sign()
        {
            string setup = setupTxt.Text.Trim(), version = versionTxt.Text.Trim();
            if (!File.Exists(setup)) { Shell.Warn("اختر ملف المثبّت."); return; }
            if (ReleaseSigner.NormalizeVersion(version) == null) { Shell.Warn("رقم الإصدار يجب أن يكون مثل 1.7.8.0."); return; }
            string outPath = outTxt.Text.Trim().Length > 0 ? outTxt.Text.Trim() : ReleaseSigner.DefaultOut(setup);
            if (File.Exists(outPath) && !Shell.Ask("ملف التوقيع موجود مسبقاً:\n" + outPath + "\nاستبداله؟")) return;
            try
            {
                SignBtn.Enabled = false;
                Cursor = Cursors.WaitCursor;
                ReleaseSigner.Result r = ReleaseSigner.Sign(setup, version, SigningKeys.Get(SigningKeys.Role.Release), ProgramKeys.Update);
                ReleaseSigner.Write(r, outPath);
                sigTxt.Text = r.Signature;
                ShowResult(true, "✓ وُقّع الإصدار " + r.Version, outPath,
                    "الملف   " + setup + "\r\nالإصدار " + r.Version + "\r\nالبصمة  " + r.Sha256 + "\r\nالتوقيع " + r.Signature
                    + "\r\nوتحقق منه المفتاح العام الذي يحمله البرنامج (UpdateSignature).");
                Shell.Toast("وُقّع الإصدار.");
            }
            catch (Exception ex) { sigTxt.Text = ""; ShowResult(false, "", null, ex.Message); Shell.Warn("تعذّر التوقيع: " + ex.Message); }
            finally { Cursor = Cursors.Default; SignBtn.Enabled = true; }
        }
    }
}
