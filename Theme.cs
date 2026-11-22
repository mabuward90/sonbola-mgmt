using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LicenceIssuer
{
    /// <summary>
    /// Sonbola's look for the admin centre: the green palette and Sonbola Desktop's Cairo font.
    ///
    /// 2026-11-18 (the owner: «ادائه سيء جدا» - the window took ~13 s to appear): one Font object per size and weight, made once
    /// and shared (the old theme made a new Font for every label); sizes in pixels go through <see cref="Px"/> (the screen's
    /// scale, read once) instead of WinForms' auto-scaling of a tree of auto-sized tables.
    ///
    /// THE FONT: the three Cairo faces are embedded, written once to %TEMP%\SonbolaAdminCenter\fonts and registered from the file
    /// twice - AddFontResourceEx (FR_PRIVATE) for GDI (text boxes and every native control ask for the face by name) and
    /// PrivateFontCollection for GDI+ (the Font objects). A face that cannot load gives Segoe UI, never an error.
    /// </summary>
    static class Theme
    {
        public static readonly Color Green = Color.FromArgb(31, 122, 77);
        public static readonly Color GreenDark = Color.FromArgb(28, 69, 54);
        public static readonly Color GreenHover = Color.FromArgb(24, 98, 62);
        public static readonly Color GreenLight = Color.FromArgb(234, 246, 238);
        public static readonly Color GreenSoft = Color.FromArgb(214, 236, 222);
        public static readonly Color Gold = Color.FromArgb(226, 190, 112);
        public static readonly Color Back = Color.FromArgb(244, 246, 243);
        public static readonly Color CardBack = Color.White;
        public static readonly Color Line = Color.FromArgb(222, 227, 221);
        public static readonly Color Text = Color.FromArgb(26, 32, 44);
        public static readonly Color Muted = Color.FromArgb(107, 114, 128);
        public static readonly Color Red = Color.FromArgb(178, 58, 46);
        public static readonly Color RedLight = Color.FromArgb(252, 236, 233);
        public static readonly Color Amber = Color.FromArgb(146, 98, 10);
        public static readonly Color AmberLight = Color.FromArgb(253, 244, 220);
        public static readonly Color Zebra = Color.FromArgb(248, 250, 247);

        // ------------------------------------------------------------------ scale
        static float scale = 0;
        /// <summary>The screen's scale (1 at 100 %, 2.25 at 225 %), read once.</summary>
        public static float Scale
        {
            get
            {
                if (scale <= 0)
                {
                    try { using (var g = Graphics.FromHwnd(IntPtr.Zero)) scale = g.DpiX / 96f; } catch { scale = 1; }
                    if (scale <= 0) scale = 1;
                }
                return scale;
            }
        }
        /// <summary>A length designed at 96 DPI, in this screen's pixels.</summary>
        public static int Px(int v) { return (int)Math.Round(v * Scale); }
        public static Padding Px(int l, int t, int r, int b) { return new Padding(Px(l), Px(t), Px(r), Px(b)); }

        static int controlHeight;
        /// <summary>The height of a one-line text box in the body font; buttons, drop-downs and pickers share it.</summary>
        public static int ControlHeight
        {
            get
            {
                if (controlHeight == 0) using (var t = new TextBox { Font = Body() }) controlHeight = Math.Max(t.PreferredHeight + Px(4), Px(30));
                return controlHeight;
            }
        }

        // ------------------------------------------------------------------ fonts
        static readonly PrivateFontCollection fonts = new PrivateFontCollection();
        static FontFamily regular, semibold;
        static bool loaded;
        static readonly Dictionary<string, Font> cache = new Dictionary<string, Font>();

        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] static extern int AddFontResourceEx(string name, uint fl, IntPtr res);
        const uint FR_PRIVATE = 0x10;

        static void Load()
        {
            if (loaded) return;
            loaded = true;
            try
            {
                string dir = Path.Combine(Path.GetTempPath(), "SonbolaAdminCenter", "fonts");
                Directory.CreateDirectory(dir);
                foreach (string face in new[] { "Regular", "SemiBold", "Bold" })
                {
                    string name = "LicenceIssuer.Fonts.Cairo-" + face + ".ttf";
                    using (var s = typeof(Theme).Assembly.GetManifestResourceStream(name))
                    {
                        if (s == null) continue;
                        string path = Path.Combine(dir, "Cairo-" + face + ".ttf");
                        // the same bytes are not written again (a second copy of the tool may have the file open)
                        if (!File.Exists(path) || new FileInfo(path).Length != s.Length)
                        {
                            var data = new byte[s.Length]; int read = 0;
                            while (read < data.Length) { int n = s.Read(data, read, data.Length - read); if (n <= 0) break; read += n; }
                            try { File.WriteAllBytes(path, data); } catch { }
                        }
                        if (!File.Exists(path)) continue;
                        AddFontResourceEx(path, FR_PRIVATE, IntPtr.Zero);
                        fonts.AddFontFile(path);
                    }
                }
                foreach (var f in fonts.Families)
                {
                    if (f.Name == "Cairo") regular = f;
                    else if (f.Name == "Cairo SemiBold") semibold = f;
                }
            }
            catch { }
        }

        public static string FontName { get { Load(); return regular != null ? "Cairo" : "Segoe UI"; } }

        public static Font Body(float size = 10f) { return Get(size, 0); }
        public static Font Semi(float size = 10f) { return Get(size, 1); }
        public static Font Bold(float size = 10f) { return Get(size, 2); }
        public static Font Title() { return Semi(17f); }
        public static Font Section() { return Bold(11f); }
        public static Font Small() { return Body(9f); }
        public static Font Mono(float size = 10f)
        {
            string key = "mono" + size;
            Font f;
            if (!cache.TryGetValue(key, out f)) cache[key] = f = new Font("Consolas", size);
            return f;
        }

        /// <summary>weight 0 regular, 1 semibold, 2 bold; one shared Font per size and weight.</summary>
        static Font Get(float size, int weight)
        {
            string key = weight + ":" + size;
            Font f;
            if (cache.TryGetValue(key, out f)) return f;
            Load();
            if (weight == 1 && semibold != null) f = new Font(semibold, size, FontStyle.Regular);
            else if (regular != null) f = new Font(regular, size, weight == 0 ? FontStyle.Regular : FontStyle.Bold);
            else f = new Font("Segoe UI", size, weight == 0 ? FontStyle.Regular : FontStyle.Bold);
            cache[key] = f;
            return f;
        }

        // ------------------------------------------------------------------ controls
        /// <summary>The filled green button: the page's main action.</summary>
        public static Button Primary(string text, EventHandler click = null)
        {
            var b = Base(text, Bold(10f), click);
            b.BackColor = Green; b.ForeColor = Color.White;
            b.FlatAppearance.BorderSize = 0; b.FlatAppearance.MouseOverBackColor = GreenHover; b.FlatAppearance.MouseDownBackColor = GreenDark;
            return b;
        }
        /// <summary>The outlined button: every other action.</summary>
        public static Button Secondary(string text, EventHandler click = null)
        {
            var b = Base(text, Semi(9.5f), click);
            b.BackColor = CardBack; b.ForeColor = GreenDark;
            b.FlatAppearance.BorderSize = 1; b.FlatAppearance.BorderColor = Line; b.FlatAppearance.MouseOverBackColor = GreenLight; b.FlatAppearance.MouseDownBackColor = GreenSoft;
            return b;
        }
        static Button Base(string text, Font font, EventHandler click)
        {
            var b = new Button
            {
                Text = text, Font = font, FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand, UseVisualStyleBackColor = false,
                TextAlign = ContentAlignment.MiddleCenter, Height = ControlHeight, Margin = Padding.Empty,
            };
            b.Width = TextRenderer.MeasureText(text, font).Width + Px(32);
            if (click != null) b.Click += click;
            return b;
        }

        /// <summary>One option of a segmented choice: a radio button drawn as a flat tab, green when chosen.</summary>
        public static RadioButton Segment(string text)
        {
            var r = new RadioButton
            {
                Text = text, Appearance = Appearance.Button, FlatStyle = FlatStyle.Flat, Font = Semi(9.5f), TextAlign = ContentAlignment.MiddleCenter,
                Cursor = Cursors.Hand, UseVisualStyleBackColor = false, Height = ControlHeight, Margin = Padding.Empty, AutoCheck = true,
            };
            r.Width = TextRenderer.MeasureText(text, r.Font).Width + Px(32);
            r.FlatAppearance.BorderColor = Line; r.FlatAppearance.BorderSize = 1;
            r.FlatAppearance.CheckedBackColor = Green;
            Action paint = () => { r.BackColor = r.Checked ? Green : CardBack; r.ForeColor = r.Checked ? Color.White : Text; r.FlatAppearance.MouseOverBackColor = r.Checked ? Green : GreenLight; };
            r.CheckedChanged += (s, e) => paint();
            paint();
            return r;
        }

        public static TextBox Input(string cue = null, bool ltr = false)
        {
            var t = new TextBox { Font = Body(), BorderStyle = BorderStyle.FixedSingle, BackColor = CardBack, ForeColor = Text };
            if (ltr) t.RightToLeft = RightToLeft.No;
            if (cue != null) Cue(t, cue);
            return t;
        }

        public static Label Label(string text, Font font = null, Color? color = null)
        {
            return new Label { Text = text, Font = font ?? Body(), ForeColor = color ?? Text, AutoSize = false, BackColor = Color.Transparent, UseMnemonic = false };
        }
        public static Label Note(string text) { return Label(text, Small(), Muted); }

        /// <summary>A small coloured status chip.</summary>
        public static Label Chip(string text = "")
        {
            return new Label { Text = text, Font = Semi(9f), AutoSize = false, TextAlign = ContentAlignment.MiddleCenter, Height = Px(26), UseMnemonic = false };
        }
        public static void SetChip(Label l, int tone, string text)
        {
            // tone: 1 good, 0 neutral, -1 bad, 2 warning
            l.Text = text;
            l.ForeColor = tone == 1 ? Green : tone == -1 ? Red : tone == 2 ? Amber : Muted;
            l.BackColor = tone == 1 ? GreenLight : tone == -1 ? RedLight : tone == 2 ? AmberLight : Back;
            l.Width = string.IsNullOrEmpty(text) ? 0 : TextRenderer.MeasureText(text, l.Font).Width + Px(20);
            if (l.Parent != null) Ui.Relayout(l.Parent);
        }

        /// <summary>The grey hint inside an empty text box (Windows' cue banner).</summary>
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, string l);
        public static void Cue(TextBox t, string text)
        {
            EventHandler set = (s, e) => { try { SendMessage(t.Handle, 0x1501, (IntPtr)1, text); } catch { } };
            if (t.IsHandleCreated) set(t, EventArgs.Empty); else t.HandleCreated += set;
        }

        public static void StyleGrid(DataGridView g)
        {
            g.ReadOnly = true; g.AllowUserToAddRows = false; g.AllowUserToDeleteRows = false; g.AllowUserToResizeRows = false;
            g.RowHeadersVisible = false; g.SelectionMode = DataGridViewSelectionMode.FullRowSelect; g.MultiSelect = false;
            g.BackgroundColor = CardBack; g.BorderStyle = BorderStyle.None; g.GridColor = Line;
            g.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal; g.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
            g.RightToLeft = RightToLeft.Yes; g.Font = Body(9.5f);
            // fixed sizes: measuring every cell of every row was the register's slowness
            g.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
            g.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.None;
            g.RowTemplate.Height = Px(34);
            g.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            g.ColumnHeadersHeight = Px(38);
            g.EnableHeadersVisualStyles = false;
            var head = g.ColumnHeadersDefaultCellStyle;
            head.BackColor = GreenLight; head.ForeColor = GreenDark; head.Font = Bold(9.5f); head.Padding = Px(6, 0, 6, 0);
            head.SelectionBackColor = GreenLight; head.SelectionForeColor = GreenDark; head.Alignment = DataGridViewContentAlignment.MiddleRight;
            var cell = g.DefaultCellStyle;
            cell.Padding = Px(6, 0, 6, 0); cell.ForeColor = Text; cell.BackColor = CardBack;
            cell.SelectionBackColor = GreenSoft; cell.SelectionForeColor = Text;
            g.AlternatingRowsDefaultCellStyle.BackColor = Zebra;
            typeof(Control).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).SetValue(g, true, null);
        }

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr h, string app, string id);

        /// <summary>A drop-down list drawn as a flat bordered field with a chevron (the native one loses its border at 225 %).</summary>
        public sealed class DropDown : ComboBox
        {
            public DropDown()
            {
                DrawMode = DrawMode.OwnerDrawFixed;
                DropDownStyle = ComboBoxStyle.DropDownList;
                FlatStyle = FlatStyle.Flat;
                IntegralHeight = false;
                BackColor = CardBack;
                ForeColor = Theme.Text;
                Font = Body();
                ItemHeight = Math.Max(Px(20), ControlHeight - Px(6));
            }

            protected override void OnHandleCreated(EventArgs e)
            {
                base.OnHandleCreated(e);
                try { SetWindowTheme(Handle, "", ""); } catch { }
            }

            protected override void OnDrawItem(DrawItemEventArgs e)
            {
                if (e.Index < 0) return;
                bool sel = (e.State & DrawItemState.Selected) != 0;
                bool edit = (e.State & DrawItemState.ComboBoxEdit) != 0;
                using (var b = new SolidBrush(sel && !edit ? GreenLight : CardBack)) e.Graphics.FillRectangle(b, e.Bounds);
                var bounds = e.Bounds;
                if (edit) { int arrow = Math.Max(Px(18), Height - Px(4)); if (RightToLeft == RightToLeft.Yes) { bounds.X += arrow; bounds.Width -= arrow; } else bounds.Width -= arrow; }
                bounds.Inflate(-Px(8), 0);
                var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding
                    | (RightToLeft == RightToLeft.Yes ? TextFormatFlags.Right | TextFormatFlags.RightToLeft : TextFormatFlags.Left);
                TextRenderer.DrawText(e.Graphics, Items[e.Index].ToString(), Font, bounds, sel && !edit ? GreenDark : Theme.Text, flags);
            }

            protected override void WndProc(ref Message m)
            {
                base.WndProc(ref m);
                if (m.Msg != 0x000F) return;   // WM_PAINT only
                using (var g = Graphics.FromHwnd(Handle))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    var r = ClientRectangle;
                    int arrow = Math.Max(Px(18), r.Height - 2);
                    bool rtl = RightToLeft == RightToLeft.Yes;
                    var ar = new Rectangle(rtl ? 1 : r.Width - arrow - 1, 1, arrow, r.Height - 2);
                    using (var b = new SolidBrush(BackColor)) g.FillRectangle(b, ar);
                    int cx = ar.X + ar.Width / 2, cy = ar.Y + ar.Height / 2, w = Math.Max(4, Math.Min(ar.Width, ar.Height) / 5);
                    using (var p = new Pen(Muted, 1.75f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                        g.DrawLines(p, new[] { new Point(cx - w, cy - w / 2), new Point(cx, cy + w / 2), new Point(cx + w, cy - w / 2) });
                    using (var p = new Pen(Line)) g.DrawRectangle(p, 0, 0, r.Width - 1, r.Height - 1);
                }
            }
        }
    }
}
