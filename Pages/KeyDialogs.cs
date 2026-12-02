using System;
using System.Drawing;
using System.Windows.Forms;

namespace LicenceIssuer
{
    /// <summary>
    /// The small windows of the keys file (docs\TWO-KEYS.md), in the centre's look: its password once per run, a new password
    /// twice, and the sign-in to the admin site (user, password, two-step code). A password typed here is handed straight to
    /// KeyVault / KeyVaultClient and never kept, written or shown.
    /// </summary>
    sealed class KeyPrompt : Form
    {
        readonly VStack body;
        readonly Label error;
        readonly Button ok;
        /// <summary>Runs on «موافق»: null = close with OK; else the sentence shown and the window stays.</summary>
        public Func<string> Accept;

        KeyPrompt(string title, string text)
        {
            AutoScaleMode = AutoScaleMode.None;
            Text = title;
            RightToLeft = RightToLeft.Yes; RightToLeftLayout = true;
            Font = Theme.Body(); BackColor = Theme.CardBack; ForeColor = Theme.Text;
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            body = new VStack { Dock = DockStyle.Fill, Padding = Theme.Px(22, 18, 22, 18), Gap = Theme.Px(10), BackColor = Theme.CardBack };
            body.Add(Theme.Label(title, Theme.Section(), Theme.GreenDark));
            if (!string.IsNullOrEmpty(text)) body.Add(Theme.Label(text, Theme.Body(9.5f), Theme.Text));
            error = Theme.Label("", Theme.Semi(9.5f), Theme.Red);
            ok = Theme.Primary("موافق", (s, e) => Done());
            Controls.Add(body);
            AcceptButton = ok;
        }

        TextBox Box(string label, bool secret, string hint = null)
        {
            var t = Theme.Input(null, true);
            if (secret) t.UseSystemPasswordChar = true;
            body.Add(new Field(label, t, hint));
            return t;
        }

        void Finish(string cancelText = "إلغاء")
        {
            body.Add(error);
            error.Visible = false;
            var row = body.Add(new HRow { Gap = Theme.Px(8) });
            row.Add(ok);
            var cancel = row.Add(Theme.Secondary(cancelText, (s, e) => { DialogResult = DialogResult.Cancel; Close(); }));
            CancelButton = cancel;
            int w = Theme.Px(460);
            ClientSize = new Size(w, body.Measure(w) + Theme.Px(40));
        }

        void Done()
        {
            string why;
            Cursor = Cursors.WaitCursor; ok.Enabled = false;
            try { why = Accept == null ? null : Accept(); }
            catch (Exception ex) { why = ex.Message; }
            finally { Cursor = Cursors.Default; ok.Enabled = true; }
            if (why == null) { DialogResult = DialogResult.OK; Close(); return; }
            error.Text = why; error.Visible = true;
            ClientSize = new Size(ClientSize.Width, body.Measure(ClientSize.Width) + Theme.Px(40));
            body.Relayout();
        }

        /// <summary>
        /// The keys file's password, once for this run: the file is opened in the window, a wrong password says so and lets the
        /// owner try again. Null = cancelled.
        /// </summary>
        public static KeySession Unlock(IWin32Window owner, string vaultPath, string why = null)
        {
            KeySession session = null;
            using (var f = new KeyPrompt("كلمة مرور ملف المفاتيح", why ?? "مفتاح التراخيص ومفتاح التوقيع في الملف المشفّر. تُطلب كلمة المرور مرة واحدة في كل فتحة للمركز، وتُمسح المفاتيح من الذاكرة عند الإغلاق."))
            {
                var pw = f.Box("كلمة المرور", true);
                f.Accept = () =>
                {
                    try { session = KeyVault.OpenFile(vaultPath, pw.Text); return null; }
                    catch (KeyVaultException ex) { pw.SelectAll(); pw.Focus(); return ex.Message; }
                    finally { if (session == null) pw.Text = ""; }
                };
                f.Finish("بدون كلمة المرور");
                f.Shown += (s, e) => pw.Focus();
                if (owner == null) { f.StartPosition = FormStartPosition.CenterScreen; f.TopMost = true; f.ShowInTaskbar = true; }
                var r = owner == null ? f.ShowDialog() : f.ShowDialog(owner);
                pw.Text = "";
                return r == DialogResult.OK ? session : null;
            }
        }

        /// <summary>A new password for the keys file, typed twice (12 characters at least). Null = cancelled.</summary>
        public static string NewPassword(IWin32Window owner, string title, string text)
        {
            string result = null;
            using (var f = new KeyPrompt(title, text))
            {
                var a = f.Box("كلمة المرور الجديدة", true, KeyVault.MinPasswordLength + " حرفاً على الأقل. لا تُحفظ في أي مكان: إذا ضاعت ضاع الملف.");
                var b = f.Box("أعد كتابتها", true);
                f.Accept = () =>
                {
                    if (a.Text.Length < KeyVault.MinPasswordLength) return "كلمة المرور " + KeyVault.MinPasswordLength + " حرفاً على الأقل.";
                    if (a.Text != b.Text) { b.Text = ""; b.Focus(); return "الكلمتان غير متطابقتين."; }
                    result = a.Text;
                    return null;
                };
                f.Finish();
                f.Shown += (s, e) => a.Focus();
                var r = f.ShowDialog(owner);
                a.Text = b.Text = "";
                return r == DialogResult.OK ? result : null;
            }
        }

        /// <summary>The owner's Sonbola Admin account, with the two-step code, for the site's key vault. False = cancelled.</summary>
        public static bool SignIn(IWin32Window owner, KeyVaultClient client)
        {
            using (var f = new KeyPrompt("الدخول إلى موقع الإدارة", "حسابك في سنبلة أدمن مع رمز التحقق بخطوتين. الدخول للمزامنة فقط ويُنسى عند إغلاق المركز. كلمة مرور ملف المفاتيح لا تُرسل أبداً."))
            {
                var user = f.Box("اسم المستخدم", false);
                var pw = f.Box("كلمة المرور", true);
                var code = f.Box("رمز التحقق بخطوتين", false);
                f.Accept = () =>
                {
                    if (user.Text.Trim().Length == 0 || pw.Text.Length == 0 || code.Text.Trim().Length == 0) return "اكتب اسم المستخدم وكلمة المرور ورمز التحقق.";
                    try { client.SignIn(user.Text.Trim(), pw.Text, code.Text.Trim()); return null; }
                    catch (KeyVaultApiException ex) { code.Text = ""; return ex.Message; }
                };
                f.Finish();
                f.Shown += (s, e) => user.Focus();
                var r = f.ShowDialog(owner);
                pw.Text = "";
                return r == DialogResult.OK;
            }
        }
    }
}
