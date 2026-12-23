using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace LicenceIssuer
{
    /// <summary>A request from another page to start a licence from a register row (renew it, or the same customer on a new PC).</summary>
    public sealed class RenewRequest { public RegisterStore.Row Row; public bool NewComputer; }

    /// <summary>
    /// «التراخيص»: issue a licence (byte for byte the recorded Tests\Golden\licences, checked with Sonbola's own check before
    /// it is saved) and the register (Licences.csv) with renew / new PC, a state column and a filter for the ones running out.
    /// </summary>
    sealed class LicencesPage : Page
    {
        public override string Title { get { return "التراخيص"; } }
        public override string Subtitle { get { return "إصدار ملف ترخيص للزبون، وسجل كل الرخص مع التجديد."; } }

        // the issue form
        RadioButton kindNormal, kindTrial, kindLegacy, scopeMachine, scopeDatabase, tabIssue, tabRegister;
        Label kindNote, legacyNote, fingerprintChip, resultTitle;
        TextBox customerTxt, phoneTxt, fingerprintTxt, installationTxt, resultPath;
        Theme.DropDown tierCmb;
        NumericUpDown devicesNum, branchesNum, trialDaysNum, trialInvoicesNum;
        DateTimePicker expiresPick;
        Control fingerprintBlock, databaseBlock, trialBlock, expiryBlock, resultCard;
        Banner keyBanner;
        Button keyAction;
        Button createBtn;
        ScrollPage issueView;
        string lastFile; LicenceRequest lastRequest;
        /// <summary>The program's version in the message last pasted (null = none): how the file is written, LicenceSeal.</summary>
        Version customerVersion;

        // the register
        VStack registerView;
        TextBox searchTxt;
        RadioButton filterAll, filterExpiring, filterExpired;
        Label countLbl;
        DataGridView grid;
        List<RegisterStore.Row> shown = new List<RegisterStore.Row>();
        readonly Timer searchTimer = new Timer { Interval = 180 };

        public override void Build()
        {
            SuspendLayout();
            var strip = new HRow { Dock = DockStyle.Top, Height = Theme.Px(56), Padding = Theme.Px(24, 12, 24, 0), Gap = Theme.Px(4), BackColor = Theme.Back };
            tabIssue = strip.Add(Theme.Segment("إصدار ترخيص"));
            tabRegister = strip.Add(Theme.Segment("سجل التراخيص"));
            tabIssue.Checked = true;
            tabIssue.CheckedChanged += (s, e) => { if (tabIssue.Checked) ShowRegister(false); };
            tabRegister.CheckedChanged += (s, e) => { if (tabRegister.Checked) ShowRegister(true); };

            issueView = BuildIssue();
            issueView.Dock = DockStyle.Fill;
            registerView = BuildRegister();
            registerView.Dock = DockStyle.Fill;
            registerView.Visible = false;
            Controls.Add(issueView);
            Controls.Add(registerView);
            Controls.Add(strip);
            ResumeLayout(false);
            UpdateVisibility();
        }

        public override void Opened(object arg)
        {
            RefreshKey();
            var renew = arg as RenewRequest;
            if (renew != null) { tabIssue.Checked = true; ShowRegister(false); Prefill(renew.Row, renew.NewComputer); return; }
            if (arg as string == "register") { tabRegister.Checked = true; ShowRegister(true); return; }
            if (registerView.Visible) FillGrid(true); else customerTxt.Focus();
        }

        void ShowRegister(bool register)
        {
            SuspendLayout();
            issueView.Visible = !register; registerView.Visible = register;
            ResumeLayout(true);
            if (register) { FillGrid(true); searchTxt.Focus(); }
        }

        void RefreshKey()
        {
            // the licence key: from the encrypted keys file once it exists (its password once per run), else licence-private.xml
            string why = SigningKeys.Why(SigningKeys.Role.Licence);
            SigningPage.SetText(keyAction, SigningKeys.NeedsPassword ? "إدخال كلمة المرور" : "المفاتيح");
            keyBanner.Message.Text = (why ?? "") + (why != null ? "  السجل يُقرأ بلا مفتاح، أما الإصدار فيحتاجه." : "");
            keyBanner.Visible = why != null;
            createBtn.Enabled = why == null;
        }

        // ------------------------------------------------------------------ issue
        ScrollPage BuildIssue()
        {
            var page = new ScrollPage();
            var c = page.Content;
            c.Padding = Theme.Px(24, 12, 24, 24);

            keyAction = Theme.Secondary("المفاتيح", (s, e) => { if (SigningKeys.NeedsPassword) Shell.Unlock(); else Shell.Navigate("keys"); });
            keyBanner = c.Add(new Banner("", -1, keyAction));

            // type and package
            var row1 = c.Add(new HRow { Stretch = true, Gap = Theme.Px(14) });
            var kind = row1.Add(new Card("نوع الترخيص"), 1);
            var segs = kind.Add(new HRow { Gap = Theme.Px(4) });
            kindNormal = segs.Add(Theme.Segment("عادي (مدفوع)")); kindTrial = segs.Add(Theme.Segment("تجريبي")); kindLegacy = segs.Add(Theme.Segment("قديم (دائم)"));
            kindNormal.Checked = true;
            kindNote = kind.Add(Theme.Note(""));
            foreach (var rb in new[] { kindNormal, kindTrial, kindLegacy }) rb.CheckedChanged += (s, e) => { if (((RadioButton)s).Checked) UpdateVisibility(); };

            var tier = row1.Add(new Card("الباقة"), 1);
            tierCmb = new Theme.DropDown();
            tierCmb.Items.AddRange(LicenceCore.Tiers); tierCmb.SelectedIndex = 1;
            tier.Add(new Field("اسم الباقة", tierCmb));
            trialDaysNum = Number(1, 3650, 30); trialInvoicesNum = Number(1, 1000000, 500); trialInvoicesNum.ThousandsSeparator = true;
            var trial = new HRow();
            trial.Add(new Field("أيام التجربة", trialDaysNum), 1);
            trial.Add(new Field("فواتير التجربة", trialInvoicesNum), 1);
            trialBlock = tier.Add(trial);

            // customer and expiry
            var row2 = c.Add(new HRow { Stretch = true, Gap = Theme.Px(14) });
            var customer = row2.Add(new Card("الزبون"), 1);
            customerTxt = Theme.Input("كما يظهر في الفاتورة");
            phoneTxt = Theme.Input("05xxxxxxxx", true);
            var cr = customer.Add(new HRow());
            cr.Add(new Field("اسم الزبون", customerTxt), 62);
            cr.Add(new Field("الهاتف (للسجل فقط)", phoneTxt), 38);

            var expiry = row2.Add(new Card("الصلاحية"), 1);
            expiresPick = new DateTimePicker { Format = DateTimePickerFormat.Custom, CustomFormat = "yyyy-MM-dd", RightToLeft = RightToLeft.No, Font = Theme.Body(), CalendarFont = Theme.Body(), Value = DateTime.Today.AddYears(1) };
            var er = new HRow { Gap = Theme.Px(8) };
            er.Add(new Field("تاريخ الانتهاء", expiresPick), 1);
            var quick = new HRow { Gap = Theme.Px(6), Padding = new Padding(0, Theme.Px(27), 0, 0) };
            quick.Add(Theme.Secondary("+ شهر", (s, e) => expiresPick.Value = DateTime.Today.AddMonths(1)));
            quick.Add(Theme.Secondary("+ سنة", (s, e) => expiresPick.Value = DateTime.Today.AddYears(1)));
            quick.Add(Theme.Secondary("+ سنتان", (s, e) => expiresPick.Value = DateTime.Today.AddYears(2)));
            er.Add(quick, 0);
            expiryBlock = expiry.Add(er);
            legacyNote = expiry.Add(Theme.Note("الترخيص القديم دائم: يُكتب تاريخ الانتهاء 9999-12-31 تلقائياً."));

            // the machine
            var machine = c.Add(new Card("الجهاز"));
            var scope = machine.Add(new HRow { Gap = Theme.Px(4) });
            scopeMachine = scope.Add(Theme.Segment("جهاز واحد")); scopeDatabase = scope.Add(Theme.Segment("قاعدة بيانات (فروع)"));
            scopeMachine.Checked = true;
            foreach (var rb in new[] { scopeMachine, scopeDatabase }) rb.CheckedChanged += (s, e) => { if (((RadioButton)s).Checked) UpdateVisibility(); };
            fingerprintTxt = Theme.Input("3f9c1a2b4c.7e2d1f0a9b.1c2d3e4f5a", true);
            fingerprintTxt.TextChanged += (s, e) => { customerVersion = null; ShowFingerprintState(); };   // another customer's version is never kept
            fingerprintChip = Theme.Chip();
            var fr = new HRow { Gap = Theme.Px(8) };
            fr.Add(fingerprintTxt, 1);
            fr.Add(Theme.Secondary("لصق", (s, e) => { try { if (Clipboard.ContainsText()) { string pasted = Clipboard.GetText(); fingerprintTxt.Text = ExtractFingerprint(pasted); customerVersion = LicenceSeal.VersionIn(pasted); } } catch { } }));
            fr.Add(fingerprintChip);
            fingerprintBlock = machine.Add(new Field("بصمة الجهاز (من رسالة الزبون)", fr, "الصق رسالة الزبون كاملة: تُلتقط البصمة منها تلقائياً."));
            installationTxt = Theme.Input("xxxxxxxx-xxxx-xxxx-xxxx-xxxxxxxxxxxx", true);
            devicesNum = Number(0, 999, 3); branchesNum = Number(0, 999, 0);
            var db = new VStack { Gap = Theme.Px(10) };
            db.Add(new Field("رقم قاعدة البيانات", installationTxt, "يظهر في رسالة الزبون (GUID)."));
            var lim = db.Add(new HRow());
            lim.Add(new Field("عدد الأجهزة (0 = بلا حد)", devicesNum), 1);
            lim.Add(new Field("عدد الفروع", branchesNum), 1);
            databaseBlock = machine.Add(db);

            // the result
            var result = new Card(null, null, Theme.GreenLight, Theme.GreenSoft);
            resultTitle = result.Add(Theme.Label("", Theme.Section(), Theme.Green));
            result.Add(Theme.Label("تحقّق منه فحص سنبلة قبل الحفظ، وسُجّل في Licences.csv. أرسل الملف والرسالة للزبون.", Theme.Body(9.5f), Theme.GreenDark));
            resultPath = new TextBox { ReadOnly = true, BorderStyle = BorderStyle.None, BackColor = Theme.GreenLight, RightToLeft = RightToLeft.No, Font = Theme.Body(9.5f) };
            result.Add(resultPath);
            var rb2 = result.Add(new HRow { Gap = Theme.Px(8) });
            rb2.Add(Theme.Primary("نسخ رسالة واتساب", (s, e) => { if (lastRequest != null) Shell.Copy(LicenceCore.WhatsAppMessage(lastRequest), "نُسخت الرسالة: الصقها في واتساب وأرفق الملف."); }));
            rb2.Add(Theme.Secondary("نسخ الملف نفسه", (s, e) => CopyFile()));
            rb2.Add(Theme.Secondary("نسخ المسار", (s, e) => { if (lastFile != null) Shell.Copy(lastFile, "نُسخ مسار الملف."); }));
            rb2.Add(Theme.Secondary("فتح المجلد", (s, e) => { if (lastFile != null) RepoTools.OpenFolderOf(lastFile); }));
            resultCard = c.Add(result);
            resultCard.Visible = false;

            // actions
            var actions = c.Add(new HRow { Gap = Theme.Px(10) });
            createBtn = actions.Add(Theme.Primary("إنشاء ملف الترخيص", (s, e) => Create()));
            createBtn.Width += Theme.Px(24);
            actions.Add(Theme.Secondary("تفريغ الحقول", (s, e) => ClearForm()));
            return page;
        }

        static NumericUpDown Number(int min, int max, int value)
        {
            return new NumericUpDown { Minimum = min, Maximum = max, Value = value, Font = Theme.Body(), RightToLeft = RightToLeft.No, TextAlign = HorizontalAlignment.Center };
        }

        /// <summary>The fingerprint inside whatever was pasted (the customer's whole WhatsApp message, say): three runs of hex
        /// joined by dots. The text itself when none is found.</summary>
        internal static string ExtractFingerprint(string text)
        {
            var m = System.Text.RegularExpressions.Regex.Match(text ?? "", @"\b[0-9a-fA-F]{6,}\.[0-9a-fA-F]{6,}\.[0-9a-fA-F]{6,}\b");
            return m.Success ? m.Value : (text ?? "").Trim();
        }

        void UpdateVisibility()
        {
            if (fingerprintBlock == null) return;
            issueView.Content.SuspendLayout();
            fingerprintBlock.Visible = scopeMachine.Checked;
            databaseBlock.Visible = scopeDatabase.Checked;
            trialBlock.Visible = kindTrial.Checked;
            kindNote.Text = kindTrial.Checked ? "يمدّد فترة التجربة عند الزبون بعدد محدّد من الأيام والفواتير."
                          : kindLegacy.Checked ? "للزبون الذي اشترى قبل نظام التراخيص: ترخيص دائم بلا تاريخ انتهاء."
                          : "ترخيص مدفوع له تاريخ انتهاء، ويُجدَّد من سجل التراخيص.";
            expiryBlock.Visible = !kindLegacy.Checked; legacyNote.Visible = kindLegacy.Checked;
            if (kindLegacy.Checked) expiresPick.Value = new DateTime(9999, 12, 31);
            else if (expiresPick.Value.Year == 9999) expiresPick.Value = kindTrial.Checked ? DateTime.Today.AddDays((int)trialDaysNum.Value) : DateTime.Today.AddYears(1);
            if (kindTrial.Checked && expiresPick.Value > DateTime.Today.AddYears(1)) expiresPick.Value = DateTime.Today.AddDays((int)trialDaysNum.Value);
            issueView.Content.ResumeLayout(false);
            issueView.Content.Relayout();
        }

        void ShowFingerprintState()
        {
            string t = fingerprintTxt.Text.Trim();
            if (t.Length == 0) { Theme.SetChip(fingerprintChip, 0, ""); return; }
            var probe = new LicenceRequest { Customer = "x", Fingerprint = t, Expires = DateTime.Today.AddYears(1) };
            bool ok = LicenceCore.Validate(probe) == null;
            Theme.SetChip(fingerprintChip, ok ? 1 : -1, ok ? "✓ صحيحة" : "✗ غير صحيحة");
        }

        LicenceRequest Read()
        {
            var t = tierCmb.SelectedItem as Tier;
            return new LicenceRequest
            {
                Customer = customerTxt.Text.Trim(), Phone = phoneTxt.Text.Trim(), Fingerprint = fingerprintTxt.Text.Trim(),
                DatabaseScope = scopeDatabase.Checked, InstallationId = installationTxt.Text.Trim(), Devices = (int)devicesNum.Value, Branches = (int)branchesNum.Value,
                Tier = t != null ? t.Name : "Standard",
                Expires = kindLegacy.Checked ? new DateTime(9999, 12, 31) : expiresPick.Value.Date,
                Kind = kindTrial.Checked ? LicenceKind.Trial : kindLegacy.Checked ? LicenceKind.Legacy : LicenceKind.Normal,
                TrialDays = (int)trialDaysNum.Value, TrialInvoices = (int)trialInvoicesNum.Value,
            };
        }

        void Create()
        {
            resultCard.Visible = false;
            var r = Read();
            string err = LicenceCore.Validate(r);
            if (err != null) { Shell.Warn(err); return; }
            if (r.Kind != LicenceKind.Legacy && r.Expires < DateTime.Today && !Shell.Ask("تاريخ الانتهاء في الماضي. هل تريد المتابعة؟")) return;
            try
            {
                string folder = Settings.Folder;
                string payload;
                string file = LicenceCore.Build(r, SigningKeys.Get(SigningKeys.Role.Licence), out payload);
                string check = AppVerify.Check(file, r);
                if (check != null) { Shell.Warn("لم يُحفظ الملف.\n" + check); return; }
                Directory.CreateDirectory(folder);
                string path = LicenceCore.FileName(folder, r);
                LicenceCore.Write(path, LicenceSeal.ForProgram(file, customerVersion));   // not readable (owner, 2026-12-22)
                string again = AppVerify.Check(LicenceSeal.Unseal(File.ReadAllText(path)), r);
                if (again != null) { try { File.Delete(path); } catch { } Shell.Warn("لم يُحفظ الملف (فشل التحقق بعد الكتابة).\n" + again); return; }
                try { LicenceCore.AppendRegister(Settings.RegisterPath, LicenceCore.RowFor(r, path, DateTime.Now)); }
                catch (Exception ex) { Shell.Warn("حُفظ الملف، لكن تعذّرت الكتابة في السجل (هل الملف Licences.csv مفتوح في Excel؟)\n" + ex.Message); }
                lastFile = path; lastRequest = r;
                resultTitle.Text = "✓ تم إنشاء الترخيص " + r.LicenceId + " — " + r.Customer;
                resultPath.Text = path;
                resultCard.Visible = true;
                issueView.Content.Relayout();
                issueView.ScrollControlIntoView(resultCard);
                Shell.Toast("تم إنشاء الترخيص " + r.LicenceId + ".");
            }
            catch (Exception ex) { Shell.Warn("تعذّر إنشاء الملف: " + ex.Message); }
        }

        /// <summary>The .lic itself on the clipboard, ready to paste into WhatsApp Desktop.</summary>
        void CopyFile()
        {
            if (lastFile == null || !File.Exists(lastFile)) return;
            try { var list = new StringCollection { lastFile }; Clipboard.SetFileDropList(list); Shell.Toast("نُسخ الملف: الصقه في محادثة الزبون على واتساب."); }
            catch { Shell.Toast("تعذّر النسخ: الحافظة مشغولة، حاول مرة أخرى.", false); }
        }

        void ClearForm()
        {
            customerTxt.Text = phoneTxt.Text = fingerprintTxt.Text = installationTxt.Text = ""; customerVersion = null;
            kindNormal.Checked = true; scopeMachine.Checked = true; tierCmb.SelectedIndex = 1;
            expiresPick.Value = DateTime.Today.AddYears(1);
            resultCard.Visible = false; customerTxt.Focus();
        }

        void Prefill(RegisterStore.Row reg, bool newComputer)
        {
            var row = reg.Data;
            ClearForm();
            customerTxt.Text = row.Customer; phoneTxt.Text = (row.Phone ?? "").TrimStart('\'');
            var kind = LicenceCore.KindFromArabic(row.Kind);
            (kind == LicenceKind.Legacy ? kindLegacy : kind == LicenceKind.Trial ? kindTrial : kindNormal).Checked = true;
            bool db = (row.Fingerprint ?? "").StartsWith("db:");
            (db ? scopeDatabase : scopeMachine).Checked = true;
            if (db) installationTxt.Text = row.Fingerprint.Substring(3);
            else if (!newComputer) fingerprintTxt.Text = row.Fingerprint;
            int ti = Array.FindIndex(LicenceCore.Tiers, x => x.Name == row.Tier); if (ti >= 0) tierCmb.SelectedIndex = ti;
            if (kind != LicenceKind.Legacy)
            {
                var old = reg.Expires;
                if (newComputer) expiresPick.Value = old.HasValue && old.Value > DateTime.Today ? old.Value : DateTime.Today.AddYears(1);
                else expiresPick.Value = (old.HasValue && old.Value > DateTime.Today ? old.Value : DateTime.Today).AddYears(1);
            }
            if (newComputer && !db) { fingerprintTxt.Focus(); Shell.Toast("الصق بصمة الجهاز الجديد ثم أنشئ الترخيص."); }
            else Shell.Toast(newComputer ? "تحقّق من رقم قاعدة البيانات ثم أنشئ الترخيص." : "راجع تاريخ الانتهاء الجديد ثم أنشئ الترخيص.");
        }

        // ------------------------------------------------------------------ register
        static readonly string[] Columns = { "الزبون", "رقم الترخيص", "النوع", "الباقة", "الانتهاء", "الحالة", "الهاتف", "البصمة", "تاريخ الإصدار", "الملف" };
        static readonly int[] ColumnWidths = { 200, 160, 90, 90, 100, 150, 120, 270, 130, 260 };

        VStack BuildRegister()
        {
            var v = new VStack { Padding = Theme.Px(24, 12, 24, 16), Gap = Theme.Px(10), BackColor = Theme.Back };
            var tools = v.Add(new Card());
            tools.Padding = Theme.Px(16, 12, 16, 12);
            var r1 = tools.Add(new HRow { Gap = Theme.Px(8) });
            searchTxt = r1.Add(Theme.Input("ابحث بالاسم أو الهاتف أو البصمة أو رقم الترخيص"), 1);
            searchTxt.TextChanged += (s, e) => { searchTimer.Stop(); searchTimer.Start(); };
            searchTimer.Tick += (s, e) => { searchTimer.Stop(); FillGrid(false); };
            var f = r1.Add(new HRow { Gap = Theme.Px(4) });
            filterAll = f.Add(Theme.Segment("الكل")); filterExpiring = f.Add(Theme.Segment("تنتهي خلال 30 يوماً")); filterExpired = f.Add(Theme.Segment("منتهية"));
            filterAll.Checked = true;
            foreach (var rb in new[] { filterAll, filterExpiring, filterExpired }) rb.CheckedChanged += (s, e) => { if (((RadioButton)s).Checked) FillGrid(false); };
            var r2 = tools.Add(new HRow { Gap = Theme.Px(8) });
            r2.Add(Theme.Primary("تجديد", (s, e) => PrefillSelected(false)));
            r2.Add(Theme.Secondary("جهاز جديد", (s, e) => PrefillSelected(true)));
            r2.Add(Theme.Secondary("فتح مجلد الملف", (s, e) => OpenSelectedFile()));
            r2.Add(Theme.Secondary("فتح في Excel", (s, e) => { if (File.Exists(Settings.RegisterPath)) RepoTools.OpenFile(Settings.RegisterPath); else Shell.Toast("لا يوجد سجل بعد.", false); }));
            r2.Add(Theme.Secondary("تحديث", (s, e) => FillGrid(true)));
            countLbl = r2.Add(Theme.Label("", Theme.Small(), Theme.Muted), 1);
            countLbl.TextAlign = System.Drawing.ContentAlignment.MiddleRight;   // RTL label: shows at the far (left) end
            countLbl.Height = Theme.ControlHeight;

            grid = new DataGridView();
            Theme.StyleGrid(grid);
            grid.VirtualMode = true;
            for (int i = 0; i < Columns.Length; i++)
                grid.Columns.Add(new DataGridViewTextBoxColumn { Name = Columns[i], HeaderText = Columns[i], Width = Theme.Px(ColumnWidths[i]), SortMode = DataGridViewColumnSortMode.NotSortable });
            grid.Columns[Columns.Length - 1].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            grid.CellValueNeeded += (s, e) => { if (e.RowIndex < shown.Count) e.Value = Cell(shown[e.RowIndex], e.ColumnIndex); };
            grid.CellFormatting += (s, e) =>
            {
                if (e.RowIndex >= shown.Count || Columns[e.ColumnIndex] != "الحالة") return;
                var st = shown[e.RowIndex].Status;
                e.CellStyle.ForeColor = st == RegisterStore.Status.Expired ? Theme.Red : st == RegisterStore.Status.Expiring ? Theme.Amber : Theme.Green;
                e.CellStyle.Font = Theme.Semi(9.5f);
            };
            grid.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0) PrefillSelected(false); };
            var box = new Card(); box.Padding = new Padding(1);
            box.Add(grid, fill: true);
            v.Add(box, fill: true);
            return v;
        }

        static string Cell(RegisterStore.Row r, int col)
        {
            var d = r.Data;
            switch (col)
            {
                case 0: return d.Customer;
                case 1: return d.LicenceId;
                case 2: return d.Kind;
                case 3: return d.Tier;
                case 4: return d.Expires;
                case 5: return r.StatusText;
                case 6: return (d.Phone ?? "").TrimStart('\'');
                case 7: return d.Fingerprint;
                case 8: return d.Date;
                default: return d.File;
            }
        }

        void FillGrid(bool reload)
        {
            var all = RegisterStore.Rows(reload);
            if (RegisterStore.Error != null) Shell.Toast("تعذّرت قراءة السجل: " + RegisterStore.Error, false);
            string q = searchTxt.Text.Trim().ToLowerInvariant();
            IEnumerable<RegisterStore.Row> rows = all;
            if (filterExpiring.Checked) rows = rows.Where(r => r.Status == RegisterStore.Status.Expiring);
            else if (filterExpired.Checked) rows = rows.Where(r => r.Status == RegisterStore.Status.Expired);
            if (q.Length > 0) rows = rows.Where(r => r.Search.Contains(q));
            shown = rows.ToList();
            grid.RowCount = 0;
            grid.RowCount = shown.Count;
            grid.Invalidate();
            countLbl.Text = all.Count == 0 ? "لا توجد تراخيص في السجل بعد (" + Settings.RegisterPath + ")."
                : shown.Count == all.Count ? "عدد التراخيص: " + all.Count : "النتائج: " + shown.Count + " من " + all.Count;
        }

        RegisterStore.Row Selected()
        {
            int i = grid.CurrentCell != null ? grid.CurrentCell.RowIndex : -1;
            return i >= 0 && i < shown.Count ? shown[i] : null;
        }

        void PrefillSelected(bool newComputer)
        {
            var row = Selected();
            if (row == null) { Shell.Toast("اختر سطراً من السجل أولاً.", false); return; }
            tabIssue.Checked = true;
            Prefill(row, newComputer);
        }

        void OpenSelectedFile()
        {
            var row = Selected();
            if (row == null) { Shell.Toast("اختر سطراً من السجل أولاً.", false); return; }
            string path = Path.Combine(Settings.Folder, row.Data.File ?? "");
            if (File.Exists(path)) RepoTools.OpenFolderOf(path); else Shell.Toast("الملف غير موجود في مجلد التراخيص: " + row.Data.File, false);
        }
    }
}
