using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace LicenceIssuer
{
    /// <summary>
    /// A signed DATABASE UPDATE for the admin site's «Database updates» page. The payload is {name, min_version, max_version, notes,
    /// sql, signed_utc} as ConvertTo-Json -Compress writes it (byte for byte what the deleted tools\dbpatch-sign.ps1 wrote).
    ///
    /// Since the two keys (docs\TWO-KEYS.md, 2026-12-02) it is signed with the RELEASE key over "sonbola-dbpatch|" + payload, and
    /// the file is {"payload":…,"signature":…,"key":"release"} (DomainSigning), checked with the program's release key
    /// (ProgramKeys.Update) before it is written. dbpatch-private.xml signs nothing any more. Copies 1.7.5 to 1.7.8 know only the
    /// old key, so every new update carries min_version 1.7.9.0 at least (<see cref="FirstVersionWithReleaseKey"/>).
    /// </summary>
    public static class DbPatchSigner
    {
        static readonly Regex NameRule = new Regex(@"^\d{4}_[A-Za-z0-9_\-]{1,120}\.sql$");
        static readonly Regex VersionRule = new Regex(@"^\d+\.\d+\.\d+\.\d+$");

        /// <summary>The first program that knows a database update signed with the release key: the lowest min_version written.</summary>
        public const string FirstVersionWithReleaseKey = "1.7.9.0";

        /// <summary>The min_version written: the one entered when it is 1.7.9.0 or higher, else 1.7.9.0.</summary>
        public static string EffectiveMinVersion(string entered)
        {
            string v = (entered ?? "").Trim();
            Version mine, floor = new Version(FirstVersionWithReleaseKey);
            if (v.Length == 0 || !VersionRule.IsMatch(v) || !Version.TryParse(v, out mine) || mine < floor) return FirstVersionWithReleaseKey;
            return v;
        }

        public sealed class Request
        {
            public string SqlPath, Name, MinVersion = "", MaxVersion = "", Notes = "", Out;
            public DateTime? SignedUtc;   // null = now (the tests fix it)
        }

        /// <summary>Null = fine, else an Arabic sentence (the script's checks).</summary>
        public static string Validate(Request r)
        {
            if (string.IsNullOrWhiteSpace(r.SqlPath) || !File.Exists(r.SqlPath)) return "اختر ملف SQL موجوداً.";
            string name = NameOf(r);
            if (!NameRule.IsMatch(name)) return "اسم التحديث يجب أن يكون مثل 0065_what_it_does.sql (أربعة أرقام ثم _ ثم حروف إنجليزية وأرقام).";
            foreach (var v in new[] { r.MinVersion, r.MaxVersion })
                if (!string.IsNullOrWhiteSpace(v) && !VersionRule.IsMatch(v.Trim())) return "رقم الإصدار أربعة أجزاء مثل 1.7.5.0.";
            Version max;
            foreach (var v in new[] { r.MinVersion, r.MaxVersion })
                if (!string.IsNullOrWhiteSpace(v) && !Version.TryParse(v.Trim(), out max)) return "رقم الإصدار أربعة أجزاء مثل 1.7.9.0.";
            if (!string.IsNullOrWhiteSpace(r.MaxVersion) && Version.TryParse(r.MaxVersion.Trim(), out max) && max < new Version(EffectiveMinVersion(r.MinVersion)))
                return "أعلى إصدار أقل من أقل إصدار (" + EffectiveMinVersion(r.MinVersion) + "): لن يطبّقه أي برنامج. التحديثات الموقّعة بمفتاح التوقيع تصل إلى " + FirstVersionWithReleaseKey + " فما فوق.";
            return null;
        }

        public static string NameOf(Request r) { return string.IsNullOrWhiteSpace(r.Name) ? Path.GetFileName(r.SqlPath ?? "") : r.Name.Trim(); }

        public static string DefaultOut(Request r) { return Path.Combine(Path.GetDirectoryName(Path.GetFullPath(r.SqlPath)), NameOf(r) + ".update.json"); }

        public static string Payload(Request r, string sqlText)
        {
            var sb = new StringBuilder("{");
            Field(sb, "name", NameOf(r), false);
            Field(sb, "min_version", (r.MinVersion ?? "").Trim(), true);
            Field(sb, "max_version", (r.MaxVersion ?? "").Trim(), true);
            Field(sb, "notes", r.Notes ?? "", true);
            Field(sb, "sql", sqlText, true);
            Field(sb, "signed_utc", (r.SignedUtc ?? DateTime.UtcNow).ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture), true);
            return sb.Append('}').ToString();
        }
        static void Field(StringBuilder sb, string k, string v, bool comma)
        {
            if (comma) sb.Append(',');
            LicenceCore.Str(sb, k); sb.Append(':'); LicenceCore.Str(sb, v);
        }

        /// <summary>
        /// The whole file for a request: min_version raised to <see cref="FirstVersionWithReleaseKey"/> (the request is updated so
        /// the page shows it), signed with the release key over "sonbola-dbpatch|" + payload, in the "key":"release" envelope.
        /// </summary>
        public static string Build(Request r, string sqlText, string releaseKeyXml)
        {
            r.MinVersion = EffectiveMinVersion(r.MinVersion);
            string payload = Payload(r, sqlText);
            return DomainSigning.Envelope(payload, DomainSigning.Sign(DomainSigning.DbPatchPrefix, payload, releaseKeyXml));
        }

        /// <summary>Null = the program (1.7.9+) takes the file; else why not.</summary>
        public static string Check(string fileText, string releasePublicXml)
        {
            return DomainSigning.VerifyFile(fileText, DomainSigning.DbPatchPrefix, releasePublicXml, null);
        }

        /// <summary>
        /// Signs with the RELEASE key, checks the file with the program's release key (<paramref name="releasePublicXml"/>,
        /// ProgramKeys.Update by default), writes. Returns the path written.
        /// </summary>
        public static string Sign(Request r, string releaseKeyXml, string releasePublicXml = null)
        {
            string err = Validate(r);
            if (err != null) throw new InvalidOperationException(err);
            string sqlText = File.ReadAllText(r.SqlPath, Encoding.UTF8);
            if (sqlText.Trim().Length == 0) throw new InvalidOperationException("ملف SQL فارغ.");
            string file = Build(r, sqlText, releaseKeyXml);
            if (Check(file, releasePublicXml ?? ProgramKeys.Update) != null)
                throw new InvalidOperationException("لم يُحفظ الملف: برنامج سنبلة سيرفض هذا التوقيع (المفتاح الخاص ليس مفتاح التوقيع الذي يحمله البرنامج).");
            string outPath = string.IsNullOrWhiteSpace(r.Out) ? DefaultOut(r) : r.Out;
            LicenceCore.Write(outPath, file);
            return outPath;
        }
    }
}
