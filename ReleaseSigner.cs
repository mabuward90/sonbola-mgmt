using System;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace LicenceIssuer
{
    /// <summary>
    /// THE RELEASE SIGNATURE (2026-11-27, the 1.7.7 audit's first item). Until then the automatic update trusted sonbolasoft.com
    /// alone: version.php named a setup and its SHA-256, and the SYSTEM updater installed whatever matched. Whoever held the
    /// server, the hosting account or the shop's network could hand every customer a program of his own. Now every setup the
    /// program installs carries a signature by update-signing-private.xml, a key that never leaves the owner's PC:
    ///
    ///   canonical text   sonbola-release|&lt;version, four parts&gt;|&lt;sha256, 64 lower-case hex&gt;
    ///   signature        RSA-2048 / SHA-256 / PKCS#1 v1.5 over its UTF-8 bytes, base64 (the licence, database-update and
    ///                    custom-report keys' own method, so the centre makes and checks it with no new machinery)
    ///
    /// The version is INSIDE the text so a genuine older setup cannot be served under a newer number. The program
    /// (Project 1\system_code\AutoUpdate\UpdateSignature.cs) checks it with ProgramKeys.Update before it downloads and again on the
    /// file's own hash right before it runs the setup - as SYSTEM or from the update window - and refuses, and records, anything
    /// unsigned or wrongly signed. installer\build-installer.ps1 runs <c>--sign-release</c> after it compiles the two setups and
    /// stops without the key; the signature goes beside the fingerprint on the admin site's release page, which checks it again
    /// before saving. The .sig file beside the setup is a small JSON: file, version, sha256, signature, signed_utc.
    /// </summary>
    public static class ReleaseSigner
    {
        public const string Prefix = "sonbola-release";
        public const string SigExtension = ".sig";

        public sealed class Result
        {
            public string File, Version, Sha256, Signature;
            public DateTime SignedUtc;
        }

        /// <summary>The version as app_releases.version carries it - four parts ("1.7.8" → "1.7.8.0") - or null when it is no version.</summary>
        public static string NormalizeVersion(string version)
        {
            Version v;
            if (string.IsNullOrWhiteSpace(version) || !System.Version.TryParse(version.Trim(), out v)) return null;
            return new Version(v.Major, v.Minor, Math.Max(0, v.Build), Math.Max(0, v.Revision)).ToString(4);
        }

        /// <summary>64 hex characters, lower case, or null.</summary>
        public static string NormalizeSha256(string sha256)
        {
            if (sha256 == null) return null;
            string s = sha256.Trim().ToLowerInvariant();
            if (s.Length != 64) return null;
            foreach (char c in s)
                if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'))) return null;
            return s;
        }

        /// <summary>What is signed. Throws on a version or a fingerprint that is not one.</summary>
        public static string Canonical(string version, string sha256)
        {
            string v = NormalizeVersion(version), h = NormalizeSha256(sha256);
            if (v == null) throw new ArgumentException("رقم الإصدار يجب أن يكون مثل 1.7.8.0 (أربعة أجزاء، أو ثلاثة فتُكمَل).");
            if (h == null) throw new ArgumentException("البصمة ليست SHA-256 (64 حرفاً سداسياً).");
            return Prefix + "|" + v + "|" + h;
        }

        public static string Sha256Of(string path)
        {
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var sha = SHA256.Create())
            {
                var sb = new StringBuilder(64);
                foreach (byte b in sha.ComputeHash(fs)) sb.Append(b.ToString("x2", CultureInfo.InvariantCulture));
                return sb.ToString();
            }
        }

        /// <summary>
        /// Signs a setup and checks the signature with the program's public key before handing it back: a key that is not the
        /// one Sonbola carries - or a centre whose <see cref="ProgramKeys.Update"/> is still empty - would give a signature every
        /// customer refuses, so it is refused here first (InvalidOperationException).
        /// </summary>
        public static Result Sign(string setupPath, string version, string privateKeyXml, string programPublicKeyXml, DateTime? signedUtc = null)
        {
            if (string.IsNullOrWhiteSpace(setupPath) || !File.Exists(setupPath)) throw new FileNotFoundException("ملف المثبّت غير موجود: " + setupPath);
            string v = NormalizeVersion(version);
            if (v == null) throw new ArgumentException("رقم الإصدار يجب أن يكون مثل 1.7.8.0.");
            string hash = Sha256Of(setupPath);
            string canonical = Canonical(v, hash);
            if (string.IsNullOrWhiteSpace(programPublicKeyXml))
                throw new InvalidOperationException("النصف العام لمفتاح توقيع الإصدارات غير مسجّل في المركز بعد (ProgramKeys.Update): لن يقبل البرنامج هذا التوقيع. أنشئ المفتاح من «المفاتيح» وضع نصفه العام في البرنامج والمركز وموقع الإدارة.");
            string signature = LicenceCore.Sign(canonical, privateKeyXml);
            if (!AppVerify.SignatureMatches(canonical, signature, programPublicKeyXml))
                throw new InvalidOperationException("المفتاح الخاص ليس نصف المفتاح العام الذي يحمله برنامج سنبلة: سيرفض البرنامج هذا التوقيع.");
            return new Result { File = Path.GetFileName(setupPath), Version = v, Sha256 = hash, Signature = signature, SignedUtc = signedUtc ?? DateTime.UtcNow };
        }

        /// <summary>The program's own check, for the tests and the page: true for a genuine signature over this version and fingerprint.</summary>
        public static bool Verify(string version, string sha256, string signatureBase64, string publicKeyXml)
        {
            string v = NormalizeVersion(version), h = NormalizeSha256(sha256);
            if (v == null || h == null || string.IsNullOrWhiteSpace(signatureBase64) || string.IsNullOrWhiteSpace(publicKeyXml)) return false;
            return AppVerify.SignatureMatches(Prefix + "|" + v + "|" + h, signatureBase64.Trim(), publicKeyXml);
        }

        /// <summary>The .sig file's text: one line of JSON in a fixed order, UTF-8 without a BOM (LicenceCore.Write).</summary>
        public static string Json(Result r)
        {
            var sb = new StringBuilder("{");
            Field(sb, "file", r.File, false);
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

        public static string DefaultOut(string setupPath) { return setupPath + SigExtension; }

        /// <summary>Writes the .sig beside the setup (or where asked) and returns its path.</summary>
        public static string Write(Result r, string outPath)
        {
            LicenceCore.Write(outPath, Json(r));
            return outPath;
        }

        // ------------------------------------------------------------------ the command line (installer\build-installer.ps1)

        public static bool IsCommandLine(string[] args)
        {
            return args != null && args.Length > 0 && string.Equals(args[0], "--sign-release", StringComparison.OrdinalIgnoreCase);
        }

        public const string Usage = "SonbolaAdminCenter.exe --sign-release <setup.exe> --version <1.7.8.0> [--out <file.sig>] [--key <update-signing-private.xml>]";

        /// <summary>
        /// <c>--sign-release &lt;setup.exe&gt; --version &lt;v&gt; [--out &lt;path&gt;] [--key &lt;private.xml&gt;]</c>. Exit codes: 0 signed and
        /// written; 2 bad arguments, a missing setup or a version that is none; 3 the private key is not on this PC; 4 the key is not
        /// the program's (or the program's public half is not registered yet) or the signing failed. Nothing secret is printed.
        /// </summary>
        public static int RunCommandLine(string[] args, TextWriter stdout, TextWriter stderr, string programPublicKeyXml)
        {
            string setup = null, version = null, outPath = null, keyPath = null;
            for (int i = 1; i < args.Length; i++)
            {
                string a = args[i];
                string next = i + 1 < args.Length ? args[i + 1] : null;
                if (string.Equals(a, "--version", StringComparison.OrdinalIgnoreCase) && next != null) { version = next; i++; }
                else if (string.Equals(a, "--out", StringComparison.OrdinalIgnoreCase) && next != null) { outPath = next; i++; }
                else if (string.Equals(a, "--key", StringComparison.OrdinalIgnoreCase) && next != null) { keyPath = next; i++; }
                else if (setup == null && !a.StartsWith("--", StringComparison.Ordinal)) setup = a;
                else { stderr.WriteLine("unexpected argument: " + a); stderr.WriteLine(Usage); return 2; }
            }
            if (setup == null || version == null) { stderr.WriteLine(Usage); return 2; }
            if (!File.Exists(setup)) { stderr.WriteLine("setup not found: " + setup); return 2; }
            if (NormalizeVersion(version) == null) { stderr.WriteLine("not a version: " + version); return 2; }
            if (keyPath == null) keyPath = Keys.UpdateSigningPrivate;
            if (!File.Exists(keyPath)) { stderr.WriteLine("release signing key not found: " + keyPath + " (make it in the centre's «المفاتيح»)"); return 3; }
            try
            {
                Result r = Sign(setup, version, LicenceCore.ReadKey(keyPath), programPublicKeyXml);
                string written = Write(r, outPath ?? DefaultOut(setup));
                stdout.WriteLine("signed " + r.File + " " + r.Version + " sha256 " + r.Sha256);
                stdout.WriteLine("signature " + r.Signature);
                stdout.WriteLine("-> " + written);
                return 0;
            }
            catch (InvalidOperationException ex) { stderr.WriteLine("refused: " + ex.Message); return 4; }
            catch (Exception ex) { stderr.WriteLine("signing failed: " + ex.Message); return 4; }
        }
    }
}
