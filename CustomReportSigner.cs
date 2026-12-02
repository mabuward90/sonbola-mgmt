using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace LicenceIssuer
{
    /// <summary>
    /// A custom report («تقرير خاص», docs\CUSTOM-REPORTS.md) signed into the one file a company receives, &lt;code&gt;-v&lt;version&gt;.sonrpt:
    /// {"payload": "&lt;the definition as JSON text&gt;", "signature": "&lt;base64 RSA-SHA256&gt;", "key": "release"} - since the two keys
    /// (docs\TWO-KEYS.md, 2026-12-02) signed with the RELEASE key over "sonbola-report|" + payload; such a package opens on 1.7.9+.
    ///
    /// THE CENTRE IS THE REFERENCE (owner, 2026-11-18): this replaces tools\custom-report-sign.ps1, which was deleted. Its output
    /// is the script's byte for byte (Tests\Golden\reports, recorded from the script's last run), and every check the script made
    /// before the file leaves the office is here, in the same order. A change to the package goes here first, then into
    /// Project 1\DB\CustomReports.cs (the reader) - never into a script.
    /// </summary>
    public static class CustomReportSigner
    {
        public sealed class Summary
        {
            public string Code, NameAr, NameEn; public int Version, Category, Format; public bool HasProcedureFile, HasLayout;
            public string Error;
        }

        /// <summary>What the definition says, read for the screen (<see cref="Package"/> does the real checks).</summary>
        public static Summary Read(string definitionPath)
        {
            var s = new Summary();
            try
            {
                var o = Parse(File.ReadAllText(definitionPath, Encoding.UTF8));
                s.Code = Text(o["code"]); s.NameAr = Text(o["name_ar"]); s.NameEn = Text(o["name_en"]);
                s.Version = Int(o["version"]); s.Category = Int(o["category"]); s.Format = Truthy(o["format"]) ? Int(o["format"]) : 1;
                s.HasProcedureFile = o["procedure_file"] != null; s.HasLayout = Truthy(o["layout"]);
            }
            catch (Exception ex) { s.Error = "ملف التعريف ليس JSON صحيحاً: " + ex.Message; }
            return s;
        }

        public static string DefaultOut(string definitionPath, Summary s)
        {
            return Path.Combine(Path.GetDirectoryName(Path.GetFullPath(definitionPath)), (s.Code ?? "report") + "-v" + s.Version + ".sonrpt");
        }

        public sealed class Outcome { public bool Ok; public string Path, Message, Log; }

        /// <summary>
        /// Signs with the RELEASE key (docs\TWO-KEYS.md: the old custom-reports-private.xml signs nothing any more), checks the
        /// package with the program's release key, then writes it. The package opens only on Sonbola 1.7.9 or later.
        /// </summary>
        public static Task<Outcome> SignAsync(string definitionPath, string outPath, string releaseKeyXml, string releasePublicXml = null)
        {
            return Task.Run(() =>
            {
                var o = new Outcome();
                if (string.IsNullOrWhiteSpace(releaseKeyXml)) { o.Message = "مفتاح التوقيع غير متاح."; return o; }
                string file;
                try { file = Package(definitionPath, releaseKeyXml); }
                catch (InvalidOperationException ex) { o.Message = "لم يُوقَّع التعريف:\n" + ex.Message; return o; }
                string error = CheckText(file, releasePublicXml ?? ProgramKeys.Update);
                if (error != null) { o.Message = error; return o; }
                File.WriteAllText(outPath, file, new UTF8Encoding(false));
                o.Ok = true; o.Path = outPath; o.Message = "وُقّع التقرير بمفتاح التوقيع وتحقق منه مفتاح سنبلة العام. يُفتح في سنبلة 1.7.9 فما فوق.";
                return o;
            });
        }

        /// <summary>
        /// The signed package's text for a definition file: the payload exactly as custom-report-sign.ps1 wrote it, signed with
        /// the RELEASE key over "sonbola-report|" + payload, in the {"payload","signature","key":"release"} envelope
        /// (DomainSigning). Throws InvalidOperationException (in Arabic) for what the program would refuse on import.
        /// </summary>
        public static string Package(string definitionPath, string releaseKeyXml)
        {
            string payload = Payload(definitionPath);
            return DomainSigning.Envelope(payload, DomainSigning.Sign(DomainSigning.ReportPrefix, payload, releaseKeyXml));
        }

        /// <summary>The package as the centre wrote it before the two keys (raw payload, no "key"): only for the tests' old files.</summary>
        public static string PackageLegacy(string definitionPath, string privateKeyXml)
        {
            string payload = Payload(definitionPath);
            return LicenceCore.Envelope(payload, LicenceCore.Sign(payload, privateKeyXml));
        }

        /// <summary>The definition as the package's payload: the procedure file read in, the checks, PowerShell 5.1's JSON.</summary>
        public static string Payload(string definitionPath)
        {
            if (!File.Exists(definitionPath)) throw Refuse("الملف غير موجود: " + definitionPath);
            string path = Path.GetFullPath(definitionPath);
            JObject def;
            try { def = Parse(File.ReadAllText(path, Encoding.UTF8)); }
            catch (JsonException ex) { throw Refuse("ملف التعريف ليس JSON صحيحاً: " + ex.Message); }

            // the procedure from its own .sql file when the definition names one (Add-Member -Force: it goes to the end)
            if (def.Property("procedure_file") != null)
            {
                string sqlPath = Path.Combine(Path.GetDirectoryName(path), Text(def["procedure_file"]));
                if (!File.Exists(sqlPath)) throw Refuse("ملف الإجراء غير موجود: " + sqlPath);
                SetLast(def, "procedure", new JValue(File.ReadAllText(sqlPath, Encoding.UTF8)));
                def.Remove("procedure_file");
            }

            // what the program checks again on import - caught here, before the file leaves the office
            if (!Truthy(def["format"])) SetLast(def, "format", new JValue(1));
            // phase 2 (section 0810): a record page is format 2; a definition without "layout" stays format 1 exactly as before
            if (def.Property("layout") != null && Truthy(def["layout"]))
            {
                var layout = def["layout"];
                string kind = Truthy(layout["kind"]) ? Text(layout["kind"]).Trim().ToLowerInvariant() : "table";
                if (kind != "table" && kind != "record") throw Refuse("نوع التخطيط layout.kind يجب أن يكون table أو record (وُجد «" + Text(layout["kind"]) + "»).");
                if (kind == "record")
                {
                    if (Int(def["format"]) < 2) def["format"] = new JValue(2);
                    if (!Truthy(layout["record_key"])) throw Refuse("صفحة السجل تحتاج layout.record_key.");
                    foreach (var list in new[] { "fields", "lines", "totals" })
                        foreach (var x in Items(layout[list]))
                            if (Truthy(x) && !Truthy(x["key"])) throw Refuse("layout." + list + ": كل عنصر يحتاج key.");
                    foreach (var t in Items(layout["totals"]))
                    {
                        if (!Truthy(t) || !Truthy(t["aggregate"])) continue;
                        string a = Text(t["aggregate"]).Trim().ToLowerInvariant();
                        if (a != "sum" && a != "first") throw Refuse("layout.totals: aggregate هو sum أو first (وُجد «" + Text(t["aggregate"]) + "»).");
                    }
                }
            }
            if (Int(def["format"]) > 2) throw Refuse("الصيغة " + Text(def["format"]) + " أحدث مما يقرؤه البرنامج (1 أو 2).");
            if (!Regex.IsMatch(Text(def["code"]), "^[A-Za-z0-9_]{2,60}$", RegexOptions.IgnoreCase))
                throw Refuse("الرمز code: حروف إنجليزية وأرقام و _ فقط، من 2 إلى 60 (وُجد «" + Text(def["code"]) + "»).");
            if (Int(def["version"]) < 1) throw Refuse("الإصدار version يجب أن يكون 1 أو أكثر.");
            if (!Truthy(def["name_ar"]) && !Truthy(def["name_en"])) throw Refuse("يلزم name_ar أو name_en.");
            int category = Int(def["category"]);
            if (category < 74 || category > 82) throw Refuse("التبويب category يجب أن يكون تبويب تقارير من 74 إلى 82 (74 المخزون … 82 المحاسبة).");
            string proc = "custom_rpt_" + Text(def["code"]);
            if (!Truthy(def["procedure"])) throw Refuse("التعريف لا يحمل إجراءً (procedure).");
            string body = Text(def["procedure"]);
            if (!Regex.IsMatch(body, @"(?is)^\s*(--[^\n]*\n\s*|/\*.*?\*/\s*)*CREATE\s+(OR\s+ALTER\s+)?PROC(EDURE)?\s+(\[?dbo\]?\s*\.\s*)?\[?" + Regex.Escape(proc) + @"\]?(\s|\(|$)", RegexOptions.IgnoreCase))
                throw Refuse("الإجراء يجب أن يكون CREATE [OR ALTER] PROCEDURE dbo." + proc);
            if (Regex.IsMatch(body, @"(?im)^\s*GO\s*(--.*)?$", RegexOptions.IgnoreCase)) throw Refuse("الإجراء يجب ألا يحتوي GO.");
            if (!Regex.IsMatch(body, @"(?i)@group_id\b", RegexOptions.IgnoreCase)) throw Refuse("الإجراء يجب أن يأخذ @group_id.");

            var sb = new StringBuilder();
            PsJson(sb, def, 0);
            return sb.ToString();
        }

        /// <summary>Null = the program (1.7.9+) will take the package's signature; else why not.</summary>
        public static string Check(string packagePath, string releasePublicXml = null)
        {
            try { return CheckText(File.ReadAllText(packagePath, Encoding.UTF8), releasePublicXml ?? ProgramKeys.Update); }
            catch (Exception ex) { return "تعذّرت قراءة الملف الموقّع: " + ex.Message; }
        }

        public static string CheckText(string package, string releasePublicXml)
        {
            string why = DomainSigning.VerifyFile(package, DomainSigning.ReportPrefix, releasePublicXml, null);
            return why == null ? null : "لم يُحفظ الملف: برنامج سنبلة سيرفض توقيعه (" + why + ").";
        }

        // ------------------------------------------------------------------ Windows PowerShell 5.1, as the script ran

        static InvalidOperationException Refuse(string why) { return new InvalidOperationException(why); }

        /// <summary>ConvertFrom-Json (JavaScriptSerializer): order kept, "2.0" stays a decimal 2.0, no dates.</summary>
        static JObject Parse(string text)
        {
            using (var r = new JsonTextReader(new StringReader(text)) { FloatParseHandling = FloatParseHandling.Decimal, DateParseHandling = DateParseHandling.None })
            {
                var t = JToken.ReadFrom(r);
                var o = t as JObject;
                if (o == null) throw new JsonReaderException("the definition is not a JSON object");
                return o;
            }
        }

        static void SetLast(JObject o, string name, JToken value)
        {
            o.Remove(name);
            o.Add(name, value);
        }

        static IEnumerable<JToken> Items(JToken t)
        {
            if (t == null || t.Type == JTokenType.Null) return Enumerable.Empty<JToken>();
            return t.Type == JTokenType.Array ? (IEnumerable<JToken>)t : new[] { t };   // @(...) of one value
        }

        /// <summary>PowerShell's truth: missing, null, false, 0, "" and an empty list are false.</summary>
        static bool Truthy(JToken t)
        {
            if (t == null) return false;
            switch (t.Type)
            {
                case JTokenType.Null: case JTokenType.Undefined: return false;
                case JTokenType.Boolean: return (bool)t;
                case JTokenType.Integer: return (long)t != 0;
                case JTokenType.Float: return (decimal)t != 0m;
                case JTokenType.String: return ((string)t).Length > 0;
                case JTokenType.Array: return t.HasValues;
                default: return true;
            }
        }

        static string Text(JToken t)
        {
            if (t == null || t.Type == JTokenType.Null) return "";
            if (t.Type == JTokenType.Boolean) return (bool)t ? "True" : "False";
            if (t.Type == JTokenType.Float) return ((decimal)t).ToString(CultureInfo.InvariantCulture);
            if (t is JValue) return Convert.ToString(((JValue)t).Value, CultureInfo.InvariantCulture);
            return t.ToString(Formatting.None);
        }

        /// <summary>[int]: a number rounded to even, a numeric string parsed; anything else 0.</summary>
        static int Int(JToken t)
        {
            if (t == null) return 0;
            try
            {
                switch (t.Type)
                {
                    case JTokenType.Integer: return checked((int)(long)t);
                    case JTokenType.Float: return (int)Math.Round((decimal)t, MidpointRounding.ToEven);
                    case JTokenType.Boolean: return (bool)t ? 1 : 0;
                    case JTokenType.String:
                        decimal d;
                        string s = ((string)t).Trim();
                        if (s.Length == 0) return 0;
                        if (decimal.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) return (int)Math.Round(d, MidpointRounding.ToEven);
                        throw Refuse("القيمة «" + s + "» ليست رقماً.");
                    default: return 0;
                }
            }
            catch (OverflowException) { throw Refuse("الرقم " + t + " كبير جداً."); }
        }

        /// <summary>ConvertTo-Json -Compress -Depth 8: no spaces, the same escaping as the licence files (LicenceCore.Str).</summary>
        static void PsJson(StringBuilder sb, JToken t, int depth)
        {
            if (depth > 8) throw Refuse("التعريف متداخل أكثر من ثماني مستويات.");
            switch (t.Type)
            {
                case JTokenType.Object:
                    sb.Append('{');
                    bool first = true;
                    foreach (var p in ((JObject)t).Properties())
                    {
                        if (!first) sb.Append(',');
                        first = false;
                        LicenceCore.Str(sb, p.Name); sb.Append(':'); PsJson(sb, p.Value, depth + 1);
                    }
                    sb.Append('}');
                    return;
                case JTokenType.Array:
                    sb.Append('[');
                    int i = 0;
                    foreach (var x in (JArray)t) { if (i++ > 0) sb.Append(','); PsJson(sb, x, depth + 1); }
                    sb.Append(']');
                    return;
                case JTokenType.String: LicenceCore.Str(sb, (string)t); return;
                case JTokenType.Integer: sb.Append(t.ToString(Formatting.None)); return;
                case JTokenType.Float: sb.Append(((decimal)t).ToString(CultureInfo.InvariantCulture)); return;
                case JTokenType.Boolean: sb.Append((bool)t ? "true" : "false"); return;
                case JTokenType.Null: case JTokenType.Undefined: sb.Append("null"); return;
                default: throw Refuse("قيمة غير مدعومة في التعريف: " + t.Type);
            }
        }
    }
}
