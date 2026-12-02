using System;
using System.Text;
using Newtonsoft.Json.Linq;

namespace LicenceIssuer
{
    /// <summary>
    /// ONE KEY, THREE KINDS (docs\TWO-KEYS.md §1, 2026-12-02): the release key signs releases, database updates and custom
    /// reports, so each kind signs a text that starts with its own prefix and a signature made for one kind is never taken
    /// for another:
    /// <list type="table">
    /// <item><term>release</term><description><c>sonbola-release|&lt;version&gt;|&lt;sha256&gt;</c> (ReleaseSigner, unchanged)</description></item>
    /// <item><term>database update</term><description><c>sonbola-dbpatch|</c> + the payload text</description></item>
    /// <item><term>custom report</term><description><c>sonbola-report|</c> + the payload text</description></item>
    /// </list>
    /// UTF-8, RSA-SHA256 PKCS#1 v1.5, base64. A database update / report file signed this way says so with a third field AFTER
    /// payload and signature: <c>{"payload":…,"signature":…,"key":"release"}</c>. A file without "key" is an OLD file: checked with
    /// the old key over the raw payload. Any other value of "key" is refused. The release key never checks a raw payload.
    /// </summary>
    public static class DomainSigning
    {
        public const string DbPatchPrefix = "sonbola-dbpatch|";
        public const string ReportPrefix = "sonbola-report|";
        public const string ReleaseKeyName = "release";

        public static string Sign(string prefix, string payload, string privateKeyXml)
        {
            return LicenceCore.Sign(prefix + payload, privateKeyXml);
        }

        public static bool Verify(string prefix, string payload, string signatureBase64, string publicKeyXml)
        {
            if (string.IsNullOrEmpty(prefix) || string.IsNullOrWhiteSpace(publicKeyXml)) return false;
            return AppVerify.SignatureMatches(prefix + (payload ?? ""), signatureBase64, publicKeyXml);
        }

        /// <summary>{"payload":…,"signature":…,"key":"release"} in the licences' own JSON writer (LicenceCore.Str).</summary>
        public static string Envelope(string payload, string signature)
        {
            var sb = new StringBuilder("{");
            LicenceCore.Str(sb, "payload"); sb.Append(':'); LicenceCore.Str(sb, payload);
            sb.Append(',');
            LicenceCore.Str(sb, "signature"); sb.Append(':'); LicenceCore.Str(sb, signature);
            sb.Append(',');
            LicenceCore.Str(sb, "key"); sb.Append(':'); LicenceCore.Str(sb, ReleaseKeyName);
            return sb.Append('}').ToString();
        }

        /// <summary>
        /// The program's check of a database update / report file (§1): null = accepted, else why not. A new file ("key":"release")
        /// is checked with <paramref name="releasePublic"/> over prefix + payload; an old one (no "key") with
        /// <paramref name="legacyPublic"/> over the raw payload (null = old files are not accepted here).
        /// </summary>
        public static string VerifyFile(string fileText, string prefix, string releasePublic, string legacyPublic)
        {
            JObject f;
            try
            {
                using (var r = new Newtonsoft.Json.JsonTextReader(new System.IO.StringReader(fileText ?? "")) { DateParseHandling = Newtonsoft.Json.DateParseHandling.None })
                    f = JObject.Load(r);
            }
            catch (Exception ex) { return "ليس ملفاً موقّعاً: " + ex.Message; }
            var payload = f["payload"]; var signature = f["signature"]; var key = f.Property("key");
            if (payload == null || payload.Type != JTokenType.String || signature == null || signature.Type != JTokenType.String) return "ليس ملفاً موقّعاً (لا payload أو signature).";
            if (key == null)
            {
                if (string.IsNullOrEmpty(legacyPublic)) return "ملف بالصيغة القديمة (دون key).";
                return AppVerify.SignatureMatches((string)payload, (string)signature, legacyPublic) ? null : "التوقيع لا يطابق المفتاح القديم.";
            }
            if (key.Value.Type != JTokenType.String || (string)key.Value != ReleaseKeyName) return "مفتاح غير معروف في الملف: " + key.Value.ToString();
            return Verify(prefix, (string)payload, (string)signature, releasePublic) ? null : "التوقيع لا يطابق مفتاح التوقيع (release).";
        }
    }
}
