using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Windows.Forms;

namespace LicenceIssuer
{
    /// <summary>
    /// «عروض الأسعار»: a quote in Sonbola's look (price-quote\build-quote.py builds the .docx from the screen's data). The
    /// approved prices are the default lines; every line can be changed, added or removed, and a saved quote opened again.
    /// The owner's notes of 2026-11-22: the desktop copies are the desktop line's own «العدد» (no second box above the table);
    /// a cell is edited with one click; «في العرض» (is the line in the offer) and «بدون مقابل» (in it at no price) are two
    /// columns, so a tick never reads as «chosen» while it wipes the price; only the ticked lines reach the document.
    /// </summary>
    sealed class QuotesPage : Page
    {
        public override string Title { get { return "عروض الأسعار"; } }
        public override string Subtitle { get { return "عرض سعر بتصميم سنبلة (Word) بالأسعار المعتمدة، يُعدَّل قبل البناء."; } }

        TextBox clientTxt, numberTxt;
        DateTimePicker datePick, validPick;
        ItemsEditor lines;
        Button buildBtn;

        public override void Build()
        {
            var v = new VStack { Dock = DockStyle.Fill, Padding = Theme.Px(24, 20, 24, 16), Gap = Theme.Px(14), BackColor = Theme.Back };

            var head = v.Add(new Card("العميل والعرض"));
            clientTxt = Theme.Input("اسم المنشأة كما يُكتب في العرض");
            numberTxt = Theme.Input("SON-2026-101", true);
            datePick = Picker(DateTime.Today); validPick = Picker(DateTime.Today.AddDays(30));
            var r = head.Add(new HRow { Gap = Theme.Px(12) });
            r.Add(new Field("العميل", clientTxt), 40);
            r.Add(new Field("رقم العرض", numberTxt), 20);
            r.Add(new Field("التاريخ", datePick), 20);
            r.Add(new Field("صالح حتى", validPick), 20);

            var body = v.Add(new Card("البنود"), fill: true);
            lines = new ItemsEditor(this, body, "العرض");

            var actions = v.Add(new HRow { Gap = Theme.Px(10) });
            buildBtn = actions.Add(Theme.Primary("بناء العرض (Word)", async (s, e) => await BuildQuote()));
            buildBtn.Width += Theme.Px(24);
            actions.Add(Theme.Secondary("عرض جديد", (s, e) => New()));
            actions.Add(Theme.Secondary("فتح عرض سابق…", (s, e) => OpenSaved()));
            actions.Add(Theme.Secondary("فتح مجلد العروض", (s, e) => { Directory.CreateDirectory(Settings.QuotesFolder); RepoTools.OpenFile(Settings.QuotesFolder); }));

            Controls.Add(v);
            New();
        }

        static DateTimePicker Picker(DateTime value)
        {
            return new DateTimePicker { Format = DateTimePickerFormat.Custom, CustomFormat = "yyyy-MM-dd", RightToLeft = RightToLeft.No, Font = Theme.Body(), CalendarFont = Theme.Body(), Value = value };
        }

        public override void Opened(object arg)
        {
            if (arg as string == "new") New();
            clientTxt.Focus();
        }

        void New()
        {
            clientTxt.Text = "";
            numberTxt.Text = PriceQuote.NextNumber(Settings.QuotesFolder, DateTime.Today);
            datePick.Value = DateTime.Today; validPick.Value = DateTime.Today.AddDays(30);
            lines.Items = PriceQuote.DefaultItems(2);
        }

        PriceQuote.Quote Read()
        {
            var items = lines.Items;
            string total = PriceQuote.Money(PriceQuote.Sum(items));
            return new PriceQuote.Quote
            {
                Client = clientTxt.Text.Trim(), Number = numberTxt.Text.Trim(),
                Date = PriceQuote.DateText(datePick.Value), ValidUntil = PriceQuote.DateText(validPick.Value),
                Total = total, Renew = total, Items = items,
            };
        }

        async System.Threading.Tasks.Task BuildQuote()
        {
            var q = Read();
            string err = PriceQuote.Validate(q);
            if (err != null) { Shell.Warn(err); return; }
            string docx = Path.Combine(Settings.QuotesFolder, PriceQuote.FileStem(q) + ".docx");
            if (File.Exists(docx) && !Shell.Ask("العرض موجود مسبقاً:\n" + docx + "\nاستبداله؟")) return;
            buildBtn.Enabled = false; UseWaitCursor = true;
            try
            {
                var o = await PriceQuote.BuildAsync(q, Settings.QuotesFolder);
                if (!o.Ok) { Shell.Warn(o.Message); return; }
                Shell.Toast(o.Message);
                RepoTools.OpenFile(o.Docx);
            }
            catch (Exception ex) { Shell.Warn("تعذّر بناء العرض: " + ex.Message); }
            finally { buildBtn.Enabled = true; UseWaitCursor = false; }
        }

        void OpenSaved()
        {
            using (var d = new OpenFileDialog { Filter = "عرض سعر محفوظ (*.json)|*.json", InitialDirectory = Directory.Exists(Settings.QuotesFolder) ? Settings.QuotesFolder : "" })
            {
                if (d.ShowDialog(FindForm()) != DialogResult.OK) return;
                try
                {
                    var q = PriceQuote.Load(d.FileName);
                    clientTxt.Text = q.Client; numberTxt.Text = q.Number;
                    DateTime dt;
                    if (DateTime.TryParseExact((q.Date ?? "").Replace(" ", ""), "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out dt)) datePick.Value = dt;
                    if (DateTime.TryParseExact((q.ValidUntil ?? "").Replace(" ", ""), "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out dt)) validPick.Value = dt;
                    lines.Items = q.Items;
                    Shell.Toast("فُتح العرض " + q.Number + ". عدّله ثم ابنه مرة أخرى (أو غيّر الرقم لعرض جديد).");
                }
                catch (Exception ex) { Shell.Warn("تعذّر فتح العرض: " + ex.Message); }
            }
        }
    }
}
