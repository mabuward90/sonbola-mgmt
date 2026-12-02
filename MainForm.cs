using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace LicenceIssuer
{
    /// <summary>
    /// مركز إدارة سنبلة: one window for everything the owner does for Sonbola outside the program - licences, the daily superadmin
    /// code, the password-reset unlock code, signing custom reports and database updates, price quotes, the
    /// keys and the settings.
    ///
    /// REBUILT 2026-11-18 (the owner: «ادائه سيء جدا … تحسين المشروع بالكلية ليغطي جميع احتياجاتي»). The first version took
    /// ~13 s to show its window and carried the whole desktop program (115 MB). Now: no reference to Project 1; a page is built
    /// the first time it is opened, not at start; the layout is Ui.cs's one-pass column and row instead of nested auto-sized
    /// tables; one shared Font per size; no path boxes on the pages (one keys folder in «الإعدادات»); copies and confirmations
    /// show in the status line, not in message boxes.
    /// </summary>
    public sealed class MainForm : Form
    {
        readonly Label headerTitle, headerSub, statusLbl;
        readonly Panel host;
        readonly NavPanel nav;
        readonly Timer statusTimer = new Timer { Interval = 5000 };
        readonly Dictionary<string, Func<Page>> factories = new Dictionary<string, Func<Page>>();
        readonly Dictionary<string, Page> pages = new Dictionary<string, Page>();
        public Page Current { get; private set; }

        public MainForm()
        {
            SuspendLayout();
            AutoScaleMode = AutoScaleMode.None;
            Text = "مركز إدارة سنبلة";
            RightToLeft = RightToLeft.Yes; RightToLeftLayout = true;
            Font = Theme.Body(); BackColor = Theme.Back; ForeColor = Theme.Text;
            StartPosition = FormStartPosition.Manual;
            DoubleBuffered = true;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            // header
            var header = new Panel { Dock = DockStyle.Top, Height = Theme.Px(68), BackColor = Theme.GreenDark };
            headerTitle = new Label { Text = "مركز إدارة سنبلة", Font = Theme.Title(), ForeColor = Color.White, AutoSize = false, BackColor = Color.Transparent, UseMnemonic = false };
            headerSub = new Label { Font = Theme.Body(9.5f), ForeColor = Theme.Gold, AutoSize = false, BackColor = Color.Transparent, UseMnemonic = false };
            header.Controls.Add(headerTitle); header.Controls.Add(headerSub);
            header.Layout += (s, e) =>
            {
                int pad = Theme.Px(24), w = header.ClientSize.Width - pad * 2;
                headerTitle.SetBounds(pad, Theme.Px(6), w, Theme.Px(36));
                headerSub.SetBounds(pad, Theme.Px(40), w, Theme.Px(22));
            };

            // status line
            var status = new Panel { Dock = DockStyle.Bottom, Height = Theme.Px(30), BackColor = Theme.CardBack };
            statusLbl = new Label { Dock = DockStyle.Fill, Font = Theme.Small(), ForeColor = Theme.Muted, TextAlign = ContentAlignment.MiddleLeft, Padding = Theme.Px(16, 0, 16, 0), UseMnemonic = false };
            status.Controls.Add(statusLbl);
            status.Paint += (s, e) => { using (var p = new Pen(Theme.Line)) e.Graphics.DrawLine(p, 0, 0, status.Width, 0); };
            statusTimer.Tick += (s, e) => { statusTimer.Stop(); ShowDiagnostics(); };

            // navigation (the right-hand column in a right-to-left window)
            // DockStyle.Left: the form is mirrored (RightToLeftLayout), so the logical left is the screen's right
            nav = new NavPanel { Dock = DockStyle.Left, Width = Theme.Px(236) };
            nav.Navigated += id => Navigate(id);

            host = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Back };

            Controls.Add(host);
            Controls.Add(nav);
            Controls.Add(status);
            Controls.Add(header);

            Register("home", "الرئيسية", null, () => new HomePage());
            Register("licences", "التراخيص", "التراخيص والدعم", () => new LicencesPage());
            Register("support-code", "كود المشرف اليومي", null, () => new SupportCodePage());
            Register("reset", "فك كلمة المرور", null, () => new ResetPage());
            Register("reports", "التقارير الخاصة", "التوقيع والنشر", () => new CustomReportsPage());
            Register("dbpatch", "تحديثات قاعدة البيانات", null, () => new DbPatchPage());
            Register("release", "توقيع إصدار البرنامج", null, () => new ReleasePage());
            Register("quotes", "عروض الأسعار", "المبيعات", () => new QuotesPage());
            Register("contracts", "العقود", null, () => new ContractsPage());
            Register("keys", "المفاتيح", "النظام", () => new KeysPage());
            Register("settings", "الإعدادات", null, () => new SettingsPage());
            nav.Finish();

            var wa = Screen.PrimaryScreen.WorkingArea;
            int w = Math.Min(Theme.Px(1240), wa.Width - Theme.Px(24)), h = Math.Min(Theme.Px(800), wa.Height - Theme.Px(24));
            Bounds = new Rectangle(wa.Left + (wa.Width - w) / 2, wa.Top + (wa.Height - h) / 2, w, h);
            MinimumSize = new Size(Math.Min(Theme.Px(900), w), Math.Min(Theme.Px(560), h));
            WindowState = FormWindowState.Maximized;   // the owner, 2026-11-22: «البرنامج يفتح ملء الشاشة دوما»; the bounds above are its restored size
            ResumeLayout(false);
        }

        void Register(string id, string title, string group, Func<Page> make)
        {
            factories[id] = make;
            nav.Add(id, title, group);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (Current == null) Navigate("home");
            RefreshBadges();
            // the keys file's password, once per opening of the centre (docs\TWO-KEYS.md); cancelled = the rest works
            if (SigningKeys.NeedsPassword) BeginInvoke(new Action(() => Unlock()));
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            SigningKeys.Close();   // the decrypted keys never outlive the window
            base.OnFormClosed(e);
        }

        /// <summary>Asks the keys file's password and opens it for this run; the open page and the badges follow. False = cancelled.</summary>
        public bool Unlock()
        {
            if (!SigningKeys.VaultExists) return false;
            if (SigningKeys.Unlocked) return true;
            var s = KeyPrompt.Unlock(this, KeyVault.DefaultPath);
            if (s == null) { RefreshBadges(); return false; }
            SigningKeys.SetSession(s);
            Toast("فُتح ملف المفاتيح (النسخة " + s.Revision + ") لهذه الجلسة.");
            RefreshBadges();
            if (Current != null) Current.Opened(null);
            return true;
        }

        /// <summary>Opens a page (built the first time). <paramref name="arg"/> is handed to the page (a licence to renew, say).</summary>
        public Page Navigate(string id, object arg = null)
        {
            Func<Page> make;
            if (!factories.TryGetValue(id, out make)) return null;
            Page page;
            if (!pages.TryGetValue(id, out page))
            {
                Cursor = Cursors.WaitCursor;
                try
                {
                    page = make();
                    page.Shell = this; page.Id = id;
                    page.Dock = DockStyle.Fill;
                    page.Visible = false;
                    page.Build();
                    host.Controls.Add(page);
                    pages[id] = page;
                }
                finally { Cursor = Cursors.Default; }
            }
            if (Current != null && Current != page) Current.Visible = false;
            Current = page;
            nav.SetActive(id);
            headerTitle.Text = page.Title;
            headerSub.Text = page.Subtitle;
            page.Visible = true;
            page.Opened(arg);
            ShowDiagnostics();
            return page;
        }

        /// <summary>The nav's badges: a section whose key is missing - or whose keys file is not opened yet - says so.</summary>
        public void RefreshBadges()
        {
            nav.SetBadge("licences", SigningKeys.Badge(SigningKeys.Role.Licence));
            bool secret = Keys.Present(Keys.SupportSecret);
            nav.SetBadge("support-code", secret ? null : "يحتاج السر");
            nav.SetBadge("reset", secret ? null : "يحتاج السر");
            // releases, database updates and custom reports: the one release key (docs\TWO-KEYS.md)
            string release = SigningKeys.Badge(SigningKeys.Role.Release);
            nav.SetBadge("reports", release);
            nav.SetBadge("dbpatch", release);
            nav.SetBadge("release", release);
        }

        // ------------------------------------------------------------------ messages
        /// <summary>A short line in the status bar (green good, red bad) for five seconds.</summary>
        public void Toast(string text, bool good = true)
        {
            statusLbl.ForeColor = good ? Theme.Green : Theme.Red;
            statusLbl.Font = Theme.Semi(9.5f);
            statusLbl.Text = text;
            statusTimer.Stop(); statusTimer.Start();
        }

        /// <summary>The product version without the build's source hash ("2.0.0", not "2.0.0+a22e…").</summary>
        public static string Version { get { return Application.ProductVersion.Split('+')[0]; } }

        void ShowDiagnostics()
        {
            statusLbl.ForeColor = Theme.Muted; statusLbl.Font = Theme.Small();
            statusLbl.Text = "الإصدار " + Version + "  ·  الخط: " + Theme.FontName + "  ·  مقياس العرض: " + (int)Math.Round(Theme.Scale * 100) + "%";
        }

        public void Warn(string m)
        {
            MessageBox.Show(this, m, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button1, MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
        }

        public bool Ask(string m)
        {
            return MessageBox.Show(this, m, Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2, MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign) == DialogResult.Yes;
        }

        /// <summary>Copies text; says so in the status line.</summary>
        public void Copy(string text, string said)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            try { Clipboard.SetText(text); Toast(said); }
            catch { Toast("تعذّر النسخ: الحافظة مشغولة، حاول مرة أخرى.", false); }
        }

        /// <summary>Optional: --section=&lt;id&gt; and --page=register (the screenshot script).</summary>
        public void OpenFromArgs(string[] args)
        {
            if (args == null) return;
            string section = null, page = null;
            foreach (var a in args)
            {
                if (a.StartsWith("--section=", StringComparison.OrdinalIgnoreCase)) section = a.Substring(10).Trim();
                else if (a.StartsWith("--page=", StringComparison.OrdinalIgnoreCase)) page = a.Substring(7).Trim();
            }
            if (section == "support-code" || factories.ContainsKey(section ?? ""))
                Shown += (s, e) => Navigate(section, page);
        }
    }

    /// <summary>One section of the centre. <see cref="Build"/> runs once, the first time the section is opened.</summary>
    public abstract class Page : Panel
    {
        public MainForm Shell;
        public string Id;
        public abstract string Title { get; }
        public abstract string Subtitle { get; }
        public abstract void Build();
        /// <summary>Every time the page is opened: refresh what may have changed elsewhere (a key, the register).</summary>
        public virtual void Opened(object arg) { }

        protected Page() { BackColor = Theme.Back; DoubleBuffered = true; }
    }

    /// <summary>The side navigation: group headings and items; the open item green with a bar at its edge; a badge for a missing key.</summary>
    sealed class NavPanel : Panel
    {
        public event Action<string> Navigated;
        readonly List<NavItem> items = new List<NavItem>();
        readonly List<Control> order = new List<Control>();

        public NavPanel()
        {
            BackColor = Theme.CardBack;
            Padding = Theme.Px(10, 14, 10, 14);
            AutoScroll = true;
        }

        public void Add(string id, string title, string group)
        {
            if (group != null)
            {
                var g = new Label { Text = group, Font = Theme.Semi(8.5f), ForeColor = Theme.Muted, AutoSize = false, Height = Theme.Px(34), TextAlign = ContentAlignment.BottomLeft, Padding = Theme.Px(12, 0, 12, 4), UseMnemonic = false };
                order.Add(g); Controls.Add(g);
            }
            var item = new NavItem(id, title);
            item.Click += (s, e) => { if (Navigated != null) Navigated(id); };
            items.Add(item); order.Add(item); Controls.Add(item);
        }

        public void Finish() { PerformLayout(); }

        protected override void OnLayout(LayoutEventArgs e)
        {
            int y = Padding.Top + AutoScrollPosition.Y, w = ClientSize.Width - Padding.Horizontal;
            foreach (var c in order)
            {
                int h = c is NavItem ? Theme.Px(42) : c.Height;
                c.SetBounds(Padding.Left, y, w, h);
                y += h + Theme.Px(2);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            // the hairline between the navigation and the page: the nav's inner edge, its LEFT on screen (only the form's own
            // client area is mirrored; inside this panel x = 0 is the left)
            using (var p = new Pen(Theme.Line)) e.Graphics.DrawLine(p, 0, 0, 0, Height);
        }

        public void SetActive(string id) { foreach (var i in items) i.Active = i.Id == id; }
        public void SetBadge(string id, string badge) { foreach (var i in items) if (i.Id == id) i.Badge = badge; }
    }

    sealed class NavItem : Control
    {
        public readonly string Id;
        bool active, hover;
        string badge;

        public NavItem(string id, string title)
        {
            Id = id; Text = title;
            Font = Theme.Semi(10f);
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            AccessibleName = title; AccessibleRole = AccessibleRole.PageTab;
        }

        public bool Active { get { return active; } set { if (active == value) return; active = value; Invalidate(); } }
        public string Badge { get { return badge; } set { if (badge == value) return; badge = value; Invalidate(); } }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(active ? Theme.GreenLight : hover ? Theme.Back : Theme.CardBack);
            // not mirrored inside the panel: the bar at the RIGHT edge (the window's edge), the title from the right, the badge left
            if (active) using (var b = new SolidBrush(Theme.Green)) g.FillRectangle(b, Width - Theme.Px(4), Theme.Px(6), Theme.Px(4), Height - Theme.Px(12));
            var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.Right | TextFormatFlags.RightToLeft | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;
            int pad = Theme.Px(16);
            var textRect = new Rectangle(pad, 0, Width - pad * 2, Height);
            if (!string.IsNullOrEmpty(badge))
            {
                var bf = Theme.Semi(8f);
                var bs = TextRenderer.MeasureText(badge, bf);
                var br = new Rectangle(pad - Theme.Px(6), (Height - bs.Height - Theme.Px(4)) / 2, bs.Width + Theme.Px(10), bs.Height + Theme.Px(4));
                using (var b = new SolidBrush(Theme.RedLight)) g.FillRectangle(b, br);
                TextRenderer.DrawText(g, badge, bf, br, Theme.Red, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.RightToLeft);
                textRect.X = br.Right + Theme.Px(6); textRect.Width = Width - pad - textRect.X;
            }
            TextRenderer.DrawText(g, Text, Font, textRect, active ? Theme.GreenDark : Theme.Text, flags);
        }
    }
}
