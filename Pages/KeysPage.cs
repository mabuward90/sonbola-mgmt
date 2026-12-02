using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace LicenceIssuer
{
    /// <summary>
    /// «المفاتيح»: the encrypted keys file (docs\TWO-KEYS.md - the licence key and the release key, its password once per run, its
    /// copy on the admin site), every other file of the keys folder with what it is for and whether it is the key Sonbola carries -
    /// never its contents - and a backup of the whole folder (a USB stick).
    /// </summary>
    sealed class KeysPage : Page
    {
        public override string Title { get { return "المفاتيح"; } }
        public override string Subtitle { get { return "ملف المفاتيح المشفّر ونسخته على الموقع، وكل ملفات مجلد المفاتيح وحالتها. لا يُعرض محتوى أي مفتاح."; } }

        ScrollPage view;
        DataGridView grid;
        Label folderLbl, summaryChip, backupLbl, vaultChip, vaultLbl, keysLbl, oldLbl;
        Banner migrateBanner;
        HRow vaultButtons;
        Button unlockBtn, downloadBtn, uploadBtn, passwordBtn, moveRawBtn;
        List<KeyInventory.Entry> entries = new List<KeyInventory.Entry>();
        KeyVaultClient client;

        public override void Build()
        {
            view = new ScrollPage { Dock = DockStyle.Fill };
            var v = view.Content;

            // ---- the encrypted keys file
            migrateBanner = v.Add(new Banner("المفاتيح ما زالت ملفات خام في مجلد المفاتيح. انقل مفتاح التراخيص ومفتاح التوقيع إلى ملف واحد مشفّر بكلمة مرور، تُحفظ نسخته على موقع الإدارة.", 2,
                Theme.Primary("نقل المفاتيح إلى الملف المشفّر", (s, e) => Migrate())));
            vaultChip = Theme.Chip();
            var vault = v.Add(new Card("ملف المفاتيح المشفّر", vaultChip));
            vaultLbl = vault.Add(Theme.Label("", Theme.Body(9.5f)));
            keysLbl = vault.Add(Theme.Label("", Theme.Body(9.5f)));
            vaultButtons = vault.Add(new HRow { Gap = Theme.Px(8) });
            unlockBtn = vaultButtons.Add(Theme.Primary("إدخال كلمة المرور", (s, e) => { Shell.Unlock(); Fill(); }));
            downloadBtn = vaultButtons.Add(Theme.Secondary("تنزيل من الموقع", (s, e) => Download()));
            uploadBtn = vaultButtons.Add(Theme.Secondary("رفع إلى الموقع", (s, e) => Upload()));
            passwordBtn = vaultButtons.Add(Theme.Secondary("تغيير كلمة المرور", (s, e) => ChangePassword()));
            moveRawBtn = vaultButtons.Add(Theme.Secondary("نقل الملفات الخام…", (s, e) => OfferMoveRaw(false)));
            vault.Add(Theme.Note("كلمة المرور لا تُحفظ في أي مكان، ولا يعرفها موقع الإدارة. إذا ضاعت ضاع الملف: النسخة الاحتياطية لا تُغني عنها."));

            // ---- the keys folder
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

            var list = v.Add(new Card("الملفات"));
            grid = new DataGridView();
            Theme.StyleGrid(grid);
            grid.VirtualMode = true;
            grid.Height = Theme.Px(380);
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
                e.CellStyle.ForeColor = en.Good ? Theme.Green : en.CriticalNow ? Theme.Red : Theme.Amber;
                e.CellStyle.Font = Theme.Semi(9.5f);
            };
            list.Add(grid);
            list.Add(Theme.Note("«مطابق لسنبلة»: المفتاح الخاص هو نصف المفتاح العام الذي يحمله البرنامج، فيقبل البرنامج ما يُوقَّع به. ملفات لا يعرفها المركز تظهر باسمها فقط."));

            var old = v.Add(new Card("مفاتيح قديمة (لا توقّع)"));
            oldLbl = old.Add(Theme.Label("", Theme.Body(9.5f)));
            old.Add(Theme.Note("نصفاها العامّان (التحديثات والتقارير) باقيان في البرنامج ليقبل ما وُقّع بهما قبل 2026-12-02. بعد الترحيل لا يوقّع المركز إلا من الملف المشفّر."));
            Controls.Add(view);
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

        /// <summary>Old = the two retired keys always; after the migration the two plain keys the file now holds too.</summary>
        static bool IsOld(KeyInventory.Entry e, bool vault)
        {
            return e.Known != null && (e.Known.Retired || (vault && e.Known.InVault != null));
        }

        void Fill()
        {
            bool vault = SigningKeys.VaultExists;
            var all = KeyInventory.Scan(Keys.Folder);
            entries = all.Where(e => !IsOld(e, vault)).ToList();
            grid.RowCount = 0; grid.RowCount = entries.Count; grid.Invalidate();
            folderLbl.Text = Keys.Folder + (Directory.Exists(Keys.Folder) ? "" : "   (غير موجود)");
            int bad = all.Count(e => e.Known != null && e.CriticalNow && !e.Good);
            Theme.SetChip(summaryChip, bad == 0 ? 1 : -1, bad == 0 ? "✓ المفاتيح الأساسية سليمة" : "✗ " + bad + " من المفاتيح الأساسية فيها مشكلة");
            backupLbl.Text = Settings.LastKeysBackup.HasValue
                ? "آخر نسخة احتياطية من هذا البرنامج: " + Settings.LastKeysBackup.Value.ToString("yyyy-MM-dd HH:mm") + ". احفظ النسخة خارج هذا الجهاز (ذاكرة USB في مكان آمن)."
                : "لم تُؤخذ نسخة احتياطية من هذا البرنامج بعد. ضياع مفتاح التراخيص يعني أن كل رخصة جديدة تحتاج إصدار برنامج جديد.";

            var olds = all.Where(e => IsOld(e, vault)).ToList();
            oldLbl.Text = string.Join("\n", olds.Select(e => e.Known.Title + "  ·  " + e.Known.File + "  ·  "
                + (e.State == KeyInventory.State.Missing ? "ليس في مجلد المفاتيح" : e.StateText)));

            FillVault(vault);
            view.Content.Relayout();
            Shell.RefreshBadges();
        }

        void FillVault(bool vault)
        {
            migrateBanner.Visible = !vault;
            var sb = new StringBuilder();
            KeyVault.Header h = null;
            string headerError = null;
            if (vault)
            {
                try { h = KeyVault.ReadHeader(File.ReadAllText(KeyVault.DefaultPath, Encoding.UTF8)); }
                catch (Exception ex) { headerError = ex.Message; }
            }
            if (!vault) Theme.SetChip(vaultChip, 2, "لم يُنشأ بعد");
            else if (h == null) Theme.SetChip(vaultChip, -1, "✗ تعذّرت قراءته");
            else if (!KeyVault.HeaderMatches(h)) Theme.SetChip(vaultChip, -1, "✗ لا يطابق سنبلة");
            else Theme.SetChip(vaultChip, SigningKeys.Unlocked ? 1 : 2, SigningKeys.Unlocked ? "✓ مفتوح لهذه الجلسة" : SigningKeys.NeedsPasswordText);

            sb.Append("الملف: ").Append(KeyVault.DefaultPath);
            if (!vault) sb.Append("  (غير موجود: المركز يوقّع من الملفات الخام حتى الترحيل)");
            else if (h != null) sb.Append("\nالنسخة على هذا الجهاز: ").Append(h.Revision).Append("  ·  حُفظت ").Append(h.SavedUtc);
            else sb.Append("\n").Append(headerError);
            sb.Append("\nالنسخة على موقع الإدارة: ").Append(Settings.KeyVaultSiteRevision.HasValue ? Settings.KeyVaultSiteRevision.Value.ToString() : "غير معروفة بعد")
              .Append("  ·  آخر مزامنة: ").Append(Settings.KeyVaultLastSync.HasValue ? Settings.KeyVaultLastSync.Value.ToString("yyyy-MM-dd HH:mm") : "لم تتم من هذا الجهاز");
            if (h != null && Settings.KeyVaultSiteRevision.HasValue && Settings.KeyVaultSiteRevision.Value > h.Revision)
                sb.Append("\n⚠ نسخة الموقع أحدث من نسخة هذا الجهاز: نزّلها.");
            else if (h != null && Settings.KeyVaultSiteRevision.HasValue && Settings.KeyVaultSiteRevision.Value < h.Revision)
                sb.Append("\n⚠ نسخة هذا الجهاز لم تُرفع بعد: ارفعها.");
            vaultLbl.Text = sb.ToString();
            vaultLbl.ForeColor = h == null && vault ? Theme.Red : Theme.Text;

            var k = new StringBuilder();
            foreach (var key in new[] { Tuple.Create(KeyVault.LicenceName, KeyVault.LicenceTitle + " (يوقّع الرخص)", ProgramKeys.Licence),
                                        Tuple.Create(KeyVault.ReleaseName, KeyVault.ReleaseTitle + " (يوقّع الإصدارات وتحديثات قاعدة البيانات والتقارير الخاصة)", ProgramKeys.Update) })
            {
                if (k.Length > 0) k.Append('\n');
                k.Append(key.Item2).Append("  ·  ");
                if (h != null)
                {
                    string sha = h.ShaOf(key.Item1);
                    k.Append("البصمة ").Append(KeyVault.Short(sha)).Append("  ·  ")
                     .Append(sha != null && sha == KeyVault.PublicSha256(key.Item3) ? "✓ مطابق لسنبلة" : "✗ لا يطابق البرنامج");
                }
                else k.Append("البصمة ").Append(KeyVault.Short(KeyVault.PublicSha256(key.Item3))).Append(" (ما يحمله البرنامج)");
            }
            keysLbl.Text = k.ToString();

            vaultButtons.Visible = true;
            unlockBtn.Visible = vault && !SigningKeys.Unlocked;
            uploadBtn.Visible = vault;
            passwordBtn.Visible = vault;
            moveRawBtn.Visible = vault && KeyInventory.RawKeysPresent(Keys.Folder).Count > 0;
            downloadBtn.Visible = true;   // a new PC takes the site's copy
            Ui.Relayout(vaultButtons);
        }

        // ------------------------------------------------------------------ the site

        bool SignedIn()
        {
            try { if (client == null) client = new KeyVaultClient(); }
            catch (ArgumentException ex) { Shell.Warn(ex.Message); return false; }
            if (client.SignedIn) return true;
            return KeyPrompt.SignIn(FindForm(), client);
        }

        void Synced(int siteRevision)
        {
            Settings.KeyVaultSiteRevision = siteRevision; Settings.KeyVaultLastSync = DateTime.Now; Settings.Save();
        }

        void Download()
        {
            if (!SignedIn()) return;
            try
            {
                UseWaitCursor = true;
                var o = KeyVaultSync.Download(client, KeyVault.DefaultPath, (local, site) =>
                    Shell.Ask("نسخة ملف المفاتيح على الموقع (" + site + ") أحدث من نسخة هذا الجهاز (" + local + ").\n\nاستبدال نسخة هذا الجهاز بها؟ تبقى نسخة هذا الجهاز بجانبه باسم .bak-" + local + "."));
                if (o.SiteRevision > 0) Synced(o.SiteRevision);
                if (o.Result == KeyVaultSync.DownloadResult.Written || o.Result == KeyVaultSync.DownloadResult.Replaced)
                {
                    // the file changed: its password (and keys) are asked again
                    SigningKeys.Close();
                    Shell.Toast(o.Message);
                    Fill();
                    Shell.Unlock();
                }
                else if (o.Result == KeyVaultSync.DownloadResult.UpToDate || o.Result == KeyVaultSync.DownloadResult.Declined) Shell.Toast(o.Message);
                else Shell.Warn(o.Message);
            }
            catch (Exception ex) when (ex is KeyVaultApiException || ex is KeyVaultException || ex is IOException || ex is UnauthorizedAccessException) { Shell.Warn("تعذّر التنزيل: " + ex.Message); }
            finally { UseWaitCursor = false; Fill(); }
        }

        /// <summary>Uploads the local file; true when the site holds it afterwards.</summary>
        bool Upload()
        {
            if (!SigningKeys.VaultExists) { Shell.Warn("لا يوجد ملف مفاتيح على هذا الجهاز."); return false; }
            if (!SignedIn()) return false;
            try
            {
                UseWaitCursor = true;
                var o = KeyVaultSync.Upload(client, KeyVault.DefaultPath, SigningKeys.Session);
                if (o.Result == KeyVaultSync.UploadResult.NeedsRenumber && Shell.Unlock())
                    o = KeyVaultSync.Upload(client, KeyVault.DefaultPath, SigningKeys.Session);
                Synced(o.SiteRevision);
                if (o.Result == KeyVaultSync.UploadResult.Uploaded || o.Result == KeyVaultSync.UploadResult.UpToDate) { Shell.Toast(o.Message); return true; }
                Shell.Warn(o.Message);
                return false;
            }
            catch (KeyVaultApiException ex)
            {
                if (ex.SiteRevision.HasValue) Synced(ex.SiteRevision.Value);
                Shell.Warn("تعذّر الرفع: " + ex.Message);
                return false;
            }
            catch (Exception ex) when (ex is KeyVaultException || ex is IOException || ex is UnauthorizedAccessException) { Shell.Warn("تعذّر الرفع: " + ex.Message); return false; }
            finally { UseWaitCursor = false; Fill(); }
        }

        // ------------------------------------------------------------------ the file

        void ChangePassword()
        {
            if (!Shell.Unlock()) return;
            string pw = KeyPrompt.NewPassword(FindForm(), "تغيير كلمة مرور ملف المفاتيح", "يُشفَّر الملف من جديد بكلمة المرور الجديدة (نسخة جديدة)، ثم يُرفع إلى الموقع. النسخ السابقة على الموقع تبقى بكلمة المرور القديمة.");
            if (pw == null) return;
            try
            {
                UseWaitCursor = true;
                string text = KeyVault.ChangePassword(SigningKeys.Session, pw);
                KeyVault.WriteFile(KeyVault.DefaultPath, text);
                KeyVault.OpenFile(KeyVault.DefaultPath, pw).Dispose();   // the file on disk opens with the new password
                Shell.Toast("غُيّرت كلمة المرور (النسخة " + SigningKeys.Session.Revision + ").");
            }
            catch (Exception ex) { Shell.Warn("تعذّر تغيير كلمة المرور: " + ex.Message); return; }
            finally { pw = null; UseWaitCursor = false; Fill(); }
            if (Shell.Ask("رفع النسخة الجديدة إلى موقع الإدارة الآن؟")) Upload();
        }

        /// <summary>
        /// The migration, once, by the owner (docs\TWO-KEYS.md): the two plain keys, each checked against the program, a new password
        /// twice, the file written and opened again to check it, uploaded; then the offer to move the plain files away.
        /// </summary>
        void Migrate()
        {
            if (SigningKeys.VaultExists) { Shell.Warn("ملف المفاتيح موجود مسبقاً: " + KeyVault.DefaultPath); Fill(); return; }
            string licence, release;
            try
            {
                if (!File.Exists(Keys.LicencePrivate)) { Shell.Warn("مفتاح التراخيص غير موجود: " + Keys.LicencePrivate + "\n\nإن كان الملف على الموقع فاضغط «تنزيل من الموقع»."); return; }
                if (!File.Exists(Keys.UpdateSigningPrivate)) { Shell.Warn("مفتاح التوقيع غير موجود: " + Keys.UpdateSigningPrivate); return; }
                licence = LicenceCore.ReadKey(Keys.LicencePrivate);
                release = LicenceCore.ReadKey(Keys.UpdateSigningPrivate);
                if (!LicenceCore.MatchesPublic(licence, ProgramKeys.Licence)) { Shell.Warn("مفتاح التراخيص لا يطابق ما يحمله برنامج سنبلة: لم يُنقل شيء."); return; }
                if (!LicenceCore.MatchesPublic(release, ProgramKeys.Update)) { Shell.Warn("مفتاح التوقيع لا يطابق ما يحمله برنامج سنبلة: لم يُنقل شيء."); return; }
            }
            catch (Exception ex) { Shell.Warn("تعذّرت قراءة المفاتيح: " + ex.Message); return; }

            string pw = KeyPrompt.NewPassword(FindForm(), "كلمة مرور ملف المفاتيح",
                "تحمي مفتاح التراخيص ومفتاح التوقيع في ملف واحد، نسخته على هذا الجهاز وعلى موقع الإدارة. تُطلب مرة واحدة في كل فتحة للمركز.\n\n"
                + "إذا ضاعت كلمة المرور ضاع الملف: لا الموقع ولا النسخة الاحتياطية على USB يعيدانها. احفظها في مكان آمن.");
            if (pw == null) { licence = release = null; return; }
            string path = KeyVault.DefaultPath;
            try
            {
                UseWaitCursor = true;
                string text = KeyVault.Create(licence, release, pw);
                KeyVault.WriteFile(path, text);
                KeySession s;
                try { s = KeyVault.OpenFile(path, pw); }
                catch (Exception)
                {
                    try { File.Delete(path); } catch { }
                    throw new KeyVaultException("لم يُفتح الملف بعد كتابته فحُذف. المفاتيح الخام باقية كما هي.");
                }
                SigningKeys.SetSession(s);
                Settings.KeyVaultSiteRevision = null; Settings.Save();
            }
            catch (Exception ex) { Shell.Warn("لم يكتمل النقل: " + ex.Message); Fill(); return; }
            finally { pw = null; licence = release = null; UseWaitCursor = false; }
            Fill();
            Shell.Toast("كُتب ملف المفاتيح المشفّر (النسخة 1) وفُتح للتحقق.");

            bool uploaded = Shell.Ask("كُتب ملف المفاتيح المشفّر وتحقق المركز منه.\n\nرفعه الآن إلى موقع الإدارة؟ (يحتاج حسابك في سنبلة أدمن مع التحقق بخطوتين)") && Upload();
            if (uploaded) OfferMoveRaw(true);
            else Shell.Warn("الملف على هذا الجهاز فقط حتى يُرفع: اضغط «رفع إلى الموقع» لاحقاً. الملفات الخام باقية في مجلد المفاتيح حتى ذلك الحين.");
        }

        /// <summary>
        /// Decision 3: the four plain private keys moved to a folder the owner picks (a USB stick) and taken out of the keys folder -
        /// only once the keys file is opened (checked) and the site holds this very copy, and only on his yes each time.
        /// </summary>
        void OfferMoveRaw(bool afterMigration)
        {
            var raw = KeyInventory.RawKeysPresent(Keys.Folder);
            if (raw.Count == 0) { Shell.Toast("لا توجد مفاتيح خام في مجلد المفاتيح."); return; }
            if (!SigningKeys.Unlocked && !Shell.Unlock()) return;
            int local;
            try { local = KeyVault.ReadHeader(File.ReadAllText(KeyVault.DefaultPath, Encoding.UTF8)).Revision; }
            catch (Exception ex) { Shell.Warn(ex.Message); return; }
            if (!afterMigration)
            {
                if (!SignedIn()) return;
                try
                {
                    var st = client.Status();
                    Synced(st.Revision);
                    string sha = KeyVault.Sha256OfText(File.ReadAllText(KeyVault.DefaultPath, Encoding.UTF8));
                    if (st.Revision != local || !string.Equals(st.Sha256 ?? "", sha, StringComparison.OrdinalIgnoreCase))
                    { Shell.Warn("نسخة الموقع ليست نسخة هذا الجهاز نفسها: ارفع الملف أو نزّله أولاً، ثم انقل الملفات الخام."); return; }
                }
                catch (KeyVaultApiException ex) { Shell.Warn(ex.Message); return; }
            }
            if (!Shell.Ask("ملف المفاتيح المشفّر على هذا الجهاز وعلى الموقع (النسخة " + local + ").\n\nنقل الملفات الخام (" + raw.Count + ": "
                + string.Join("، ", raw.Select(Path.GetFileName)) + ") إلى مجلد تختاره (ذاكرة USB مثلاً) وإزالتها من مجلد المفاتيح؟\n\n"
                + "تُنسخ أولاً ويُقارن كل ملف بنسخته، ثم تُحذف من مجلد المفاتيح.")) return;
            using (var d = new FolderBrowserDialog { Description = "اختر مكان الملفات الخام (ذاكرة USB مثلاً). يُنشأ فيه مجلد DigitalGate-raw-keys-<التاريخ>.", ShowNewFolderButton = true })
            {
                if (d.ShowDialog(FindForm()) != DialogResult.OK) return;
                try
                {
                    string dest = KeyInventory.MoveRawKeys(Keys.Folder, d.SelectedPath, DateTime.Now);
                    Shell.Toast("نُقلت الملفات الخام إلى " + dest);
                    Shell.Warn("نُقلت الملفات الخام إلى:\n" + dest + "\n\nاحفظ هذه النسخة بعيداً عن هذا الجهاز. المركز يوقّع الآن من الملف المشفّر وحده.");
                }
                catch (Exception ex) { Shell.Warn("لم تُنقل الملفات: " + ex.Message); }
            }
            Fill();
        }

        /// <summary>
        /// A signing key that is missing: made only where there is none - never a key the keys file holds, never a retired one
        /// (dbpatch / custom reports: the release key signs what they did) - and never over an existing one.
        /// </summary>
        void MakeMissing()
        {
            bool vault = SigningKeys.VaultExists;
            // a random secret the centre makes (مفتاح رموز الفنيين)
            foreach (var k in KeyInventory.Catalog.Where(k => k.RandomSecret && !File.Exists(System.IO.Path.Combine(Keys.Folder, k.File))).ToList())
            {
                if (!Shell.Ask("«" + k.Title + "» غير موجود في مجلد المفاتيح.\n\nإنشاؤه؟ إن كان في نسخة احتياطية أو على موقع الإدارة فأعده منها بدلاً من ذلك: "
                    + "سر جديد يوقف رمز كل فني حتى يُنشئ رمزاً جديداً من «حسابي».")) continue;
                try
                {
                    string path = KeyInventory.GenerateSecret(Keys.Folder, k);
                    Shell.Warn("أُنشئ " + k.Title + ":\n" + path + "\n\nضعه:\n" + k.SecretGoes + "\n\nثم خذ نسخة احتياطية من مجلد المفاتيح.");
                }
                catch (Exception ex) { Shell.Warn("تعذّر إنشاء السر: " + ex.Message); }
            }
            var missing = KeyInventory.Catalog.Where(k => k.ProgramPublicKey != null && !k.Retired && !(vault && k.InVault != null))
                .Where(k => !File.Exists(System.IO.Path.Combine(Keys.Folder, k.File))).ToList();
            if (missing.Count == 0) { Shell.Toast(vault ? "مفتاحا التوقيع في الملف المشفّر. المركز لا يُنشئ مفتاحاً بدلهما." : "مفاتيح التوقيع كلها موجودة. المركز لا يستبدل مفتاحاً موجوداً."); return; }
            foreach (var k in missing)
            {
                if (!Shell.Ask("«" + k.Title + "» غير موجود في مجلد المفاتيح.\n\nإنشاء مفتاح جديد؟ برنامج سنبلة لن يقبل ما يُوقَّع به حتى يوضع نصفه العام "
                    + "في البرنامج ويُبنى من جديد. إن كان المفتاح القديم في نسخة احتياطية، أو في ملف المفاتيح على الموقع، فأعده منها بدلاً من ذلك.")) continue;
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
}
