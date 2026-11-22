using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace LicenceIssuer
{
    public enum LicenceKind { Normal, Trial, Legacy }

    /// <summary>What the owner fills in on the screen; the parameters the deleted tools\licence-sign.ps1 took.</summary>
    public sealed class LicenceRequest
    {
        public string Customer;
        public string Phone;                     // the register only, never in the licence
        public string Fingerprint;               // machine licence: three parts joined by dots
        public bool DatabaseScope;               // -Scope Database
        public string InstallationId;            // -InstallationId (a GUID)
        public int Devices;                      // -Devices (0 = no limit)
        public int Branches;                     // -Branches
        public string Tier = "Standard";
        public string[] Features = LicenceCore.DefaultFeatures;
        public DateTime Expires;
        public LicenceKind Kind;
        public int TrialDays = 30;
        public int TrialInvoices = 500;
        public string LicenceId;                 // null = "L-" + yyyyMMdd-HHmmss, like the script
        public DateTime? Issued;                 // null = today, like the script
    }

    public sealed class Tier
    {
        public string Name, Arabic;
        public Tier(string name, string arabic) { Name = name; Arabic = arabic; }
        public override string ToString() { return Arabic + " (" + Name + ")"; }
    }

    /// <summary>
    /// Builds and signs a licence file BYTE FOR BYTE as Tests\Golden\licences records it (what tools\licence-sign.ps1, deleted 2026-11-18, wrote in Windows PowerShell 5.1):
    /// the payload is an ordered object serialised by ConvertTo-Json -Compress (JavaScriptSerializer, so &lt; &gt; &amp; ' and
    /// control characters become \uXXXX), signed RSA-SHA256 PKCS#1 v1.5 over its UTF-8 bytes with the private key's XML, and
    /// the file is {"payload": ..., "signature": ...} serialised the same way, written UTF-8 without a BOM.
    /// The private key is only read from its path, never copied or kept.
    /// </summary>
    public static class LicenceCore
    {
        public static readonly string[] DefaultFeatures = { "cheques", "hr", "vat_reports", "mobile" };

        /// <summary>The script takes any tier name; these are the screen's choices.</summary>
        public static readonly Tier[] Tiers =
        {
            new Tier("Starter", "المبتدئة"),
            new Tier("Standard", "القياسية"),
            new Tier("Pro", "الاحترافية"),
        };

        // ------------------------------------------------------------------ validation (the script's own checks)
        public static string[] FingerprintParts(string fingerprint)
        {
            if (string.IsNullOrWhiteSpace(fingerprint)) return null;
            var parts = fingerprint.Trim().Split('.');
            if (parts.Length != 3) return null;
            foreach (var p in parts) if (p.Length == 0) return null;
            return parts;
        }

        /// <summary>The script's checks plus the screen's; null = fine, else an Arabic sentence.</summary>
        public static string Validate(LicenceRequest r)
        {
            if (string.IsNullOrWhiteSpace(r.Customer)) return "اكتب اسم الزبون.";
            if (r.Kind == LicenceKind.Legacy && r.Kind == LicenceKind.Trial) return "لا يجتمع النوع القديم مع التجريبي.";
            if (r.DatabaseScope)
            {
                Guid g;
                if (!Guid.TryParse((r.InstallationId ?? "").Trim(), out g)) return "رقم قاعدة البيانات غير صحيح (يجب أن يكون GUID من رسالة الزبون).";
                if (r.Devices < 0) return "لا يمكن أن يكون عدد الأجهزة سالباً (0 = بلا حد).";
                if (r.Branches < 0) return "لا يمكن أن يكون عدد الفروع سالباً.";
            }
            else
            {
                var parts = FingerprintParts(r.Fingerprint);
                if (parts == null) return "بصمة الجهاز ثلاثة أجزاء بينها نقاط، مثل 3f9c1a2b4c.7e2d1f0a9b.1c2d3e4f5a";
                foreach (var p in parts) foreach (char c in p) if (!Uri.IsHexDigit(c)) return "بصمة الجهاز أرقام وحروف من a إلى f فقط.";
            }
            if (r.Kind == LicenceKind.Trial && (r.TrialDays < 1 || r.TrialInvoices < 1)) return "يجب ألّا تقل أيام التجربة وفواتيرها عن واحد.";
            if (r.Expires.Year < 2000 || r.Expires.Year > 9999) return "تاريخ الانتهاء غير صحيح.";
            return null;
        }

        public static string NewLicenceId(DateTime now) { return "L-" + now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture); }

        // ------------------------------------------------------------------ the payload
        /// <summary>The payload JSON exactly as the golden licences have it (field order and escaping included).</summary>
        public static string Payload(LicenceRequest r)
        {
            var o = new List<KeyValuePair<string, object>>();
            Action<string, object> add = (k, v) => o.Add(new KeyValuePair<string, object>(k, v));
            add("licence_id", r.LicenceId ?? NewLicenceId(DateTime.Now));
            add("customer", r.Customer);
            add("tier", r.Tier);
            // users/companies are no longer written: the app never enforced them (2026-11-17) and LicenceInfo still
            // defaults to 1 company / 3 users when a file omits them, so old files keep verifying.
            add("features", r.Features ?? DefaultFeatures);
            add("issued", (r.Issued ?? DateTime.Now).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            add("expires", Expiry(r));
            add("fingerprints", r.DatabaseScope ? new string[0] : FingerprintParts(r.Fingerprint));
            add("trial", r.Kind == LicenceKind.Trial);
            add("trial_days", r.TrialDays);
            add("trial_invoices", r.TrialInvoices);
            // a machine licence's payload is exactly what it was; only a database licence carries the new fields
            if (r.DatabaseScope)
            {
                add("scope", "database");
                add("installation_id", Guid.Parse(r.InstallationId.Trim()).ToString());
                add("devices", r.Devices);
                add("branches", r.Branches);
            }
            // only a legacy licence carries the flag
            if (r.Kind == LicenceKind.Legacy) add("legacy", true);
            return Json(o);
        }

        public static string Expiry(LicenceRequest r) { return r.Expires.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); }

        /// <summary>{"payload": ..., "signature": ...} as the script writes it.</summary>
        public static string Envelope(string payload, string signature)
        {
            return Json(new List<KeyValuePair<string, object>> { new KeyValuePair<string, object>("payload", payload), new KeyValuePair<string, object>("signature", signature) });
        }

        // ConvertTo-Json -Compress in Windows PowerShell 5.1 = JavaScriptSerializer: no spaces, strings through
        // HttpUtility.JavaScriptStringEncode's rules
        private static string Json(List<KeyValuePair<string, object>> o)
        {
            var sb = new StringBuilder("{");
            for (int i = 0; i < o.Count; i++)
            {
                if (i > 0) sb.Append(',');
                Str(sb, o[i].Key); sb.Append(':'); Value(sb, o[i].Value);
            }
            return sb.Append('}').ToString();
        }
        private static void Value(StringBuilder sb, object v)
        {
            if (v == null) { sb.Append("null"); return; }
            if (v is string) { Str(sb, (string)v); return; }
            if (v is bool) { sb.Append((bool)v ? "true" : "false"); return; }
            if (v is int) { sb.Append(((int)v).ToString(CultureInfo.InvariantCulture)); return; }
            if (v is string[])
            {
                var a = (string[])v; sb.Append('[');
                for (int i = 0; i < a.Length; i++) { if (i > 0) sb.Append(','); Str(sb, a[i]); }
                sb.Append(']'); return;
            }
            throw new ArgumentException("unsupported JSON value " + v.GetType());
        }
        internal static void Str(StringBuilder sb, string s)
        {
            sb.Append('"');
            foreach (char c in s ?? "")
            {
                switch (c)
                {
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    default:
                        if (c < 0x20 || c == '\'' || c == '<' || c == '>' || c == '&' || c == '\u0085' || c == '\u2028' || c == '\u2029')
                            sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
        }

        // ------------------------------------------------------------------ signing
        /// <summary>Reads the private key XML from its path (nothing else is done with it).</summary>
        public static string ReadKey(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) throw new FileNotFoundException("لم يُعثر على المفتاح الخاص: " + path);
            return File.ReadAllText(path);
        }

        public static string Sign(string payload, string privateKeyXml)
        {
            using (var rsa = new RSACryptoServiceProvider())
            {
                try
                {
                    rsa.FromXmlString(privateKeyXml);
                    if (rsa.PublicOnly) throw new CryptographicException("هذا الملف مفتاح عام، وليس المفتاح الخاص.");
                    return Convert.ToBase64String(rsa.SignData(Encoding.UTF8.GetBytes(payload), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
                }
                finally { rsa.PersistKeyInCsp = false; }
            }
        }

        /// <summary>The public half of a private key, as the app's PublicKeyXml (Modulus + Exponent).</summary>
        public static string PublicXml(string privateKeyXml)
        {
            using (var rsa = new RSACryptoServiceProvider()) { try { rsa.FromXmlString(privateKeyXml); return rsa.ToXmlString(false); } finally { rsa.PersistKeyInCsp = false; } }
        }

        /// <summary>Whether a private key is the one whose public half the app carries.</summary>
        public static bool MatchesPublic(string privateKeyXml, string appPublicKeyXml)
        {
            return ModulusOf(PublicXml(privateKeyXml)) == ModulusOf(appPublicKeyXml);
        }
        private static string ModulusOf(string xml)
        {
            int a = xml.IndexOf("<Modulus>", StringComparison.Ordinal), b = xml.IndexOf("</Modulus>", StringComparison.Ordinal);
            return a < 0 || b < a ? null : xml.Substring(a + 9, b - a - 9).Trim();
        }

        /// <summary>The whole file: payload, signature, envelope. Returns the file text; payload out for the register.</summary>
        public static string Build(LicenceRequest r, string privateKeyXml, out string payload)
        {
            if (r.LicenceId == null) r.LicenceId = NewLicenceId(DateTime.Now);
            payload = Payload(r);
            return Envelope(payload, Sign(payload, privateKeyXml));
        }

        /// <summary>UTF-8 without a BOM, like [IO.File]::WriteAllText(..., UTF8Encoding($false)).</summary>
        public static void Write(string path, string fileText)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            File.WriteAllText(path, fileText, new UTF8Encoding(false));
        }

        // ------------------------------------------------------------------ names, register, message
        public static string KindArabic(LicenceKind k) { return k == LicenceKind.Trial ? "تجريبي" : k == LicenceKind.Legacy ? "قديم مجاني" : "عادي"; }
        public static LicenceKind KindFromArabic(string s) { return s == "تجريبي" ? LicenceKind.Trial : s == "قديم مجاني" ? LicenceKind.Legacy : LicenceKind.Normal; }

        static readonly char[] WindowsInvalidFileChars = { '<', '>', ':', '"', '/', '\\', '|', '?', '*' };

        /// <summary>«اسم الزبون - رقم الترخيص.lic» (invalid filename characters become _). The app imports by picker and
        /// copies the contents to a fixed DigitalGate.lic, so the issued name can be anything readable.</summary>
        public static string FileName(string folder, LicenceRequest r)
        {
            var sb = new StringBuilder();
            // always the Windows-illegal set (not the host OS), so a name built on Linux is still a valid Windows file
            foreach (char c in (r.Customer ?? "").Trim())
                sb.Append(c < 32 || Array.IndexOf(WindowsInvalidFileChars, c) >= 0 ? '_' : c);
            string name = sb.ToString().Trim().TrimEnd('.');
            if (r.LicenceId == null) r.LicenceId = NewLicenceId(DateTime.Now);
            string id = r.LicenceId.Trim();
            string file = name.Length == 0 ? id + ".lic" : name + " - " + id + ".lic";
            string path = Path.Combine(folder, file);
            string stem = Path.GetFileNameWithoutExtension(file);
            for (int i = 2; File.Exists(path); i++) path = Path.Combine(folder, stem + " (" + i + ").lic");
            return path;
        }

        public static readonly string[] RegisterHeader = { "التاريخ", "رقم الترخيص", "الزبون", "الهاتف", "البصمة", "النوع", "الباقة", "الانتهاء", "الملف" };

        public sealed class RegisterRow
        {
            public string Date, LicenceId, Customer, Phone, Fingerprint, Kind, Tier, Expires, File;
            public string[] Cells() { return CellsFor(RegisterHeader); }
            public string[] CellsFor(string[] header)
            {
                var map = new Dictionary<string, string>
                {
                    { "التاريخ", Date }, { "رقم الترخيص", LicenceId }, { "الزبون", Customer }, { "الهاتف", Phone },
                    { "البصمة", Fingerprint }, { "النوع", Kind }, { "الباقة", Tier }, { "الانتهاء", Expires }, { "الملف", File },
                };
                var cells = new string[header.Length];
                for (int i = 0; i < header.Length; i++)
                {
                    string v;
                    cells[i] = map.TryGetValue(header[i], out v) ? v : "";   // old files still have المستخدمون / الشركات: leave those cells blank
                }
                return cells;
            }
            public static RegisterRow From(string[] c, string[] header = null)
            {
                Func<int, string> at = i => i < c.Length ? c[i] : "";
                if (header != null && header.Length > 0)
                {
                    Func<string, string> by = name => { int i = Array.IndexOf(header, name); return i >= 0 ? at(i) : ""; };
                    return new RegisterRow { Date = by("التاريخ"), LicenceId = by("رقم الترخيص"), Customer = by("الزبون"), Phone = by("الهاتف"), Fingerprint = by("البصمة"), Kind = by("النوع"), Tier = by("الباقة"), Expires = by("الانتهاء"), File = by("الملف") };
                }
                // no header: 11 cells is the old layout (users/companies in the middle), otherwise the new 9
                if (c.Length >= 11) return new RegisterRow { Date = at(0), LicenceId = at(1), Customer = at(2), Phone = at(3), Fingerprint = at(4), Kind = at(5), Tier = at(6), Expires = at(9), File = at(10) };
                return new RegisterRow { Date = at(0), LicenceId = at(1), Customer = at(2), Phone = at(3), Fingerprint = at(4), Kind = at(5), Tier = at(6), Expires = at(7), File = at(8) };
            }
        }

        public static RegisterRow RowFor(LicenceRequest r, string filePath, DateTime now)
        {
            return new RegisterRow
            {
                Date = now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture), LicenceId = r.LicenceId, Customer = r.Customer, Phone = r.Phone ?? "",
                Fingerprint = r.DatabaseScope ? "db:" + r.InstallationId : (r.Fingerprint ?? "").Trim(),
                Kind = KindArabic(r.Kind), Tier = r.Tier,
                Expires = r.Kind == LicenceKind.Legacy && r.Expires.Year == 9999 ? "دائم" : Expiry(r), File = Path.GetFileName(filePath),
            };
        }

        /// <summary>Appends one row to Licences.csv (UTF-8 with a BOM so Excel shows Arabic; header written once).
        /// A file already started with the old header (المستخدمون / الشركات) keeps that header; new cells for those
        /// columns are left blank so the columns stay aligned.</summary>
        public static void AppendRegister(string csvPath, RegisterRow row)
        {
            bool fresh = !File.Exists(csvPath) || new FileInfo(csvPath).Length == 0;
            string[] header = RegisterHeader;
            if (!fresh)
            {
                var existing = ParseCsv(File.ReadAllText(csvPath, Encoding.UTF8));
                if (existing.Count > 0 && existing[0].Length > 0 && existing[0][0] == "التاريخ") header = existing[0];
            }
            var sb = new StringBuilder();
            if (fresh) sb.Append(CsvLine(RegisterHeader));
            sb.Append(CsvLine(row.CellsFor(header)));
            if (fresh) File.WriteAllText(csvPath, sb.ToString(), new UTF8Encoding(true));
            else File.AppendAllText(csvPath, sb.ToString(), new UTF8Encoding(false));
        }

        public static List<RegisterRow> ReadRegister(string csvPath)
        {
            var rows = new List<RegisterRow>();
            if (!File.Exists(csvPath)) return rows;
            var lines = ParseCsv(File.ReadAllText(csvPath, Encoding.UTF8));
            if (lines.Count == 0) return rows;
            string[] header = lines[0];
            bool hasHeader = header.Length > 0 && header[0] == "التاريخ";
            for (int i = hasHeader ? 1 : 0; i < lines.Count; i++)
                if (lines[i].Length > 1 || (lines[i].Length == 1 && lines[i][0].Length > 0))
                    rows.Add(RegisterRow.From(lines[i], hasHeader ? header : null));
            return rows;
        }

        internal static string CsvLine(string[] cells)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < cells.Length; i++)
            {
                if (i > 0) sb.Append(',');
                string c = cells[i] ?? "";
                // a fingerprint or date must stay text in Excel; a leading = + - @ is not run as a formula
                if (c.Length > 0 && "=+-@".IndexOf(c[0]) >= 0) c = "'" + c;
                if (c.IndexOfAny(new[] { ',', '"', '\r', '\n' }) >= 0) c = "\"" + c.Replace("\"", "\"\"") + "\"";
                sb.Append(c);
            }
            return sb.Append("\r\n").ToString();
        }

        internal static List<string[]> ParseCsv(string text)
        {
            var rows = new List<string[]>(); var row = new List<string>(); var cell = new StringBuilder(); bool q = false;
            if (text.Length > 0 && text[0] == '\uFEFF') text = text.Substring(1);
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (q) { if (c == '"') { if (i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); i++; } else q = false; } else cell.Append(c); }
                else if (c == '"') q = true;
                else if (c == ',') { row.Add(cell.ToString()); cell.Clear(); }
                else if (c == '\n') { row.Add(cell.ToString().TrimEnd('\r')); cell.Clear(); rows.Add(row.ToArray()); row.Clear(); }
                else cell.Append(c);
            }
            if (cell.Length > 0 || row.Count > 0) { row.Add(cell.ToString().TrimEnd('\r')); rows.Add(row.ToArray()); }
            return rows;
        }

        /// <summary>The ready WhatsApp text for the customer (the app's own words: Help tab → «الترخيص» → «استعراض ملف الترخيص...» → «تفعيل»).</summary>
        public static string WhatsAppMessage(LicenceRequest r)
        {
            string until = r.Kind == LicenceKind.Legacy ? "ترخيص دائم" : "صالح حتى " + Expiry(r);
            string what = r.Kind == LicenceKind.Trial ? "ملف تمديد التجربة" : "ملف ترخيص سنبلة";
            return "مرحباً " + r.Customer + "،\n"
                 + "مرفق " + what + " الخاص بكم (" + until + ").\n\n"
                 + "طريقة التفعيل:\n"
                 + "1. احفظ الملف المرفق على الجهاز.\n"
                 + "2. افتح برنامج سنبلة ← تبويب «مساعدة» ← «الترخيص» (أو اضغط حالة الترخيص في الشريط أسفل الشاشة).\n"
                 + "3. اضغط «استعراض ملف الترخيص...» واختر الملف، ثم «تفعيل».\n"
                 + "4. يظهر «تم تفعيل الترخيص» وتختفي رسالة التجربة.\n\n"
                 + (r.DatabaseScope ? "الترخيص لقاعدة البيانات، فيكفي تفعيله على جهاز واحد.\n\n" : "الملف خاص بهذا الجهاز ولا يعمل على جهاز آخر.\n\n")
                 + "شكراً لثقتكم بسنبلة.";
        }
    }
}
