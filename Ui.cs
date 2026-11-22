using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace LicenceIssuer
{
    /// <summary>
    /// The centre's layout: two small panels that place their children themselves in ONE pass (a column and a row), plus a card,
    /// a field and a scrolling page built from them.
    ///
    /// WHY (2026-11-18): the first version built every field, card and row as an auto-sized TableLayoutPanel inside another, so
    /// one resize re-measured the whole tree several times over, and at the owner's 225 % the window took ~13 s to appear.
    /// Here a parent asks each child its height for a given width (<see cref="Ui.Height"/>) and sets its bounds; nothing is
    /// auto-sized. Widths and gaps are designed at 96 DPI and pass through Theme.Px.
    ///
    /// RIGHT TO LEFT: the form is RightToLeftLayout, but Windows mirrors only the form's own client area (the navigation docked
    /// Left shows on the right); inside a panel x = 0 is still the LEFT edge (seen on the owner's screen, 2026-11-18). So a row
    /// in a right-to-left panel places its first child at the RIGHT itself (<see cref="HRow"/>): the Arabic reading order.
    /// </summary>
    static class Ui
    {
        /// <summary>A control's height at a given width.</summary>
        public static int Height(Control c, int width)
        {
            var box = c as IBox;
            if (box != null) return box.MeasureHeight(width);
            var l = c as Label;
            if (l != null)
            {
                if (l.Text.Length == 0) return l.Height > 0 && l.BackColor != Color.Transparent ? l.Height : 0;
                var flags = TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix;
                int h = TextRenderer.MeasureText(l.Text, l.Font, new Size(Math.Max(1, width - l.Padding.Horizontal), int.MaxValue), flags).Height + l.Padding.Vertical;
                return Math.Max(h, l.MinimumSize.Height);
            }
            var t = c as TextBox;
            if (t != null && !t.Multiline) return Theme.ControlHeight;
            if (c is ButtonBase && !(c is CheckBox && ((CheckBox)c).Appearance == Appearance.Normal)) return Theme.ControlHeight;
            return c.Height;
        }

        /// <summary>A control's natural width (for a row's auto cell).</summary>
        public static int Width(Control c)
        {
            var box = c as IBox;
            if (box != null) return box.MeasureWidth();
            var l = c as Label;
            if (l != null) return l.Text.Length == 0 ? l.Width : TextRenderer.MeasureText(l.Text, l.Font, Size.Empty, TextFormatFlags.NoPrefix).Width + l.Padding.Horizontal + 2;
            return c.Width;
        }

        static readonly System.Reflection.MethodInfo getState = typeof(Control).GetMethod("GetState", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        static readonly object[] visibleBit = { 2 /* STATE_VISIBLE */ };
        /// <summary>Whether the control was told to show. A control whose window is not on screen yet reports Visible = false
        /// although it will show; its own flag is what the layout must follow.</summary>
        public static bool Shown(Control c) { return (bool)getState.Invoke(c, visibleBit); }

        /// <summary>
        /// Sets a child's bounds; a box whose size did not change is laid out all the same - its own content may have (a label's
        /// text filled in after the first layout kept the height 0 it had while empty).
        /// </summary>
        public static void Place(Control c, int x, int y, int w, int h)
        {
            var before = c.Size;
            c.SetBounds(x, y, w, h);
            if (c is IBox && c.Size == before) c.PerformLayout();
        }

        /// <summary>
        /// A label's height follows its text: one filled after the first layout (a count, a note) had the height 0 it was given
        /// while empty, so a change of its text lays its boxes out again when the number of lines may differ.
        /// </summary>
        public static void WatchText(Control c)
        {
            var l = c as Label;
            if (l == null) return;
            string was = l.Text;
            l.TextChanged += (s, e) =>
            {
                bool before = was.Length == 0, now = l.Text.Length == 0;
                bool lines = was.Contains("\n") || l.Text.Contains("\n") || Math.Abs(was.Length - l.Text.Length) > 20;
                was = l.Text;
                if ((before != now || lines) && l.Parent != null && l.IsHandleCreated) Relayout(l.Parent);
            };
        }

        /// <summary>A control's size may have changed (a text, a hidden block): lay out the boxes above it again.</summary>
        public static void Relayout(Control c)
        {
            for (var p = c; p != null; p = p.Parent)
            {
                var v = p as VStack;
                if (v != null) { v.Relayout(); return; }
                p.PerformLayout();
            }
        }
    }

    interface IBox
    {
        int MeasureHeight(int width);
        int MeasureWidth();
    }

    /// <summary>Children top to bottom, each the full width; a child added with grow takes the height left.</summary>
    class VStack : Panel, IBox
    {
        readonly List<Control> items = new List<Control>();
        readonly HashSet<Control> grow = new HashSet<Control>();
        readonly Dictionary<Control, int> gapAfter = new Dictionary<Control, int>();
        public int Gap = Theme.Px(12);

        public VStack() { Margin = Padding.Empty; Padding = Padding.Empty; BackColor = Color.Transparent; DoubleBuffered = true; }

        public T Add<T>(T c, bool fill = false, int gap = -1) where T : Control
        {
            items.Add(c);
            if (fill) grow.Add(c);
            if (gap >= 0) gapAfter[c] = Theme.Px(gap);
            Controls.Add(c);
            // only the child's OWN show / hide moves the others (a parent page shown or hidden fires this for every child too)
            bool was = Ui.Shown(c);
            c.VisibleChanged += (s, e) => { bool now = Ui.Shown(c); if (now == was) return; was = now; if (Parent != null) Relayout(); };
            Ui.WatchText(c);
            return c;
        }

        /// <summary>Removes (and disposes) every child: a list rebuilt each time its page is opened.</summary>
        public void Clear()
        {
            foreach (var c in items.ToArray()) { Controls.Remove(c); c.Dispose(); }
            items.Clear(); grow.Clear(); gapAfter.Clear();
        }

        /// <summary>Lays this out again and every box above it (a child's height changed).</summary>
        public void Relayout()
        {
            Control c = this;
            while (c != null) { c.PerformLayout(); if (c is ScrollPage) { ((ScrollPage)c).FitContent(); break; } c = c.Parent; }
        }

        static void Place(Control c, int x, int y, int w, int h) { Ui.Place(c, x, y, w, h); }

        int GapOf(Control c) { int g; return gapAfter.TryGetValue(c, out g) ? g : Gap; }

        public int MeasureHeight(int width) { return Measure(width); }
        public int MeasureWidth()
        {
            int w = 0;
            foreach (var c in items) if (Ui.Shown(c)) w = Math.Max(w, Ui.Width(c));
            return w + Padding.Horizontal;
        }

        static bool VisibleFlag(Control c) { return Ui.Shown(c); }

        protected override void OnLayout(LayoutEventArgs e)
        {
            int inner = ClientSize.Width - Padding.Horizontal, x = Padding.Left, y = Padding.Top;
            var shown = new List<Control>();
            foreach (var c in items) if (VisibleFlag(c)) shown.Add(c);
            var heights = new int[shown.Count]; int fixedTotal = 0, growCount = 0;
            for (int i = 0; i < shown.Count; i++)
            {
                if (grow.Contains(shown[i])) { growCount++; continue; }
                heights[i] = Ui.Height(shown[i], inner); fixedTotal += heights[i];
            }
            for (int i = 0; i < shown.Count - 1; i++) fixedTotal += GapOf(shown[i]);
            int left = Math.Max(0, ClientSize.Height - Padding.Vertical - fixedTotal);
            for (int i = 0; i < shown.Count; i++)
            {
                var c = shown[i];
                int h = grow.Contains(c) ? Math.Max(c.MinimumSize.Height, left / Math.Max(1, growCount)) : heights[i];
                Place(c, x, y, inner, h);
                y += h + GapOf(c);
            }
        }

        // MeasureHeight with per-child gaps
        public int Measure(int width)
        {
            int inner = width - Padding.Horizontal, h = Padding.Vertical; Control prev = null;
            foreach (var c in items)
            {
                if (!VisibleFlag(c)) continue;
                if (prev != null) h += GapOf(prev);
                h += grow.Contains(c) ? Math.Max(c.MinimumSize.Height, Theme.Px(120)) : Ui.Height(c, inner);
                prev = c;
            }
            return h;
        }
    }

    /// <summary>Children side by side: a weight shares the width left, 0 = the child's natural width, a negative = that many px (96 DPI).</summary>
    class HRow : Panel, IBox
    {
        readonly List<Control> items = new List<Control>();
        readonly List<float> weights = new List<float>();
        public int Gap = Theme.Px(12);
        /// <summary>Children of a row are as tall as the tallest (cards side by side) when true; else each its own height, top-aligned.</summary>
        public bool Stretch;

        public HRow() { Margin = Padding.Empty; Padding = Padding.Empty; BackColor = Color.Transparent; }

        public T Add<T>(T c, float weight = 0) where T : Control
        {
            items.Add(c); weights.Add(weight); Controls.Add(c);
            bool was = Ui.Shown(c);
            c.VisibleChanged += (s, e) => { bool now = Ui.Shown(c); if (now == was) return; was = now; Ui.Relayout(this); };
            Ui.WatchText(c);
            return c;
        }

        static bool Shown(Control c) { return Ui.Shown(c); }

        int[] Widths(int width)
        {
            var w = new int[items.Count]; float total = 0; int used = 0, n = 0;
            for (int i = 0; i < items.Count; i++)
            {
                if (!Shown(items[i])) continue;
                n++;
                if (weights[i] > 0) total += weights[i];
                else if (weights[i] < 0) { w[i] = Theme.Px((int)-weights[i]); used += w[i]; }
                else { w[i] = Ui.Width(items[i]); used += w[i]; }
            }
            int left = Math.Max(0, width - Padding.Horizontal - used - Gap * Math.Max(0, n - 1));
            for (int i = 0; i < items.Count; i++) if (Shown(items[i]) && weights[i] > 0) w[i] = (int)(left * weights[i] / total);
            return w;
        }

        public int MeasureHeight(int width)
        {
            var w = Widths(width); int h = 0;
            for (int i = 0; i < items.Count; i++) if (Shown(items[i])) h = Math.Max(h, Ui.Height(items[i], w[i]));
            return h + Padding.Vertical;
        }
        public int MeasureWidth()
        {
            int w = 0, n = 0;
            for (int i = 0; i < items.Count; i++) if (Shown(items[i])) { w += weights[i] < 0 ? Theme.Px((int)-weights[i]) : Ui.Width(items[i]); n++; }
            return w + Gap * Math.Max(0, n - 1) + Padding.Horizontal;
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            var w = Widths(ClientSize.Width);
            int x = Padding.Left, rowH = ClientSize.Height - Padding.Vertical;
            for (int i = 0; i < items.Count; i++)
            {
                var c = items[i];
                if (!Shown(c)) continue;
                int h = Stretch ? rowH : Math.Min(rowH, Ui.Height(c, w[i]));
                // right to left: the first child at the right edge (the padding is the same on both sides in practice)
                int left = RightToLeft == RightToLeft.Yes ? ClientSize.Width - x - w[i] : x;
                Ui.Place(c, left, Padding.Top, w[i], h);
                x += w[i] + Gap;
            }
        }
    }

    /// <summary>A white card with a hairline border and an optional title (and a chip at the title's end).</summary>
    class Card : VStack
    {
        public readonly Label TitleLabel;
        readonly Color border;

        public Card(string title = null, Control chip = null, Color? back = null, Color? border = null)
        {
            BackColor = back ?? Theme.CardBack;
            this.border = border ?? Theme.Line;
            Padding = Theme.Px(18, 14, 18, 16);
            Gap = Theme.Px(10);
            ResizeRedraw = true;
            if (title != null || chip != null)
            {
                var head = new HRow();
                TitleLabel = Theme.Label(title ?? "", Theme.Section(), Theme.GreenDark);
                head.Add(TitleLabel, 1);
                if (chip != null) head.Add(chip, 0);
                Add(head, gap: 8);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var p = new Pen(border)) e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
        }
    }

    /// <summary>A label above its input (and a grey hint under it).</summary>
    class Field : VStack
    {
        public Field(string label, Control input, string hint = null)
        {
            Gap = Theme.Px(4);
            Add(Theme.Label(label, Theme.Semi(9.5f)));
            Add(input);
            if (hint != null) Add(Theme.Note(hint));
        }
    }

    /// <summary>A page that scrolls: one column of content, as wide as the page, as tall as it needs.</summary>
    class ScrollPage : Panel
    {
        public readonly VStack Content = new VStack();

        public ScrollPage()
        {
            AutoScroll = true;
            BackColor = Theme.Back;
            Content.Padding = Theme.Px(24, 20, 24, 24);
            Content.Gap = Theme.Px(14);
            Controls.Add(Content);
        }

        bool fitting;
        public void FitContent()
        {
            if (fitting) return;
            fitting = true;
            try
            {
                int w = ClientSize.Width;
                int h = Content.Measure(w);
                if (h > ClientSize.Height)
                {
                    w = ClientSize.Width - (VerticalScroll.Visible ? 0 : SystemInformation.VerticalScrollBarWidth);
                    h = Content.Measure(w);
                }
                Content.SetBounds(AutoScrollPosition.X, AutoScrollPosition.Y, Math.Max(100, w), Math.Max(h, ClientSize.Height));
                Content.PerformLayout();
            }
            finally { fitting = false; }
        }

        protected override void OnLayout(LayoutEventArgs e) { base.OnLayout(e); FitContent(); }
    }

    /// <summary>A coloured strip with a sentence (a missing key, a warning) and an optional button.</summary>
    class Banner : HRow
    {
        public readonly Label Message;
        public Banner(string text, int tone = -1, Button action = null)
        {
            BackColor = tone == -1 ? Theme.RedLight : tone == 2 ? Theme.AmberLight : Theme.GreenLight;
            Padding = Theme.Px(16, 10, 16, 10);
            Message = Theme.Label(text, Theme.Semi(9.5f), tone == -1 ? Theme.Red : tone == 2 ? Theme.Amber : Theme.GreenDark);
            Add(Message, 1);
            if (action != null) Add(action, 0);
        }
    }
}
