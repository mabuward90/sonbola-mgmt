using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json;

namespace LicenceIssuer
{
    /// <summary>
    /// A company contract («عقد اشتراك وخدمات», owner 2026-11-22: «صفحة جديدة لانشاء العقد من هنا للشركات»): its lines typed in
    /// the page or taken from a saved price quote (only the ticked ones reach the document), the two parties, the dates, the payment, special terms and the court; written
    /// to JSON and handed to price-quote\build-contract.py --data, which builds the .docx in the quote's look. Saved in
    /// «العقود» under the quotes folder, with its JSON beside it so it can be opened and issued again.
    /// </summary>
    public static class Contract
    {
        public sealed class Party
        {
            [JsonProperty("name")] public string Name = "";
            [JsonProperty("reg")] public string Reg = "";          // commercial register
            [JsonProperty("tax")] public string Tax = "";          // VAT number
            [JsonProperty("address")] public string Address = "";
            [JsonProperty("rep")] public string Rep = "";          // who signs
            [JsonProperty("title")] public string Title = "";      // his capacity
            [JsonProperty("phone")] public string Phone = "";
            [JsonProperty("email")] public string Email = "";

            public static readonly string[] Keys = { "name", "reg", "tax", "address", "rep", "title", "phone", "email" };
            public string Get(string k)
            {
                switch (k) { case "name": return Name; case "reg": return Reg; case "tax": return Tax; case "address": return Address; case "rep": return Rep; case "title": return Title; case "phone": return Phone; default: return Email; }
            }
            public void Set(string k, string v)
            {
                v = (v ?? "").Trim();
                switch (k) { case "name": Name = v; break; case "reg": Reg = v; break; case "tax": Tax = v; break; case "address": Address = v; break; case "rep": Rep = v; break; case "title": Title = v; break; case "phone": Phone = v; break; default: Email = v; break; }
            }
        }

        public sealed class Doc
        {
            [JsonProperty("number")] public string Number = "";
            [JsonProperty("date")] public string Date = "";
            [JsonProperty("start")] public string Start = "";
            [JsonProperty("end")] public string End = "";
            [JsonProperty("quote_number")] public string QuoteNumber = "";
            [JsonProperty("quote_date")] public string QuoteDate = "";
            [JsonProperty("total")] public string Total = "";
            [JsonProperty("first")] public Party First = new Party();
            [JsonProperty("second")] public Party Second = new Party();
            [JsonProperty("payment")] public string Payment = DefaultPayment;
            [JsonProperty("special")] public string Special = "";
            [JsonProperty("court")] public string Court = "";
            [JsonProperty("items")] public List<PriceQuote.Item> Items = new List<PriceQuote.Item>();
        }

        public const string DefaultPayment = "نصف قيمة العقد عند توقيعه، والنصف الباقي عند بدء التشغيل الفعلي.";

        /// <summary>Sonbola as the first party: what «العقود» kept in the settings, the company name by default.</summary>
        public static Party Company()
        {
            var p = new Party { Name = "شركة سنبلة للحلول الرقمية", Email = "info@sonbolasoft.com" };
            foreach (var k in Party.Keys) { string v; if (Settings.Company.TryGetValue(k, out v) && v.Length > 0) p.Set(k, v); }
            return p;
        }

        public static void RememberCompany(Party p)
        {
            foreach (var k in Party.Keys) Settings.Company[k] = p.Get(k);
            Settings.Save();
        }

        /// <summary>The year of subscription: from the start to the day before the same date next year.</summary>
        public static DateTime EndOf(DateTime start) { return start.Date.AddYears(1).AddDays(-1); }

        /// <summary>A contract from an accepted quote: its client, its lines in the offer and its total.</summary>
        public static Doc FromQuote(PriceQuote.Quote q)
        {
            var d = new Doc { QuoteNumber = q.Number ?? "", QuoteDate = q.Date ?? "", First = Company() };
            d.Second.Name = q.Client ?? "";
            d.Items = (q.Items ?? new List<PriceQuote.Item>()).Where(i => i.Selected).ToList();
            foreach (var i in d.Items) { PriceQuote.Upgrade(i); PriceQuote.Recompute(i); }
            d.Total = PriceQuote.Money(PriceQuote.Sum(d.Items));
            return d;
        }

        public sealed class SavedQuote { public string Path; public PriceQuote.Quote Quote; public DateTime When; public override string ToString() { return Quote.Number + "  ·  " + Quote.Client + "  ·  " + PriceQuote.Money(PriceQuote.Sum(Quote.Items)) + " $"; } }

