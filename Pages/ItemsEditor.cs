using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows.Forms;

namespace LicenceIssuer
{
    /// <summary>
    /// The lines table of «عروض الأسعار» and «العقود» (one grid for both, owner 2026-11-22: «مش شرط اكون مرسل عرض سعر ممكن
    /// العقد مباشرة»): a cell is edited with one click; «في العرض» / «في العقد» (is the line in the document) and «بدون مقابل» (in it
    /// at no price) are two columns; add, remove, move, the default lines, and the total of the ticked lines.
    /// </summary>
    sealed class ItemsEditor
    {
        public readonly DataGridView Grid;
        readonly Label totalLbl;
        readonly string docWord;       // «العرض» / «العقد»
        readonly Page page;
        List<PriceQuote.Item> items = new List<PriceQuote.Item>();
        bool filling;

        /// <summary>A line was ticked, edited, added, removed or moved.</summary>
        public event Action Changed;

        const int ColSel = 0, ColName = 1, ColDesc = 2, ColCount = 3, ColUnit = 4, ColPrice = 5, ColFree = 6, ColTotal = 7;

        /// <param name="card">the card the note, the grid and the buttons go into</param>
        /// <param name="docWord">«العرض» or «العقد»</param>
        /// <param name="gridHeight">0 = the grid takes the card's height left (a page that does not scroll), else that height (96 DPI)</param>
        public ItemsEditor(Page page, Card card, string docWord, int gridHeight = 0)
        {
            this.page = page; this.docWord = docWord;
            card.Add(Theme.Note("علّم «في " + docWord + "» لكل بند يدخل الملف، و«بدون مقابل» لبند يُقدَّم مجاناً. انقر أي خانة لتعديلها؛ العدد × سعر الوحدة = الإجمالي."));
            var grid = Grid = new DataGridView();
            Theme.StyleGrid(grid);
            grid.ReadOnly = false; grid.SelectionMode = DataGridViewSelectionMode.CellSelect;
            grid.EditMode = DataGridViewEditMode.EditOnEnter;            // one click edits (F2 / typing first was the owner's «صعب جداً»)
            grid.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells; // a few lines: the whole description shows, wrapped
            grid.RowTemplate.MinimumHeight = Theme.Px(34);
            grid.ColumnHeadersHeight = Theme.Px(50);                     // «في العرض» / «بدون مقابل» wrap to two lines: the 38 px head cut them
            grid.ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.True;
            grid.Columns.Add(Check("في " + docWord, 72));
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "البند", Width = Theme.Px(250) });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "الوصف", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, MinimumWidth = Theme.Px(160) });
            grid.Columns.Add(Number("العدد", 64));
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "الوحدة", Width = Theme.Px(100) });
            grid.Columns.Add(Number("سعر الوحدة $", 100));
            grid.Columns.Add(Check("بدون مقابل", 84));
            grid.Columns.Add(Number("الإجمالي $", 92));
            grid.Columns[ColTotal].ReadOnly = true;
            grid.Columns[ColTotal].DefaultCellStyle.Font = Theme.Semi(9.5f);
            grid.Columns[ColName].DefaultCellStyle.WrapMode = DataGridViewTriState.True;
            grid.Columns[ColDesc].DefaultCellStyle.WrapMode = DataGridViewTriState.True;
            grid.Columns[ColDesc].DefaultCellStyle.ForeColor = Theme.Muted;
            foreach (DataGridViewColumn c in grid.Columns) c.SortMode = DataGridViewColumnSortMode.NotSortable;
            grid.CellValueChanged += (s, e) => { if (!filling && e.RowIndex >= 0) RowEdited(e.RowIndex); };
            grid.CurrentCellDirtyStateChanged += (s, e) => { if (grid.CurrentCell is DataGridViewCheckBoxCell) grid.CommitEdit(DataGridViewDataErrorContexts.Commit); };
            grid.DataError += (s, e) => { e.ThrowException = false; };
            if (gridHeight > 0) { grid.Height = Theme.Px(gridHeight); grid.MinimumSize = new System.Drawing.Size(0, Theme.Px(gridHeight)); card.Add(grid); }
            else card.Add(grid, fill: true);

            var gb = card.Add(new HRow { Gap = Theme.Px(8) });
            gb.Add(Theme.Secondary("إضافة بند", (s, e) => AddRow()));
            gb.Add(Theme.Secondary("حذف البند", (s, e) => RemoveRow()));
            gb.Add(Theme.Secondary("أعلى", (s, e) => MoveRow(-1)));
            gb.Add(Theme.Secondary("أسفل", (s, e) => MoveRow(1)));
            gb.Add(Theme.Secondary("البنود الافتراضية", (s, e) => { if (page.Shell.Ask("استبدال البنود بالبنود الافتراضية والأسعار المعتمدة؟")) Items = PriceQuote.DefaultItems(DesktopCopies()); }));
            totalLbl = gb.Add(Theme.Label("", Theme.Bold(12f), Theme.GreenDark), 1);
            totalLbl.TextAlign = System.Drawing.ContentAlignment.MiddleRight;   // RTL label: shows at the far (left) end
            totalLbl.MinimumSize = new System.Drawing.Size(0, Theme.ControlHeight);
        }

        /// <summary>The lines (the editor's own list: edits change these objects). Setting it shows them.</summary>
        public List<PriceQuote.Item> Items
        {
            get { Grid.EndEdit(); return items; }
            set { items = value ?? new List<PriceQuote.Item>(); FillGrid(); Raise(); }
        }

        void Raise() { var h = Changed; if (h != null) h(); }

        static DataGridViewCheckBoxColumn Check(string header, int width)
        {
            var c = new DataGridViewCheckBoxColumn { HeaderText = header, Width = Theme.Px(width) };
            c.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
            c.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleCenter;
            return c;
        }

        static DataGridViewTextBoxColumn Number(string header, int width)
        {
            var c = new DataGridViewTextBoxColumn { HeaderText = header, Width = Theme.Px(width) };
            c.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
            c.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleCenter;
            return c;
        }

        /// <summary>The desktop line's count (the copies), 2 when there is none.</summary>
        int DesktopCopies()
        {
            var d = items.Find(i => i.Key == "desktop");
            return d != null && d.Count > 0 ? d.Count : 2;
        }

        void FillGrid()
        {
            filling = true;
            try
            {
                int keepRow = Grid.CurrentCell != null ? Grid.CurrentCell.RowIndex : -1, keepCol = Grid.CurrentCell != null ? Grid.CurrentCell.ColumnIndex : ColName;
                Grid.Rows.Clear();
                foreach (var i in items)
                {
                    int n = Grid.Rows.Add();
                    Show(n, i);
                }
                if (keepRow >= 0 && keepRow < Grid.Rows.Count) Grid.CurrentCell = Grid.Rows[keepRow].Cells[keepCol];
            }
            finally { filling = false; }
            ShowTotal();
        }

        /// <summary>One line's cells from its item: a line out of the document is greyed, a free line shows «مشمول» as its total.</summary>
        void Show(int row, PriceQuote.Item i)
        {
            var cells = Grid.Rows[row].Cells;
            cells[ColSel].Value = i.Selected;
            cells[ColName].Value = i.Name;
            cells[ColDesc].Value = i.Description;
            cells[ColCount].Value = i.Count > 0 ? i.Count.ToString(CultureInfo.InvariantCulture) : "";
            cells[ColUnit].Value = i.Unit ?? "";
            cells[ColPrice].Value = i.UnitPrice;
            cells[ColFree].Value = i.Included;
            cells[ColTotal].Value = i.Included ? "مشمول" : i.Total;
            var out_ = !i.Selected;
            for (int c = 0; c < cells.Count; c++)
                cells[c].Style.ForeColor = out_ ? Theme.Line : (c == ColPrice && i.Included) || c == ColDesc ? Theme.Muted : (c == ColTotal && i.Included ? Theme.GreenDark : System.Drawing.Color.Empty);
        }

        void RowEdited(int row)
        {
            if (row >= items.Count) return;
            var i = items[row];
            var cells = Grid.Rows[row].Cells;
            i.Selected = IsTicked(cells[ColSel]);
            i.Included = IsTicked(cells[ColFree]);
            i.Name = CellText(cells[ColName]); i.Description = CellText(cells[ColDesc]); i.Unit = CellText(cells[ColUnit]);
            string count = Digits(CellText(cells[ColCount]));
            int n; i.Count = count.Length == 0 ? 0 : int.TryParse(count, out n) ? Math.Max(0, n) : i.Count;
            i.UnitPrice = Digits(CellText(cells[ColPrice]));
            PriceQuote.Recompute(i);
            filling = true;
            try { Show(row, i); }
            finally { filling = false; }
            ShowTotal();
            Raise();
        }

        static bool IsTicked(DataGridViewCell c) { return c.Value is bool && (bool)c.Value; }
        static string CellText(DataGridViewCell c) { return c.Value == null ? "" : c.Value.ToString().Trim(); }

        /// <summary>Arabic-Indic digits typed in a number cell become 0-9; "$" and spaces go.</summary>
        static string Digits(string s)
        {
            var sb = new System.Text.StringBuilder();
            foreach (char ch in s ?? "")
            {
                if (ch >= '٠' && ch <= '٩') sb.Append((char)('0' + ch - '٠'));
                else if (ch >= '۰' && ch <= '۹') sb.Append((char)('0' + ch - '۰'));
                else if (ch == '٫') sb.Append('.');
                else if (ch != '$' && ch != ' ' && ch != ',' && ch != '٬') sb.Append(ch);
            }
            return sb.ToString();
        }

        void ShowTotal()
        {
            int n = items.FindAll(i => i.Selected).Count;
            totalLbl.Text = "الإجمالي: " + PriceQuote.Money(PriceQuote.Sum(items)) + " $  ·  " + n + " من " + items.Count + " في " + docWord;
        }

        void AddRow()
        {
            Grid.EndEdit();
            var i = new PriceQuote.Item { Name = "بند جديد", Count = 1, Unit = "" };
            PriceQuote.Recompute(i);
            items.Add(i);
            FillGrid();
            Raise();
            Grid.CurrentCell = Grid.Rows[Grid.Rows.Count - 1].Cells[ColName];
            Grid.BeginEdit(true);
        }

        void RemoveRow()
        {
            Grid.EndEdit();
            int r = Grid.CurrentCell != null ? Grid.CurrentCell.RowIndex : -1;
            if (r < 0 || r >= items.Count) { page.Shell.Toast("اختر بنداً أولاً.", false); return; }
            if (!page.Shell.Ask("حذف البند «" + items[r].Name + "» من القائمة؟\n(لإخراجه من " + docWord + " فقط يكفي إلغاء «في " + docWord + "».)")) return;
            items.RemoveAt(r); FillGrid(); Raise();
        }

        void MoveRow(int by)
        {
            Grid.EndEdit();
            int r = Grid.CurrentCell != null ? Grid.CurrentCell.RowIndex : -1, to = r + by;
            if (r < 0 || to < 0 || to >= items.Count) return;
            var x = items[r]; items[r] = items[to]; items[to] = x;
            FillGrid(); Raise();
            Grid.CurrentCell = Grid.Rows[to].Cells[ColName];
        }
    }
}
