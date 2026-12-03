using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace LicenceIssuer
{
    /// <summary>
    /// «الإصلاح السريع» - THE HOTFIX'S SIGNATURE (owner, 2026-12-03; digital_gate docs\AUTO-UPDATE.md). A hotfix is a small package of
    /// the files that changed since a release (Sonbola-Hotfix-&lt;version&gt;.zip, built by installer\build-installer.ps1 -Hotfix) that the
    /// program's SYSTEM task applies while the program is open. It is signed by the RELEASE key, like a release, but over its own text
    /// so neither can pass as the other:
    ///
    ///   canonical text   sonbola-hotfix|&lt;base, three parts&gt;|&lt;version, four parts, the fourth &gt; 0, of that base&gt;|&lt;the zip's sha256&gt;
    ///
    /// The program checks it in Project 1\system_code\AutoUpdate\UpdateSignature.VerifyHotfix before it downloads and again over the
    /// downloaded file's own hash. <c>--sign-hotfix</c> is what the build script runs; the .sig beside the zip is the release's JSON plus
    /// "base".
    /// </summary>
    public static class HotfixSigner
    {
        public const string Prefix = "sonbola-hotfix";

        public sealed class Result
        {
            public string File, Base, Version, Sha256, Signature;
            public DateTime SignedUtc;
        }

        /// <summary>Three parts ("1.7.8"), or null.</summary>
        public static string NormalizeBase(string baseVersion)
        {
            Version v;
            if (string.IsNullOrWhiteSpace(baseVersion) || !System.Version.TryParse(baseVersion.Trim(), out v)) return null;
            return new Version(v.Major, v.Minor, Math.Max(0, v.Build)).ToString(3);
        }

        /// <summary>What is signed. Throws when the base, version or fingerprint is not one, or the version is not a hotfix of that base.</summary>
        public static string Canonical(string baseVersion, string version, string sha256)
        {
            string b = NormalizeBase(baseVersion), v = ReleaseSigner.NormalizeVersion(version), h = ReleaseSigner.NormalizeSha256(sha256);
            if (b == null) throw new ArgumentException("الإصدار الأساس يجب أن يكون مثل 1.7.8.");
            if (v == null) throw new ArgumentException("رقم الإصلاح يجب أن يكون مثل 1.7.8.1.");
            if (h == null) throw new ArgumentException("البصمة ليست SHA-256 (64 حرفاً سداسياً).");
            Version target = System.Version.Parse(v);
            if (target.Revision <= 0 || new Version(target.Major, target.Minor, target.Build).ToString(3) != b)
                throw new ArgumentException("رقم الإصلاح " + v + " ليس إصلاحاً للإصدار " + b + " (يجب أن يكون " + b + ".n و n أكبر من صفر).");
            return Prefix + "|" + b + "|" + v + "|" + h;
        }

        /// <summary>Signs the package and checks the signature with the program's public key before handing it back (InvalidOperationException otherwise).</summary>
        public static Result Sign(string zipPath, string baseVersion, string version, string privateKeyXml, string programPublicKeyXml, DateTime? signedUtc = null)
        {
            if (string.IsNullOrWhiteSpace(zipPath) || !File.Exists(zipPath)) throw new FileNotFoundException("حزمة الإصلاح غير موجودة: " + zipPath);
            string hash = ReleaseSigner.Sha256Of(zipPath);
            string canonical = Canonical(baseVersion, version, hash);
            if (string.IsNullOrWhiteSpace(programPublicKeyXml))
                throw new InvalidOperationException("النصف العام لمفتاح توقيع الإصدارات غير مسجّل في المركز بعد (ProgramKeys.Update): لن يقبل البرنامج هذا التوقيع.");
            string signature = LicenceCore.Sign(canonical, privateKeyXml);
            if (!AppVerify.SignatureMatches(canonical, signature, programPublicKeyXml))
                throw new InvalidOperationException("المفتاح الخاص ليس نصف المفتاح العام الذي يحمله برنامج سنبلة: سيرفض البرنامج هذا التوقيع.");
            return new Result
            {
                File = Path.GetFileName(zipPath), Base = NormalizeBase(baseVersion), Version = ReleaseSigner.NormalizeVersion(version),
                Sha256 = hash, Signature = signature, SignedUtc = signedUtc ?? DateTime.UtcNow,
            };
        }

        /// <summary>True for a genuine signature over this hotfix (the program's own check, for the tests).</summary>
        public static bool Verify(string baseVersion, string version, string sha256, string signatureBase64, string publicKeyXml)
        {
            if (string.IsNullOrWhiteSpace(signatureBase64) || string.IsNullOrWhiteSpace(publicKeyXml)) return false;
            string canonical;
            try { canonical = Canonical(baseVersion, version, sha256); }
            catch (ArgumentException) { return false; }
            return AppVerify.SignatureMatches(canonical, signatureBase64.Trim(), publicKeyXml);
        }

        public static string Json(Result r)
        {
            var sb = new StringBuilder("{");
            Field(sb, "file", r.File, false);
            Field(sb, "base", r.Base, true);
            Field(sb, "version", r.Version, true);
            Field(sb, "sha256", r.Sha256, true);
            Field(sb, "signature", r.Signature, true);
            Field(sb, "signed_utc", r.SignedUtc.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture), true);
            return sb.Append('}').ToString();
        }
        static void Field(StringBuilder sb, string k, string v, bool comma)
        {
            if (comma) sb.Append(',');
            LicenceCore.Str(sb, k); sb.Append(':'); LicenceCore.Str(sb, v ?? "");
        }

        // ------------------------------------------------------------------ the command line (installer\build-installer.ps1 -Hotfix)

        public static bool IsCommandLine(string[] args)
        {
            return args != null && args.Length > 0 && string.Equals(args[0], "--sign-hotfix", StringComparison.OrdinalIgnoreCase);
        }

        public const string Usage = "SonbolaAdminCenter.exe --sign-hotfix <Sonbola-Hotfix-1.7.8.1.zip> --base <1.7.8> --version <1.7.8.1> [--out <file.sig>] [--key <plain private.xml>] [--keys <sonbola-keys.sonkeys>]";

        /// <summary>
        /// <c>--sign-hotfix &lt;zip&gt; --base &lt;b&gt; --version &lt;v&gt; [--out] [--key | --keys]</c>; the key as <see cref="ReleaseSigner.OpenKey"/>. Writes
        /// &lt;zip&gt;.sig. Exit codes as --sign-release: 0 signed; 2 arguments; 3 no key; 4 refused or failed; 5 the password cancelled or wrong.
        /// </summary>
        public static int RunCommandLine(string[] args, TextWriter stdout, TextWriter stderr, string programPublicKeyXml, Func<string, KeySession> unlock = null)
        {
            string zip = null, baseVersion = null, version = null, outPath = null, keyPath = null, vaultPath = null;
            for (int i = 1; i < args.Length; i++)
            {
                string a = args[i];
                string next = i + 1 < args.Length ? args[i + 1] : null;
                if (string.Equals(a, "--base", StringComparison.OrdinalIgnoreCase) && next != null) { baseVersion = next; i++; }
                else if (string.Equals(a, "--version", StringComparison.OrdinalIgnoreCase) && next != null) { version = next; i++; }
                else if (string.Equals(a, "--out", StringComparison.OrdinalIgnoreCase) && next != null) { outPath = next; i++; }
                else if (string.Equals(a, "--key", StringComparison.OrdinalIgnoreCase) && next != null) { keyPath = next; i++; }
                else if (string.Equals(a, "--keys", StringComparison.OrdinalIgnoreCase) && next != null) { vaultPath = next; i++; }
                else if (!a.StartsWith("--", StringComparison.Ordinal) && zip == null) zip = a;
                else { stderr.WriteLine("unexpected argument: " + a); stderr.WriteLine(Usage); return 2; }
            }
            if (zip == null || baseVersion == null || version == null) { stderr.WriteLine(Usage); return 2; }
            if (keyPath != null && vaultPath != null) { stderr.WriteLine("--key and --keys together: give one"); return 2; }
            if (!File.Exists(zip)) { stderr.WriteLine("package not found: " + zip); return 2; }
            try { Canonical(baseVersion, version, new string('0', 64)); }
            catch (ArgumentException ex) { stderr.WriteLine("not a hotfix version: " + ex.Message); return 2; }

            KeySession session = null;
            string privateKey = null;
            try
            {
                int code = ReleaseSigner.OpenKey(keyPath, vaultPath, unlock, stderr, out session, out privateKey);
                if (code != 0) return code;
                Result r = Sign(zip, baseVersion, version, privateKey, programPublicKeyXml);
                string written = outPath ?? zip + ReleaseSigner.SigExtension;
                LicenceCore.Write(written, Json(r));
                stdout.WriteLine("signed " + r.File + " hotfix " + r.Version + " of " + r.Base + " sha256 " + r.Sha256);
                stdout.WriteLine("signature " + r.Signature);
                stdout.WriteLine("-> " + written);
                return 0;
            }
            catch (InvalidOperationException ex) { stderr.WriteLine("refused: " + ex.Message); return 4; }
            catch (Exception ex) { stderr.WriteLine("signing failed: " + ex.Message); return 4; }
            finally { privateKey = null; if (session != null) session.Dispose(); }
        }
    }
}
