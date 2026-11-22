using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace LicenceIssuer
{
    /// <summary>«كود المشرف اليومي»: superadmin's password for today, yesterday and tomorrow (SupportCode.CodeFor, the reference).</summary>
    sealed class SupportCodePage : Page
    {
        public override string Title { get { return "كود المشرف اليومي"; } }
        public override string Subtitle { get { return "كلمة مرور superadmin لهذا اليوم: تُعطى لفني الدعم عند الحاجة فقط."; } }

        Banner missing;
        readonly Label[] codes = new Label[3], dates = new Label[3];
        readonly Button[] copies = new Button[3];
        readonly string[] raw = new string[3];
        ScrollPage view;

        public override void Build()
        {
            view = new ScrollPage { Dock = DockStyle.Fill };
            var c = view.Content;
            missing = c.Add(new Banner("", -1, Theme.Secondary("الإعدادات", (s, e) => Shell.Navigate("settings"))));
            var row = c.Add(new HRow { Stretch = true, Gap = Theme.Px(14) });
            string[] titles = { "أمس", "اليوم", "غداً" };
            int[] order = { 0, 1, 2 };   // yesterday at the right, today in the middle, tomorrow at the left (the reading order)
            foreach (int i in order)
            {
                var card = row.Add(new Card(titles[i], null, i == 1 ? Theme.GreenLight : (Color?)null, i == 1 ? Theme.GreenSoft : (Color?)null), i == 1 ? 1.4f : 1f);
                codes[i] = card.Add(Theme.Label("—", Theme.Bold(i == 1 ? 30f : 20f), i == 1 ? Theme.GreenDark : Theme.Text));
                codes[i].RightToLeft = RightToLeft.No; codes[i].TextAlign = ContentAlignment.MiddleCenter;
                dates[i] = card.Add(Theme.Note(""));
                dates[i].TextAlign = ContentAlignment.MiddleCenter;
                int k = i;
                copies[i] = card.Add(i == 1 ? Theme.Primary("نسخ الكود", (s, e) => CopyCode(k)) : Theme.Secondary("نسخ", (s, e) => CopyCode(k)));
            }
            var info = c.Add(new Card("كيف يُستعمل"));
            info.Add(Theme.Label(
                "• يدخل الفني باسم المستخدم superadmin وهذا الكود كلمةَ مرور.\n" +
                "• يقبل البرنامج كود أمس واليوم وغد (فرق التوقيت بين جهازك وجهاز الزبون).\n" +
                "• الكود محسوب من سر في مجلد المفاتيح (support-secret.txt) ولا يُرسل إلى أي مكان.\n" +
                "• لفك كلمة مرور مستخدم نسيها استعمل «فك كلمة المرور» بدلاً من إعطاء هذا الكود.", Theme.Body(9.5f)));
            var phone = c.Add(new Card("على الهاتف"));
            phone.Add(Theme.Label(
                "صفحة واحدة تفتحها في متصفح الهاتف بلا إنترنت: كود المشرف لأي يوم، وكود فك كلمة المرور. "
                + "الصفحة تحتوي السر نفسه، فاحفظ نسخة الهاتف كما تحفظ المفتاح.", Theme.Body(9.5f)));
            phoneBtn = phone.Add(new HRow()).Add(Theme.Secondary("إنشاء صفحة الهاتف…", (s, e) => SavePhonePage()));
            Controls.Add(view);
        }

        Button phoneBtn;

        /// <summary>support-code.html (it was support-code.ps1 -PhonePage): by default in the keys folder, beside the secret.</summary>
        void SavePhonePage()
        {
            if (!Keys.Present(Keys.SupportSecret)) { Shell.Warn("سر كود المشرف غير موجود: " + Keys.SupportSecret); return; }
            using (var d = new SaveFileDialog { Filter = "صفحة (*.html)|*.html", FileName = "support-code.html", InitialDirectory = Keys.Folder, OverwritePrompt = true })
            {
                if (d.ShowDialog(FindForm()) != DialogResult.OK) return;
                try
                {
                    File.WriteAllText(d.FileName, SupportCode.PhonePage(Keys.SupportSecret), new UTF8Encoding(false));
                    RepoTools.OpenFolderOf(d.FileName);
                    Shell.Warn("كُتبت الصفحة:\n" + d.FileName + "\n\nانقلها إلى الهاتف وافتحها في المتصفح. فيها السر نفسه: لا ترسلها عبر واتساب أو البريد، ولا تتركها في مكان مشترك.");
                }
                catch (Exception ex) { Shell.Warn("تعذّرت كتابة الصفحة: " + ex.Message); }
            }
        }

        void CopyCode(int i) { if (raw[i] != null) Shell.Copy(raw[i], "نُسخ الكود " + (i == 1 ? "لليوم." : i == 0 ? "لأمس." : "لغد.")); }

        public override void Opened(object arg)
        {
            string why = null; byte[] secret = null;
            if (!Keys.Present(Keys.SupportSecret)) why = "سر كود المشرف غير موجود: " + Keys.SupportSecret;
            else try { secret = SupportCode.ReadSecret(Keys.SupportSecret); } catch (Exception ex) { why = "تعذّرت قراءة السر: " + ex.Message; }
            missing.Message.Text = why ?? ""; missing.Visible = why != null;
            for (int i = 0; i < 3; i++)
            {
                var day = DateTime.Today.AddDays(i - 1);
                raw[i] = secret != null ? SupportCode.CodeFor(secret, day) : null;
                codes[i].Text = raw[i] != null ? SupportCode.FormatGrouped(raw[i]) : "—";
                dates[i].Text = day.ToString("dddd yyyy-MM-dd", new CultureInfo("ar-SA") { DateTimeFormat = { Calendar = new GregorianCalendar() } });
                copies[i].Enabled = raw[i] != null;
            }
            phoneBtn.Enabled = secret != null;
            view.Content.Relayout();
        }
    }

    /// <summary>
    /// «فك كلمة المرور» (docs\PASSWORD-RESET.md): the customer reads the 10-digit request code from the sign-in's «نسيت كلمة
    /// المرور»; this gives the 8-digit unlock code for that request and that user - SupportCode.ResetUnlock, the same as PasswordReset.cs.
    /// </summary>
    sealed class ResetPage : Page
    {
        public override string Title { get { return "فك كلمة المرور"; } }
        public override string Subtitle { get { return "كود الفك لمستخدم نسي كلمة مروره، دون إنترنت عند الزبون."; } }

        Banner missing;
        TextBox requestTxt, userTxt;
        Label requestChip, unlockLbl, unlockNote;
        Button computeBtn, copyBtn;
        Card result;
        ScrollPage view;
        string unlock;

        static string LogPath { get { return Path.Combine(Settings.AppDir, "password-resets.csv"); } }

        public override void Build()
        {
            view = new ScrollPage { Dock = DockStyle.Fill };
            var c = view.Content;
            missing = c.Add(new Banner("", -1, Theme.Secondary("الإعدادات", (s, e) => Shell.Navigate("settings"))));

            var form = c.Add(new Card("طلب الزبون"));
            requestTxt = Theme.Input("00000 00000", true);
            requestTxt.Font = Theme.Mono(13f);
            requestTxt.TextChanged += (s, e) => { ShowRequestState(); HideResult(); };
            requestChip = Theme.Chip();
            var rr = new HRow { Gap = Theme.Px(8) };
            rr.Add(requestTxt, 1);
            rr.Add(requestChip);
            userTxt = Theme.Input("كما يكتبه في شاشة الدخول", true);
            userTxt.TextChanged += (s, e) => HideResult();
            var fr = form.Add(new HRow { Gap = Theme.Px(14) });
            fr.Add(new Field("كود الطلب (10 أرقام من شاشة «نسيت كلمة المرور»)", rr, "تُقبل الأرقام العربية والمسافات. يُكشف الرقم الخاطئ قبل الحساب."), 55);
            fr.Add(new Field("اسم المستخدم", userTxt, "بعد التأكد من هوية المتصل وأنه صاحب الحساب أو مدير الشركة."), 45);
            var actions = form.Add(new HRow { Gap = Theme.Px(8) });
            computeBtn = actions.Add(Theme.Primary("احسب كود الفك", (s, e) => Compute()));
            actions.Add(Theme.Secondary("تفريغ", (s, e) => { requestTxt.Text = userTxt.Text = ""; requestTxt.Focus(); }));
            AcceptButtonOf(requestTxt); AcceptButtonOf(userTxt);

            result = c.Add(new Card("كود الفك", null, Theme.GreenLight, Theme.GreenSoft));
            unlockLbl = result.Add(Theme.Label("", Theme.Bold(30f), Theme.GreenDark));
            unlockLbl.RightToLeft = RightToLeft.No; unlockLbl.TextAlign = ContentAlignment.MiddleCenter;
            unlockNote = result.Add(Theme.Label("", Theme.Body(9.5f), Theme.GreenDark));
            var rb = result.Add(new HRow { Gap = Theme.Px(8) });
            copyBtn = rb.Add(Theme.Primary("نسخ الكود", (s, e) => { if (unlock != null) Shell.Copy(unlock, "نُسخ كود الفك."); }));
            rb.Add(Theme.Secondary("فتح سجل الطلبات", (s, e) => { if (File.Exists(LogPath)) RepoTools.OpenFile(LogPath); else Shell.Toast("لا يوجد سجل بعد.", false); }));
            result.Visible = false;

            var info = c.Add(new Card("قبل أن تعطي الكود"));
            info.Add(Theme.Label(
                "• الكود صالح لهذا الطلب ولهذا المستخدم فقط، لمدة 30 دقيقة ومرة واحدة، وخمس محاولات خاطئة تُلغي الطلب.\n" +
                "• لا يعمل لمستخدم superadmin (رقم 10).\n" +
                "• يُبلَّغ مالك الشركة في أول دخول له أن كلمة المرور أُعيد تعيينها.\n" +
                "• يُسجَّل هنا وقت الطلب واسم المستخدم وكود الطلب فقط (لا يُحفظ كود الفك).", Theme.Body(9.5f)));
            Controls.Add(view);
        }

        void AcceptButtonOf(TextBox t) { t.KeyDown += (s, e) => { if (e.KeyCode == System.Windows.Forms.Keys.Enter) { e.SuppressKeyPress = true; Compute(); } }; }

        public override void Opened(object arg)
        {
            string why = Keys.Present(Keys.SupportSecret) ? null : "سر كود المشرف غير موجود (يُحسب منه كود الفك): " + Keys.SupportSecret;
            missing.Message.Text = why ?? ""; missing.Visible = why != null;
            computeBtn.Enabled = why == null;
            requestTxt.Focus();
        }

        void ShowRequestState()
        {
            string d = SupportCode.ResetDigits(requestTxt.Text);
            if (d.Length == 0) Theme.SetChip(requestChip, 0, "");
            else if (d.Length < 10) Theme.SetChip(requestChip, 0, d.Length + " / 10");
            else Theme.SetChip(requestChip, SupportCode.ResetCodeValid(d) ? 1 : -1, SupportCode.ResetCodeValid(d) ? "✓ صحيح" : "✗ رقم خاطئ");
        }

        void HideResult() { if (result != null && result.Visible) { result.Visible = false; unlock = null; } }

        void Compute()
        {
            string d = SupportCode.ResetDigits(requestTxt.Text);
            if (!SupportCode.ResetCodeValid(d)) { Shell.Warn("كود الطلب غير صحيح: اطلب من الزبون قراءته مرة أخرى (عشرة أرقام)."); requestTxt.Focus(); return; }
            if (string.IsNullOrWhiteSpace(userTxt.Text)) { Shell.Warn("اكتب اسم المستخدم كما يكتبه في شاشة الدخول."); userTxt.Focus(); return; }
            if (userTxt.Text.Trim().Equals("superadmin", StringComparison.OrdinalIgnoreCase)) { Shell.Warn("لا يُفك superadmin بهذه الطريقة: أعطه كود المشرف اليومي."); return; }
            try
            {
                unlock = SupportCode.ResetUnlock(SupportCode.ReadSecret(Keys.SupportSecret), d, userTxt.Text);
                unlockLbl.Text = SupportCode.FormatGrouped(unlock);
                unlockNote.Text = "للمستخدم «" + userTxt.Text.Trim() + "» وكود الطلب " + d.Substring(0, 5) + " " + d.Substring(5) + ". يكتبه الزبون في النافذة نفسها التي أعطته كود الطلب.";
                result.Visible = true;
                view.Content.Relayout();
                Log(d, userTxt.Text.Trim());
                Shell.Toast("حُسب كود الفك.");
            }
            catch (Exception ex) { Shell.Warn("تعذّر الحساب: " + ex.Message); }
        }

        static void Log(string digits, string user)
        {
            try
            {
                bool fresh = !File.Exists(LogPath);
                Directory.CreateDirectory(Path.GetDirectoryName(LogPath));
                var line = DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + ",\"" + user.Replace("\"", "\"\"") + "\",'" + digits;
                File.AppendAllText(LogPath, (fresh ? "الوقت,المستخدم,كود الطلب\r\n" : "") + line + "\r\n", new UTF8Encoding(true));
            }
            catch { }
        }
    }
}
