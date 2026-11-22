using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace LicenceIssuer
{
    /// <summary>
    /// A signed DATABASE UPDATE for the admin site's «Database updates» page: byte for byte what the deleted tools\dbpatch-sign.ps1
    /// wrote (Tests\Golden\dbpatch, GoldenTests). The payload is {name, min_version, max_version, notes, sql, signed_utc}
    /// as ConvertTo-Json -Compress writes it, signed RSA-SHA256 with dbpatch-private.xml, then checked with the program's own
    /// public key (DbPatches.PublicKeyXml) before the file is written.
    /// </summary>
    public static class DbPatchSigner
    {
        static readonly Regex NameRule = new Regex(@"^\d{4}_[A-Za-z0-9_\-]{1,120}\.sql$");
        static readonly Regex VersionRule = new Regex(@"^\d+\.\d+\.\d+\.\d+$");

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

        /// <summary>Signs, checks with the program's public key, writes. Returns the path written.</summary>
        public static string Sign(Request r, string privateKeyXml)
        {
            string err = Validate(r);
            if (err != null) throw new InvalidOperationException(err);
            string sqlText = File.ReadAllText(r.SqlPath, Encoding.UTF8);
            if (sqlText.Trim().Length == 0) throw new InvalidOperationException("ملف SQL فارغ.");
            string payload = Payload(r, sqlText);
            string signature = LicenceCore.Sign(payload, privateKeyXml);
            if (!AppVerify.SignatureMatches(payload, signature, ProgramKeys.DbPatch))
                throw new InvalidOperationException("لم يُحفظ الملف: برنامج سنبلة سيرفض هذا التوقيع (المفتاح الخاص ليس مفتاح تحديثات سنبلة).");
            string file = LicenceCore.Envelope(payload, signature);
            string outPath = string.IsNullOrWhiteSpace(r.Out) ? DefaultOut(r) : r.Out;
            LicenceCore.Write(outPath, file);
            return outPath;
        }
    }
}
