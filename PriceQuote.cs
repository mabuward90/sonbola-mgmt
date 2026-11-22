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
    /// A price quote («عرض سعر»): the screen's data, written to JSON and handed to price-quote\build-quote.py --data, which
    /// builds the .docx in Sonbola's look (the generator stays the one source of the design). Only the lines ticked «في العرض»
    /// reach the document, and its text follows them (owner, 2026-11-22: a desktop-only offer says nothing of the web). Prices are the approved ones
    /// (memory «sonbola-pricing-model»): 220 $ a desktop copy, 230 $ the server a year, 120 $ the subscriptions a year; the
    /// renewal is the same amount.
    /// </summary>
    public static class PriceQuote
    {
        public sealed class Item
        {
            [JsonProperty("key")] public string Key = "";                // desktop / web / vps / services / support / reports / consulting, "" = a line of the user's own
            [JsonProperty("selected")] public bool Selected = true;      // in the offer: only ticked lines reach the document
            [JsonProperty("name")] public string Name = "";
            [JsonProperty("description")] public string Description = "";
            [JsonProperty("count")] public int Count = 1;               // 0 = no number (the unit text alone, «حسب الحاجة»)
            [JsonProperty("unit")] public string Unit;                  // «نسخة», «خادم», «شهراً»… (null in a quote saved before 2026-11-22)
            [JsonProperty("quantity")] public string Quantity = "";      // what the document shows: count + unit, made by Recompute
            [JsonProperty("unit_price")] public string UnitPrice = "";   // kept while the line is free, so unticking «بدون مقابل» gives it back
            [JsonProperty("total")] public string Total = "";
            [JsonProperty("included")] public bool Included;            // «بدون مقابل»: in the offer at no price
        }

        public sealed class Quote
        {
            [JsonProperty("client")] public string Client = "";
            [JsonProperty("number")] public string Number = "";
            [JsonProperty("date")] public string Date = "";
            [JsonProperty("valid_until")] public string ValidUntil = "";
            [JsonProperty("total")] public string Total = "";
            [JsonProperty("renew")] public string Renew = "";
            [JsonProperty("items")] public List<Item> Items = new List<Item>();
        }

        /// <summary>The usual offer: desktop copies, the linked web, the server, the subscriptions and the included services.</summary>
        public static List<Item> DefaultItems(int desktopCopies)
        {
            var list = new List<Item>
            {
                new Item { Key = "desktop", Name = "ترخيص سنبلة ديسكتوب — الإصدار الشامل", Description = "إدارة المبيعات والمشتريات والمخزون والحسابات والتقارير · نسخة لكل جهاز", Count = desktopCopies, Unit = "نسخة", UnitPrice = "220" },
                new Item { Key = "web", Name = "سنبلة ويب — نسخة مرتبطة", Description = "تعمل على قاعدة البيانات نفسها · متابعة المبيعات والمخزون والتقارير من أي متصفح", Count = 1, Unit = "نسخة", Included = true },
                new Item { Key = "vps", Name = "تجهيز واستضافة خادم افتراضي خاص (VPS)", Description = "اشتراك سنة كاملة · تنصيب وتهيئة قاعدة البيانات وسنبلة ويب ومجلد المرفقات", Count = 1, Unit = "خادم", UnitPrice = "230" },
                new Item { Key = "services", Name = "اشتراك خدمات سنبلة — سنة كاملة", Description = "سنبلة AI · سنبلة أندرويد · سنبلة كونيكت", Count = 1, Unit = "اشتراك", UnitPrice = "120" },
                new Item { Key = "support", Name = "الدعم الفني والمتابعة", Description = "دعم عن بُعد وتحديثات الإصدارات طوال مدة الاشتراك", Count = 12, Unit = "شهراً", Included = true },
                new Item { Key = "reports", Name = "إعداد وربط التقارير الخاصة", Description = "تصميم تقارير مفصّلة على نشاط المنشأة وربطها داخل مركز التقارير", Count = 0, Unit = "حسب الحاجة", Included = true },
                new Item { Key = "consulting", Name = "الاستشارات المحاسبية والمرافقة المهنية", Description = "مختص محاسبي للمساعدة في إعداد دليل الحسابات وضبط التقارير المالية", Count = 0, Unit = "طوال السنة", Included = true },
            };
            foreach (var i in list) Recompute(i);
            return list;
        }

        static readonly string[][] KeyNames =
        {
            new[] { "desktop", "ترخيص سنبلة ديسكتوب" }, new[] { "web", "سنبلة ويب" }, new[] { "vps", "تجهيز واستضافة خادم" },
            new[] { "services", "اشتراك خدمات سنبلة" }, new[] { "support", "الدعم الفني" }, new[] { "reports", "إعداد وربط التقارير الخاصة" },
            new[] { "consulting", "الاستشارات المحاسبية" },
        };

        /// <summary>A line's kind from its name (a quote saved before the kinds existed); "" for a line of the user's own.</summary>
        public static string KeyOf(string name)
        {
            foreach (var k in KeyNames) if ((name ?? "").StartsWith(k[1], StringComparison.Ordinal)) return k[0];
            return "";
        }

        /// <summary>A line read from a quote saved before 2026-11-22 (quantity text only, no unit, no kind): «12 شهراً» → 12 + «شهراً».</summary>
        public static void Upgrade(Item i)
        {
            if (i.Name == null) i.Name = "";
            if (string.IsNullOrEmpty(i.Key)) i.Key = KeyOf(i.Name);
            if (i.Unit != null) return;
            string q = (i.Quantity ?? "").Trim();
            var m = System.Text.RegularExpressions.Regex.Match(q, @"^(\d+)\s*(.*)$");
            if (m.Success) { i.Count = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture); i.Unit = m.Groups[2].Value.Trim(); return; }
            if (i.Included && q == "مشمول") q = "";
            if (i.Count == 1 && !i.Included)
                foreach (var one in new[] { " واحدة", " واحد" })
                    if (q.EndsWith(one, StringComparison.Ordinal)) { i.Unit = q.Substring(0, q.Length - one.Length); return; }
            i.Unit = q;
            if (i.Included) i.Count = 0;
        }

        /// <summary>A line's quantity text («2 نسخة», «حسب الحاجة») and total from its count, unit and unit price.</summary>
        public static void Recompute(Item i)
        {
            string unit = (i.Unit ?? "").Trim();
            if (i.Count < 0) i.Count = 0;
            i.Quantity = i.Count > 0 ? (i.Count.ToString(CultureInfo.InvariantCulture) + (unit.Length > 0 ? " " + unit : "")) : unit;
            i.Total = "";
            if (i.Included) return;
            decimal price;
            if (decimal.TryParse((i.UnitPrice ?? "").Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out price))
                i.Total = Money(price * i.Count);
        }

        public static decimal Sum(IEnumerable<Item> items)
        {
            decimal s = 0, v;
            foreach (var i in items)
                if (i.Selected && !i.Included && decimal.TryParse((i.Total ?? "").Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out v)) s += v;
            return s;
        }

        public static string Money(decimal v) { return v == Math.Round(v) ? ((long)v).ToString(CultureInfo.InvariantCulture) : v.ToString("0.##", CultureInfo.InvariantCulture); }

        /// <summary>SON-yyyy-NNN, one above the highest number already in the quotes folder for that year.</summary>
        public static string NextNumber(string folder, DateTime today)
        {
            int max = 100;
            string prefix = "SON-" + today.Year.ToString(CultureInfo.InvariantCulture) + "-";
            try
            {
                if (Directory.Exists(folder))
                    foreach (var f in Directory.GetFiles(folder, "*.json"))
                    {
                        try
                        {
                            var q = JsonConvert.DeserializeObject<Quote>(File.ReadAllText(f, Encoding.UTF8));
                            int n;
                            if (q != null && q.Number != null && q.Number.StartsWith(prefix) && int.TryParse(q.Number.Substring(prefix.Length), out n)) max = Math.Max(max, n);
                        }
                        catch { }
                    }
            }
            catch { }
            return prefix + (max + 1).ToString(CultureInfo.InvariantCulture);
        }

        public static string DateText(DateTime d) { return d.ToString("dd / MM / yyyy", CultureInfo.InvariantCulture); }

        static string SafeName(string s)
        {
            var bad = Path.GetInvalidFileNameChars();
            return new string((s ?? "").Trim().Select(c => bad.Contains(c) ? '_' : c).ToArray()).Trim();
        }

        public static string FileStem(Quote q) { return "عرض سعر - " + (SafeName(q.Client).Length > 0 ? SafeName(q.Client) : "عميل") + " - " + SafeName(q.Number); }

        /// <summary>Null = fine, else an Arabic sentence.</summary>
        public static string Validate(Quote q)
        {
            if (string.IsNullOrWhiteSpace(q.Client)) return "اكتب اسم العميل.";
            if (string.IsNullOrWhiteSpace(q.Number)) return "اكتب رقم العرض.";
            if (!q.Items.Any(i => i.Selected)) return "حدّد بنداً واحداً على الأقل في عمود «في العرض».";
            foreach (var i in q.Items) if (i.Selected && string.IsNullOrWhiteSpace(i.Name)) return "لكل بند في العرض اسم.";
            return null;
        }

        public sealed class Outcome { public bool Ok; public string Docx, Json, Message; }

        /// <summary>Saves the quote's JSON beside the .docx (so it can be opened and issued again) and builds the .docx.</summary>
        public static async Task<Outcome> BuildAsync(Quote q, string folder)
        {
            var o = new Outcome();
            string err = Validate(q);
            if (err != null) { o.Message = err; return o; }
            string script = RepoTools.Script(Path.Combine("price-quote", "build-quote.py"));
            if (script == null || !File.Exists(script)) { o.Message = "لم يُعثر على price-quote\\build-quote.py. حدّد مجلد أدوات سنبلة في «الإعدادات»."; return o; }
            string python = RepoTools.FindPython();
            if (python == null) { o.Message = "لم يُعثر على Python. ثبّته أو حدّد مساره في «الإعدادات»."; return o; }
            Directory.CreateDirectory(folder);
            string stem = Path.Combine(folder, FileStem(q));
            o.Json = stem + ".json"; o.Docx = stem + ".docx";
            File.WriteAllText(o.Json, JsonConvert.SerializeObject(q, Formatting.Indented), new UTF8Encoding(false));
            var r = await RepoTools.RunAsync(python, "\"" + script + "\" \"" + o.Docx + "\" --data \"" + o.Json + "\"", Path.GetDirectoryName(script));
            if (!r.Ok || !File.Exists(o.Docx)) { o.Message = "تعذّر بناء العرض:\n" + r.All; return o; }
            o.Ok = true; o.Message = "بُني العرض: " + Path.GetFileName(o.Docx);
            return o;
        }

        public static Quote Load(string jsonPath)
        {
            var q = JsonConvert.DeserializeObject<Quote>(File.ReadAllText(jsonPath, Encoding.UTF8)) ?? new Quote();
            if (q.Items == null) q.Items = new List<Item>();
            foreach (var i in q.Items) { Upgrade(i); Recompute(i); }
            return q;
        }
    }
}
