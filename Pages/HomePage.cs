using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace LicenceIssuer
{
    /// <summary>
    /// «الرئيسية»: what needs the owner today, in one look - today's superadmin code, the licences running out (with «تجديد»),
    /// the keys (a missing or wrong one, the last backup) and the usual actions one click away.
    /// </summary>
    sealed class HomePage : Page
    {
        public override string Title { get { return "الرئيسية"; } }
        public override string Subtitle { get { return "ما يحتاجك اليوم في سنبلة، في نظرة واحدة."; } }

        ScrollPage view;
        Label codeLbl, codeNote, statTotal, statExpiring, statExpired, keysLbl;
        Button codeCopy;
        VStack renewList;
        Banner backupBanner, keysBanner;
        string code;

        public override void Build()
        {
            view = new ScrollPage { Dock = DockStyle.Fill };
            var c = view.Content;

            keysBanner = c.Add(new Banner("", -1, Theme.Secondary("المفاتيح", (s, e) => Shell.Navigate("keys"))));
            backupBanner = c.Add(new Banner("", 2, Theme.Secondary("نسخ احتياطي الآن", (s, e) => Shell.Navigate("keys", "backup"))));

            var top = c.Add(new HRow { Stretch = true, Gap = Theme.Px(14) });

            // today's code
            var codeCard = top.Add(new Card("كود المشرف اليوم"), 1);
            codeLbl = codeCard.Add(Theme.Label("", Theme.Bold(26f), Theme.GreenDark));
            codeLbl.RightToLeft = RightToLeft.No; codeLbl.TextAlign = ContentAlignment.MiddleCenter;
            codeNote = codeCard.Add(Theme.Note(""));
            var cb = codeCard.Add(new HRow { Gap = Theme.Px(8) });
            codeCopy = cb.Add(Theme.Primary("نسخ الكود", (s, e) => { if (code != null) Shell.Copy(code, "نُسخ كود المشرف لليوم."); }));
            cb.Add(Theme.Secondary("أمس وغداً", (s, e) => Shell.Navigate("support-code")));

            // the licences in numbers
            var stats = top.Add(new Card("التراخيص"), 1);
            var sr = stats.Add(new HRow { Gap = Theme.Px(10) });
            statTotal = Stat(sr, "في السجل", Theme.GreenDark);
            statExpiring = Stat(sr, "تنتهي خلال 30 يوماً", Theme.Amber);
            statExpired = Stat(sr, "منتهية", Theme.Red);
            var lb = stats.Add(new HRow { Gap = Theme.Px(8) });
            lb.Add(Theme.Primary("إصدار ترخيص", (s, e) => Shell.Navigate("licences")));
            lb.Add(Theme.Secondary("سجل التراخيص", (s, e) => Shell.Navigate("licences", "register")));

            // licences to renew
            var renew = c.Add(new Card("تراخيص تحتاج التجديد"));
            renew.Add(Theme.Note("آخر ترخيص لكل زبون وجهاز، ينتهي خلال 30 يوماً أو انتهى خلال آخر 60 يوماً (التجريبي مستثنى)."));
            renewList = renew.Add(new VStack { Gap = Theme.Px(6) });

            // the keys and the usual actions
            var bottom = c.Add(new HRow { Stretch = true, Gap = Theme.Px(14) });
            var keys = bottom.Add(new Card("المفاتيح"), 1);
            keysLbl = keys.Add(Theme.Label("", Theme.Body(9.5f), Theme.Text));
            keys.Add(new HRow()).Add(Theme.Secondary("فتح صفحة المفاتيح", (s, e) => Shell.Navigate("keys")));

            var quick = bottom.Add(new Card("اختصارات"), 1);
            var q1 = quick.Add(new HRow { Gap = Theme.Px(8) });
            q1.Add(Theme.Secondary("فك كلمة مرور", (s, e) => Shell.Navigate("reset")));
            q1.Add(Theme.Secondary("عرض سعر جديد", (s, e) => Shell.Navigate("quotes", "new")));
            var q2 = quick.Add(new HRow { Gap = Theme.Px(8) });
            q2.Add(Theme.Secondary("توقيع تقرير خاص", (s, e) => Shell.Navigate("reports")));
            q2.Add(Theme.Secondary("توقيع تحديث قاعدة بيانات", (s, e) => Shell.Navigate("dbpatch")));

            Controls.Add(view);
        }

        static Label Stat(HRow row, string caption, Color color)
        {
            var box = row.Add(new VStack { Gap = Theme.Px(0) }, 1);
            var n = box.Add(Theme.Label("0", Theme.Bold(22f), color));
            box.Add(Theme.Note(caption));
            return n;
        }

        public override void Opened(object arg)
        {
            view.Content.SuspendLayout();
            try { Fill(); }
            finally { view.Content.ResumeLayout(false); view.Content.Relayout(); }
        }

        void Fill()
        {
            // the code
            code = null;
            try
            {
                if (Keys.Present(Keys.SupportSecret))
                {
                    code = SupportCode.CodeFor(SupportCode.ReadSecret(Keys.SupportSecret), DateTime.Today);
                    codeLbl.Text = SupportCode.FormatGrouped(code);
                    codeNote.Text = "صالح اليوم " + DateTime.Today.ToString("yyyy-MM-dd") + " (ويقبل البرنامج كود أمس وغد أيضاً).";
                }
                else { codeLbl.Text = "—"; codeNote.Text = "سر كود المشرف غير موجود في مجلد المفاتيح."; }
            }
            catch (Exception ex) { codeLbl.Text = "—"; codeNote.Text = "تعذّرت قراءة السر: " + ex.Message; }
            codeCopy.Enabled = code != null;

            // the licences
            var rows = RegisterStore.Rows();
            statTotal.Text = rows.Count.ToString();
            statExpiring.Text = rows.Count(r => r.Status == RegisterStore.Status.Expiring).ToString();
            statExpired.Text = rows.Count(r => r.Status == RegisterStore.Status.Expired).ToString();

            renewList.Clear();
            var due = RegisterStore.NeedingRenewal();
            if (RegisterStore.Error != null) renewList.Add(Theme.Note("تعذّرت قراءة السجل: " + RegisterStore.Error));
            else if (due.Count == 0) renewList.Add(Theme.Label("✓ لا يوجد ترخيص يحتاج التجديد الآن.", Theme.Semi(9.5f), Theme.Green));
            foreach (var r in due.Take(10))
            {
                var row = renewList.Add(new HRow { Gap = Theme.Px(10) });
                var name = row.Add(Theme.Label(r.Data.Customer + "  ·  " + r.Data.Tier + "  ·  " + r.Data.Expires, Theme.Body(9.5f)), 1);
                name.TextAlign = ContentAlignment.MiddleLeft; name.Height = Theme.ControlHeight; name.MinimumSize = new Size(0, Theme.ControlHeight);
                var chip = row.Add(Theme.Chip());
                Theme.SetChip(chip, r.Status == RegisterStore.Status.Expired ? -1 : 2, r.StatusText);
                chip.Height = Theme.ControlHeight;
                var copy = r;
                row.Add(Theme.Primary("تجديد", (s, e) => Shell.Navigate("licences", new RenewRequest { Row = copy })));
            }
            if (due.Count > 10) renewList.Add(Theme.Note("و" + (due.Count - 10) + " غيرها: افتح سجل التراخيص واختر «تنتهي خلال 30 يوماً» أو «منتهية»."));

            // the keys
            var entries = KeyInventory.Catalog.Select(k => KeyInventory.Check(k, Keys.Folder)).ToList();
            var bad = entries.Where(e => e.Known.Critical && !e.Good).ToList();
            keysLbl.Text = "مجلد المفاتيح: " + Keys.Folder + "\n"
                + "المفاتيح الأساسية السليمة: " + entries.Count(e => e.Known.Critical && e.Good) + " من " + entries.Count(e => e.Known.Critical)
                + "\nآخر نسخة احتياطية: " + (Settings.LastKeysBackup.HasValue ? Settings.LastKeysBackup.Value.ToString("yyyy-MM-dd HH:mm") : "لم تُؤخذ من هذا البرنامج");
            keysBanner.Message.Text = bad.Count == 0 ? "" : "مفاتيح أساسية فيها مشكلة: " + string.Join("، ", bad.Select(e => e.Known.Title + " (" + e.StateText.TrimStart('✗', ' ') + ")")) + ".";
            keysBanner.Visible = bad.Count > 0;
            bool old = !Settings.LastKeysBackup.HasValue || (DateTime.Now - Settings.LastKeysBackup.Value).TotalDays > 30;
            backupBanner.Message.Text = !Settings.LastKeysBackup.HasValue
                ? "لا توجد نسخة احتياطية مسجّلة لمجلد المفاتيح. ضياع المفاتيح يوقف إصدار التراخيص والتوقيع نهائياً."
                : "آخر نسخة احتياطية للمفاتيح قبل " + (int)(DateTime.Now - Settings.LastKeysBackup.Value).TotalDays + " يوماً.";
            backupBanner.Visible = old && Directory(Keys.Folder);
            Shell.RefreshBadges();
        }

        static bool Directory(string path) { try { return System.IO.Directory.Exists(path); } catch { return false; } }
    }
}
