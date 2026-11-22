using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace LicenceIssuer
{
    /// <summary>
    /// «العقود» (owner, 2026-11-22: «صفحة جديدة لانشاء العقد من هنا للشركات»): a company's subscription and services contract,
    /// built by price-quote\build-contract.py. Its lines are typed in the page's own table (the owner, same day: «مش شرط اكون
    /// مرسل عرض سعر ممكن العقد مباشرة») or taken from a saved price quote and edited there. Sonbola's own details (the first
    /// party) are typed once and kept in the settings. A field left empty is not in the contract (owner: «اذا الحقل فارغ ما
    /// تضيفه في العقد ما تخليه اجباري»): only the contract's number and the two names are needed.
    /// </summary>
    sealed class ContractsPage : Page
    {
        public override string Title { get { return "العقود"; } }
        public override string Subtitle { get { return "عقد اشتراك وخدمات للشركات (Word): بنوده تُكتب هنا مباشرة أو تؤخذ من عرض سعر محفوظ."; } }

        ScrollPage view;
        Theme.DropDown quotesCmb;
        Label quoteNote;
        TextBox numberTxt, courtTxt, paymentTxt, specialTxt;
        DateTimePicker datePick, startPick;
        Label endLbl;
        readonly Dictionary<string, TextBox> first = new Dictionary<string, TextBox>(), second = new Dictionary<string, TextBox>();
        Button buildBtn;
        ItemsEditor lines;
        Contract.Doc doc = new Contract.Doc();
        bool filling;

        /// <summary>The first entry of the quotes list: the contract's lines are typed in its own table.</summary>
        const string NoQuote = "— بدون عرض سعر (بنود العقد تُكتب في الجدول) —";

        static readonly string[][] PartyRows =
        {
            new[] { "name" }, new[] { "reg", "tax" }, new[] { "address" }, new[] { "rep", "title" }, new[] { "phone", "email" },
        };
        static readonly Dictionary<string, string> PartyLabels = new Dictionary<string, string>
        {
            { "name", "الاسم الرسمي للمنشأة" }, { "reg", "رقم السجل التجاري" }, { "tax", "الرقم الضريبي" }, { "address", "العنوان" },
            { "rep", "يمثّلها في التوقيع" }, { "title", "بصفته" }, { "phone", "الهاتف" }, { "email", "البريد الإلكتروني" },
        };
        static readonly HashSet<string> LtrKeys = new HashSet<string> { "reg", "tax", "phone", "email" };

        public override void Build()
        {
            view = new ScrollPage { Dock = DockStyle.Fill };
            var c = view.Content;

            var src = c.Add(new Card("عرض السعر (اختياري)"));
            quotesCmb = new Theme.DropDown();
            quotesCmb.SelectedIndexChanged += (s, e) => { if (!filling) TakeQuote(quotesCmb.SelectedItem as Contract.SavedQuote); };
            var sr = src.Add(new HRow { Gap = Theme.Px(8) });
            sr.Add(new Field("خذ البنود من عرض سعر (الأحدث أولاً)", quotesCmb), 1);
            var sb = new HRow { Gap = Theme.Px(6), Padding = new Padding(0, Theme.Px(27), 0, 0) };
            sb.Add(Theme.Secondary("تحديث القائمة", (s, e) => FillQuotes(null)));
            sb.Add(Theme.Secondary("فتح من ملف…", (s, e) => OpenQuote()));
            sr.Add(sb, 0);
            quoteNote = src.Add(Theme.Note(""));

            var main = c.Add(new Card("العقد"));
            numberTxt = Theme.Input("CON-2026-101", true);
            datePick = Picker(DateTime.Today); startPick = Picker(DateTime.Today);
            startPick.ValueChanged += (s, e) => ShowEnd();
            endLbl = Theme.Label("", Theme.Semi(10f), Theme.GreenDark);
            endLbl.MinimumSize = new System.Drawing.Size(0, Theme.ControlHeight);
            endLbl.TextAlign = System.Drawing.ContentAlignment.MiddleRight;
            var mr = main.Add(new HRow { Gap = Theme.Px(12) });
            mr.Add(new Field("رقم العقد", numberTxt), 25);
            mr.Add(new Field("تاريخ التحرير", datePick), 25);
            mr.Add(new Field("يبدأ الاشتراك في", startPick), 25);
            mr.Add(new Field("ينتهي في (سنة)", endLbl), 25);
            courtTxt = Theme.Input("فارغ = المحاكم المختصة في مقر الطرف الأول");
            main.Add(new Field("الجهة المختصة بالنزاع", courtTxt, "مثل: محاكم مدينة الرياض. تظهر في بند «حل النزاعات»."));

            var linesCard = c.Add(new Card("بنود العقد"));
            lines = new ItemsEditor(this, linesCard, "العقد", 300);
            lines.Changed += () => { if (!filling) ShowQuoteNote(); };

            var parties = c.Add(new HRow { Stretch = true, Gap = Theme.Px(14) });
            PartyCard(parties.Add(new Card("الطرف الأول (سنبلة)"), 1), first, "يُحفظ بعد البناء فلا يُكتب مرة أخرى.");
            PartyCard(parties.Add(new Card("الطرف الثاني (العميل)"), 1), second, "الاسم وحده مطلوب؛ الحقل الفارغ لا يظهر في العقد.");

            var terms = c.Add(new Card("السداد والشروط الخاصة"));
            paymentTxt = Multi(Theme.Px(64));
            specialTxt = Multi(Theme.Px(84));
            terms.Add(new Field("طريقة السداد", paymentTxt, "كل سطر فقرة في بند «طريقة السداد». فارغ = لا يظهر البند."));
            terms.Add(new Field("شروط خاصة (اختياري)", specialTxt, "كل سطر شرط في بند «شروط خاصة». فارغ = لا يظهر البند."));

            var actions = c.Add(new HRow { Gap = Theme.Px(10) });
            buildBtn = actions.Add(Theme.Primary("بناء العقد (Word)", async (s, e) => await BuildContract()));
            buildBtn.Width += Theme.Px(24);
            actions.Add(Theme.Secondary("عقد جديد", (s, e) => New()));
            actions.Add(Theme.Secondary("فتح عقد سابق…", (s, e) => OpenSaved()));
            actions.Add(Theme.Secondary("فتح مجلد العقود", (s, e) => { Directory.CreateDirectory(Settings.ContractsFolder); RepoTools.OpenFile(Settings.ContractsFolder); }));
            c.Add(Theme.Note("نص العقد صيغة تجارية عامة (البنود في price-quote\\build-contract.py): راجِعه مع مختص قانوني قبل أول استعمال."));

            Controls.Add(view);
            New();
        }

        void PartyCard(Card card, Dictionary<string, TextBox> boxes, string note)
        {
            foreach (var keys in PartyRows)
            {
                var r = card.Add(new HRow { Gap = Theme.Px(10) });
                foreach (var k in keys)
                {
                    var t = Theme.Input(null, LtrKeys.Contains(k));
                    boxes[k] = t;
                    r.Add(new Field(PartyLabels[k], t), 1);
                }
            }
            card.Add(Theme.Note(note));
        }

        static TextBox Multi(int height)
        {
            var t = Theme.Input();
            t.Multiline = true; t.ScrollBars = ScrollBars.Vertical; t.AcceptsReturn = true; t.Height = height;
            return t;
        }

        static DateTimePicker Picker(DateTime value)
        {
            return new DateTimePicker { Format = DateTimePickerFormat.Custom, CustomFormat = "yyyy-MM-dd", RightToLeft = RightToLeft.No, Font = Theme.Body(), CalendarFont = Theme.Body(), Value = value };
        }

        public override void Opened(object arg)
        {
            // a quote built since the page was last open appears at once
            FillQuotes(quotesCmb.SelectedItem as Contract.SavedQuote);
        }

        void ShowEnd() { endLbl.Text = PriceQuote.DateText(Contract.EndOf(startPick.Value)); }

        void New()
        {
            doc = new Contract.Doc { First = Contract.Company() };
            numberTxt.Text = Contract.NextNumber(Settings.ContractsFolder, DateTime.Today);
            datePick.Value = DateTime.Today; startPick.Value = DateTime.Today; ShowEnd();
            courtTxt.Text = ""; paymentTxt.Text = Contract.DefaultPayment; specialTxt.Text = "";
            ShowParty(first, doc.First); ShowParty(second, doc.Second);
            filling = true;
            try { lines.Items = PriceQuote.DefaultItems(2); }
            finally { filling = false; }
            FillQuotes(null);
        }

        /// <summary>The saved quotes, newest first; keeps the one chosen (by its file) when it is still there.</summary>
        void FillQuotes(Contract.SavedQuote keep)
        {
            filling = true;
            try
            {
                quotesCmb.Items.Clear();
                quotesCmb.Items.Add(NoQuote);
                foreach (var q in Contract.SavedQuotes(Settings.QuotesFolder)) quotesCmb.Items.Add(q);
                quotesCmb.SelectedIndex = 0;
                if (keep != null)
                    for (int i = 0; i < quotesCmb.Items.Count; i++)
                        if (quotesCmb.Items[i] is Contract.SavedQuote && string.Equals(((Contract.SavedQuote)quotesCmb.Items[i]).Path, keep.Path, StringComparison.OrdinalIgnoreCase)) { quotesCmb.SelectedIndex = i; break; }
            }
            finally { filling = false; }
            ShowQuoteNote();
        }

        /// <summary>A quote chosen: its lines in the offer, its total and its client (the client's other details are kept when it is the same client).</summary>
        void TakeQuote(Contract.SavedQuote s)
        {
            if (s == null) { doc.QuoteNumber = ""; doc.QuoteDate = ""; ShowQuoteNote(); return; }   // «بدون عرض سعر»: the table's lines stay
            var d = Contract.FromQuote(s.Quote);
            doc.QuoteNumber = d.QuoteNumber; doc.QuoteDate = d.QuoteDate;
            filling = true;
            try { lines.Items = d.Items; }
            finally { filling = false; }
            if (second["name"].Text.Trim() != d.Second.Name.Trim()) { ShowParty(second, new Contract.Party()); second["name"].Text = d.Second.Name; }
            ShowQuoteNote();
        }

        void ShowQuoteNote()
        {
            var items = lines.Items;
            int n = items.Count(i => i.Selected);
            string value = "قيمة العقد " + PriceQuote.Money(PriceQuote.Sum(items)) + " $ (" + n + " بنود)";
            quoteNote.Text = string.IsNullOrWhiteSpace(doc.QuoteNumber)
                ? "عقد مباشر: اكتب بنوده في جدول «بنود العقد» أدناه، أو اختر عرض سعر لتؤخذ بنوده منه.  ·  " + value
                : "البنود مأخوذة من العرض " + doc.QuoteNumber + " (تُعدَّل في الجدول أدناه).  ·  " + value;
            Ui.Relayout(quoteNote.Parent);
        }

        void OpenQuote()
        {
            using (var d = new OpenFileDialog { Filter = "عرض سعر محفوظ (*.json)|*.json", InitialDirectory = Directory.Exists(Settings.QuotesFolder) ? Settings.QuotesFolder : "" })
            {
                if (d.ShowDialog(FindForm()) != DialogResult.OK) return;
                try
                {
                    var s = new Contract.SavedQuote { Path = d.FileName, Quote = PriceQuote.Load(d.FileName), When = File.GetLastWriteTime(d.FileName) };
                    if (s.Quote.Items.Count == 0) { Shell.Warn("هذا الملف ليس عرض سعر فيه بنود."); return; }
                    filling = true;
                    try { if (!quotesCmb.Items.OfType<Contract.SavedQuote>().Any(x => string.Equals(x.Path, s.Path, StringComparison.OrdinalIgnoreCase))) quotesCmb.Items.Insert(1, s); }
                    finally { filling = false; }
                    filling = true;
                    try { quotesCmb.SelectedItem = quotesCmb.Items.OfType<Contract.SavedQuote>().First(x => string.Equals(x.Path, s.Path, StringComparison.OrdinalIgnoreCase)); }
                    finally { filling = false; }
                    TakeQuote(s);
                }
                catch (Exception ex) { Shell.Warn("تعذّر فتح العرض: " + ex.Message); }
            }
        }

        static void ShowParty(Dictionary<string, TextBox> boxes, Contract.Party p)
        {
            foreach (var k in Contract.Party.Keys) boxes[k].Text = p.Get(k);
        }

        static Contract.Party ReadParty(Dictionary<string, TextBox> boxes)
        {
            var p = new Contract.Party();
            foreach (var k in Contract.Party.Keys) p.Set(k, boxes[k].Text);
            return p;
        }

        Contract.Doc Read()
        {
            doc.Number = numberTxt.Text.Trim();
            doc.Date = PriceQuote.DateText(datePick.Value);
            doc.Start = PriceQuote.DateText(startPick.Value);
            doc.End = PriceQuote.DateText(Contract.EndOf(startPick.Value));
            doc.First = ReadParty(first); doc.Second = ReadParty(second);
            doc.Payment = paymentTxt.Text.Trim(); doc.Special = specialTxt.Text.Trim(); doc.Court = courtTxt.Text.Trim();
            doc.Items = lines.Items;
            doc.Total = PriceQuote.Money(PriceQuote.Sum(doc.Items));
            return doc;
        }

        async System.Threading.Tasks.Task BuildContract()
        {
            var d = Read();
            string err = Contract.Validate(d);
            if (err != null) { Shell.Warn(err); return; }
            string docx = Path.Combine(Settings.ContractsFolder, Contract.FileStem(d) + ".docx");
            if (File.Exists(docx) && !Shell.Ask("العقد موجود مسبقاً:\n" + docx + "\nاستبداله؟")) return;
            buildBtn.Enabled = false; UseWaitCursor = true;
            try
            {
                var o = await Contract.BuildAsync(d, Settings.ContractsFolder);
                if (!o.Ok) { Shell.Warn(o.Message); return; }
                Contract.RememberCompany(d.First);
                Shell.Toast(o.Message);
                RepoTools.OpenFile(o.Docx);
            }
            catch (Exception ex) { Shell.Warn("تعذّر بناء العقد: " + ex.Message); }
            finally { buildBtn.Enabled = true; UseWaitCursor = false; }
        }

        void OpenSaved()
        {
            using (var dlg = new OpenFileDialog { Filter = "عقد محفوظ (*.json)|*.json", InitialDirectory = Directory.Exists(Settings.ContractsFolder) ? Settings.ContractsFolder : "" })
            {
                if (dlg.ShowDialog(FindForm()) != DialogResult.OK) return;
                try
                {
                    var d = Contract.Load(dlg.FileName);
                    doc = d;
                    numberTxt.Text = d.Number;
                    DateTime dt;
                    if (DateTime.TryParseExact((d.Date ?? "").Replace(" ", ""), "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out dt)) datePick.Value = dt;
                    if (DateTime.TryParseExact((d.Start ?? "").Replace(" ", ""), "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out dt)) startPick.Value = dt;
                    ShowEnd();
                    courtTxt.Text = d.Court; paymentTxt.Text = d.Payment; specialTxt.Text = d.Special;
                    ShowParty(first, d.First); ShowParty(second, d.Second);
                    filling = true;
                    try { quotesCmb.SelectedIndex = 0; lines.Items = d.Items; }
                    finally { filling = false; }
                    ShowQuoteNote();
                    Shell.Toast("فُتح العقد " + d.Number + ". عدّله ثم ابنه مرة أخرى (أو غيّر الرقم لعقد جديد).");
                }
                catch (Exception ex) { Shell.Warn("تعذّر فتح العقد: " + ex.Message); }
            }
        }
    }
}
