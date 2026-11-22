using System;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;

namespace LicenceIssuer
{
    /// <summary>The signed payload of a licence file: the fields of Sonbola Desktop's LicenceInfo (system_code\Licence.cs).</summary>
    public sealed class LicenceInfo
    {
        public string licence_id;
        public string customer;
        public string tier = "Standard";
        public int companies = 1;
        public int users = 3;
        public string[] features;
        public string issued;
        public string expires;
        public string[] fingerprints;
        public bool trial;
        public int trial_days = 30;
        public int trial_invoices = 500;
        public string scope;
        public string installation_id;
        public int devices;
        public int branches;
        public bool legacy;
    }

    /// <summary>
    /// The check every licence file passes before it is saved: Sonbola Desktop's Licence.Verify, line for line (the same
    /// Newtonsoft parse, the same RSA-SHA256 over the payload's UTF-8 bytes, the same public key), then a comparison of what the
    /// file says with what was asked.
    ///
    /// 2026-11-18: this used to CALL the desktop's own Licence.Verify through a reference to the whole program (Project 1), which
    /// made the tool 115 MB, built the program with every change of the tool, and loaded a 26 MB exe on every issue. The test
    /// Verify_agrees_with_the_desktops_Licence_Verify runs both on the same files (valid, tampered, wrong key, broken) whenever
    /// Project 1's build is on the PC, so the guarantee - a file this tool saves is a file the program accepts - still holds.
    /// </summary>
    public static class AppVerify
    {
        public static string PublicKeyXml { get { return ProgramKeys.Licence; } }

        /// <summary>Licence.Verify: the payload, or null with the program's own English reason.</summary>
        public static LicenceInfo Verify(string fileJson, out string error) { return Verify(fileJson, PublicKeyXml, out error); }

        public static LicenceInfo Verify(string fileJson, string publicKeyXml, out string error)
        {
            error = null;
            try
            {
                var env = JsonConvert.DeserializeObject<Envelope>(fileJson);
                if (env == null || string.IsNullOrEmpty(env.payload) || string.IsNullOrEmpty(env.signature)) { error = "not a licence file"; return null; }
                using (var rsa = new RSACryptoServiceProvider())
                {
                    try
                    {
                        rsa.FromXmlString(publicKeyXml);
                        bool ok = rsa.VerifyData(Encoding.UTF8.GetBytes(env.payload), CryptoConfig.MapNameToOID("SHA256"), Convert.FromBase64String(env.signature));
                        if (!ok) { error = "signature does not match"; return null; }
                    }
                    finally { rsa.PersistKeyInCsp = false; }
                }
                var info = JsonConvert.DeserializeObject<LicenceInfo>(env.payload);
                if (info == null || string.IsNullOrEmpty(info.licence_id) || string.IsNullOrEmpty(info.expires)) { error = "incomplete licence"; return null; }
                return info;
            }
            catch (Exception ex) { error = ex.Message; return null; }
        }
        private sealed class Envelope { public string payload = null; public string signature = null; }   // filled by Json.NET

        /// <summary>Null = the program accepts the file and it says what was asked; else the reason in Arabic.</summary>
        public static string Check(string fileText, LicenceRequest r)
        {
            string error;
            LicenceInfo info = Verify(fileText, out error);
            if (info == null) return "رفض فحص سنبلة الملف: " + error + ". غالباً المفتاح الخاص ليس مفتاح سنبلة.";
            if (info.licence_id != r.LicenceId) return "رقم الترخيص في الملف لا يطابق.";
            if (info.customer != r.Customer) return "اسم الزبون في الملف لا يطابق.";
            if (info.expires != LicenceCore.Expiry(r)) return "تاريخ الانتهاء في الملف لا يطابق.";
            if (info.trial != (r.Kind == LicenceKind.Trial)) return "نوع التجربة في الملف لا يطابق.";
            if (info.legacy != (r.Kind == LicenceKind.Legacy)) return "علامة الترخيص القديم في الملف لا تطابق.";
            if (info.tier != r.Tier) return "الباقة في الملف لا تطابق.";
            if (r.DatabaseScope)
            {
                if (!string.Equals(info.scope, "database", StringComparison.OrdinalIgnoreCase) || info.installation_id != Guid.Parse(r.InstallationId.Trim()).ToString() || info.devices != r.Devices || info.branches != r.Branches)
                    return "بيانات ترخيص قاعدة البيانات في الملف لا تطابق.";
            }
            else
            {
                var parts = LicenceCore.FingerprintParts(r.Fingerprint);
                if (info.fingerprints == null || info.fingerprints.Length != 3) return "البصمة في الملف ناقصة.";
                for (int i = 0; i < 3; i++) if (info.fingerprints[i] != parts[i]) return "البصمة في الملف لا تطابق.";
            }
            return null;
        }

        /// <summary>RSA-SHA256 over the UTF-8 bytes of <paramref name="payload"/> with a public key: the check the program runs on a
        /// database update or a custom report before it takes it.</summary>
        public static bool SignatureMatches(string payload, string signatureBase64, string publicKeyXml)
        {
            try
            {
                using (var rsa = new RSACryptoServiceProvider())
                {
                    try
                    {
                        rsa.FromXmlString(publicKeyXml);
                        return rsa.VerifyData(Encoding.UTF8.GetBytes(payload ?? ""), CryptoConfig.MapNameToOID("SHA256"), Convert.FromBase64String(signatureBase64 ?? ""));
                    }
                    finally { rsa.PersistKeyInCsp = false; }
                }
            }
            catch { return false; }
        }
    }
}