        /// <summary>The saved quotes of the folder, newest first (a broken file is skipped).</summary>
        public static List<SavedQuote> SavedQuotes(string folder)
        {
            var list = new List<SavedQuote>();
            try
            {
                if (!Directory.Exists(folder)) return list;
                foreach (var f in Directory.GetFiles(folder, "*.json"))
                {
                    try
                    {
                        var q = PriceQuote.Load(f);
                        if (string.IsNullOrWhiteSpace(q.Number) || q.Items.Count == 0) continue;
                        list.Add(new SavedQuote { Path = f, Quote = q, When = File.GetLastWriteTime(f) });
                    }
                    catch { }
                }
            }
            catch { }
            return list.OrderByDescending(s => s.When).ToList();
        }

        /// <summary>CON-yyyy-NNN, one above the highest number already in the contracts folder for that year.</summary>
        public static string NextNumber(string folder, DateTime today)
        {
            int max = 100;
            string prefix = "CON-" + today.Year.ToString(CultureInfo.InvariantCulture) + "-";
            try
            {
                if (Directory.Exists(folder))
                    foreach (var f in Directory.GetFiles(folder, "*.json"))
                    {
                        try
                        {
                            var d = JsonConvert.DeserializeObject<Doc>(File.ReadAllText(f, Encoding.UTF8));
                            int n;
                            if (d != null && d.Number != null && d.Number.StartsWith(prefix) && int.TryParse(d.Number.Substring(prefix.Length), out n)) max = Math.Max(max, n);
                        }
                        catch { }
                    }
            }
            catch { }
            return prefix + (max + 1).ToString(CultureInfo.InvariantCulture);
        }

        static string SafeName(string s)
        {
            var bad = Path.GetInvalidFileNameChars();
            return new string((s ?? "").Trim().Select(c => bad.Contains(c) ? '_' : c).ToArray()).Trim();
        }

        public static string FileStem(Doc d) { return "عقد - " + (SafeName(d.Second.Name).Length > 0 ? SafeName(d.Second.Name) : "عميل") + " - " + SafeName(d.Number); }

        /// <summary>Null = fine, else an Arabic sentence.</summary>
        public static string Validate(Doc d)
        {
            if (string.IsNullOrWhiteSpace(d.Number)) return "اكتب رقم العقد.";
            if (string.IsNullOrWhiteSpace(d.Second.Name)) return "اكتب اسم الطرف الثاني (العميل).";
            if (string.IsNullOrWhiteSpace(d.First.Name)) return "اكتب اسم الطرف الأول (سنبلة).";
            if (!d.Items.Any(i => i.Selected)) return "علّم بنداً واحداً على الأقل «في العقد» في جدول «بنود العقد».";
            return null;
        }

        /// <summary>Saves the contract's JSON beside the .docx (so it can be opened and issued again) and builds the .docx.</summary>
        public static async Task<PriceQuote.Outcome> BuildAsync(Doc d, string folder)
        {
            var o = new PriceQuote.Outcome();
            string err = Validate(d);
            if (err != null) { o.Message = err; return o; }
            string script = RepoTools.Script(Path.Combine("price-quote", "build-contract.py"));
            if (script == null || !File.Exists(script)) { o.Message = "لم يُعثر على price-quote\\build-contract.py. حدّد مجلد أدوات سنبلة في «الإعدادات»."; return o; }
            string python = RepoTools.FindPython();
            if (python == null) { o.Message = "لم يُعثر على Python. ثبّته أو حدّد مساره في «الإعدادات»."; return o; }
            Directory.CreateDirectory(folder);
            string stem = Path.Combine(folder, FileStem(d));
            o.Json = stem + ".json"; o.Docx = stem + ".docx";
            File.WriteAllText(o.Json, JsonConvert.SerializeObject(d, Formatting.Indented), new UTF8Encoding(false));
            var r = await RepoTools.RunAsync(python, "\"" + script + "\" \"" + o.Docx + "\" --data \"" + o.Json + "\"", Path.GetDirectoryName(script));
            if (!r.Ok || !File.Exists(o.Docx)) { o.Message = "تعذّر بناء العقد:\n" + r.All; return o; }
            o.Ok = true; o.Message = "بُني العقد: " + Path.GetFileName(o.Docx);
            return o;
        }

        public static Doc Load(string jsonPath)
        {
            var d = JsonConvert.DeserializeObject<Doc>(File.ReadAllText(jsonPath, Encoding.UTF8)) ?? new Doc();
            if (d.Items == null) d.Items = new List<PriceQuote.Item>();
            if (d.First == null) d.First = Company();
            if (d.Second == null) d.Second = new Party();
            foreach (var i in d.Items) { PriceQuote.Upgrade(i); PriceQuote.Recompute(i); }
            return d;
        }
    }
}
