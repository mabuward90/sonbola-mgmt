using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace LicenceIssuer
{
    /// <summary>A refusal of the keys file, in Arabic, ready for the screen.</summary>
    public sealed class KeyVaultException : Exception
    {
        public KeyVaultException(string message) : base(message) { }
    }

    /// <summary>
    /// «مفتاحان في ملف واحد» (docs\TWO-KEYS.md in digital_gate, the owner's decisions of 2026-12-02): the licence key and the release
    /// key in ONE encrypted file, <c>sonbola-keys.sonkeys</c>, kept in the keys folder and on the admin site. The server never sees
    /// the password.
    ///
    /// The file is JSON (UTF-8, no BOM). Its header is readable without the password:
    /// <code>
    /// { "format": "sonbola-keys", "version": 1, "revision": 3, "saved_utc": "2026-12-02T10:00:00Z",
    ///   "keys": [ {"name": "licence", "public_sha256": "…"}, {"name": "release", "public_sha256": "…"} ],
    ///   "kdf": {"name": "PBKDF2-SHA256", "iterations": 600000, "salt": "&lt;16 bytes b64&gt;"},
    ///   "cipher": "AES-256-CBC+HMAC-SHA256", "iv": "&lt;16 bytes b64&gt;", "data": "&lt;b64&gt;", "mac": "&lt;32 bytes b64&gt;" }
    /// </code>
    /// <list type="bullet">
    /// <item>public_sha256 = lower-case hex SHA-256 of the UTF-8 bytes of the key's public half as RSA.ToXmlString(false) writes it
    /// (exactly the program's PublicKeyXml constants), so the header alone says whether the file holds Sonbola's keys.</item>
    /// <item>PBKDF2-SHA256 (Rfc2898DeriveBytes, the file's own iterations and salt) gives 64 bytes: the first 32 the AES-256 key,
    /// the last 32 the HMAC-SHA256 key.</item>
    /// <item>data = AES-256-CBC, PKCS7, of the UTF-8 JSON <c>{"licence": "&lt;private RSAKeyValue&gt;", "release": "&lt;private RSAKeyValue&gt;"}</c>.</item>
    /// <item>mac = HMAC-SHA256 over <see cref="MacInput"/> (encrypt-then-MAC), checked in constant time BEFORE anything is
    /// decrypted. A wrong password and a changed byte give the same answer: <see cref="WrongPasswordOrChanged"/>.</item>
    /// </list>
    /// THE CANONICAL MAC INPUT (<see cref="MacInput"/>): a sequence of fields, each written as a 4-byte big-endian length followed
    /// by its bytes (no separators, so no field can run into the next). In this order: the tag "sonbola-keys-mac/1"; format;
    /// version (decimal); revision (decimal); saved_utc (as written); the number of keys (decimal); for each key in file order
    /// its name then its public_sha256; kdf.name; kdf.iterations (decimal); the salt (raw 16 bytes); cipher; the iv (raw 16 bytes);
    /// data (the raw cipher text). Text is UTF-8, decimals invariant with no sign or leading zeros.
    ///
    /// Iterations: a new file records 600,000 (<see cref="DefaultIterations"/>); reading refuses a file that records fewer than
    /// 100,000 (<see cref="MinimumIterations"/>) or more than 10,000,000 (a file that would hang the centre). The tests lower both
    /// through the internal knobs <see cref="NewFileIterations"/> / <see cref="AcceptedMinimumIterations"/> so they run fast; the
    /// shipped program never changes them, and every file says how many rounds it was made with.
    /// </summary>
    public static class KeyVault
    {
        public const string FormatName = "sonbola-keys";
        public const int FormatVersion = 1;
        public const string KdfName = "PBKDF2-SHA256";
        public const string CipherName = "AES-256-CBC+HMAC-SHA256";
        public const string FileName = "sonbola-keys.sonkeys";
        public const int DefaultIterations = 600000;
        public const int MinimumIterations = 100000;
        public const int MaximumIterations = 10000000;
        public const int MinPasswordLength = 12;
        public const string LicenceName = "licence", ReleaseName = "release";
        public const string WrongPasswordOrChanged = "كلمة المرور خاطئة أو الملف تغيّر";
        const string MacTag = "sonbola-keys-mac/1";

        /// <summary>The rounds a NEW file is made with. Tests only (InternalsVisibleTo); the program never changes it.</summary>
        internal static int NewFileIterations = DefaultIterations;
        /// <summary>The fewest rounds a file may record and still be read. Tests only.</summary>
        internal static int AcceptedMinimumIterations = MinimumIterations;

        /// <summary>The keys file in the keys folder.</summary>
        public static string DefaultPath { get { return Path.Combine(Settings.KeysFolder, FileName); } }

        public static bool Exists(string path = null)
        {
            try { return File.Exists(path ?? DefaultPath); } catch { return false; }
        }

        /// <summary>The public halves a file must hold. The program's own by default; the tests pass their test keys.</summary>
        public sealed class Expected
        {
            public string Licence, Release;
            public static Expected Program { get { return new Expected { Licence = ProgramKeys.Licence, Release = ProgramKeys.Update }; } }
        }

        public sealed class KeyEntry { public string Name, PublicSha256; }

        /// <summary>What is readable without the password.</summary>
        public sealed class Header
        {
            public int Revision;
            public string SavedUtc;
            public List<KeyEntry> Keys = new List<KeyEntry>();
            public int Iterations;
            public byte[] Salt, Iv, Data, Mac;

            public string ShaOf(string name)
            {
                foreach (var k in Keys) if (k.Name == name) return k.PublicSha256;
                return null;
            }
        }

        // ------------------------------------------------------------------ fingerprints

        /// <summary>Lower-case hex SHA-256 of the UTF-8 bytes of a public key's XML, as the header carries it.</summary>
        public static string PublicSha256(string publicKeyXml)
        {
            using (var sha = SHA256.Create()) return Hex(sha.ComputeHash(new UTF8Encoding(false).GetBytes(publicKeyXml ?? "")));
        }

        /// <summary>The fingerprint of a private key's public half.</summary>
        public static string PublicSha256OfPrivate(string privateKeyXml) { return PublicSha256(LicenceCore.PublicXml(privateKeyXml)); }

        /// <summary>The first 8 and last 8 hex characters, for the screen.</summary>
        public static string Short(string sha256)
        {
            if (string.IsNullOrEmpty(sha256) || sha256.Length < 20) return sha256 ?? "";
            return sha256.Substring(0, 8) + "…" + sha256.Substring(sha256.Length - 8);
        }

        public static string Sha256OfText(string text)
        {
            using (var sha = SHA256.Create()) return Hex(sha.ComputeHash(new UTF8Encoding(false).GetBytes(text ?? "")));
        }

        static string Hex(byte[] b)
        {
            var sb = new StringBuilder(b.Length * 2);
            foreach (byte x in b) sb.Append(x.ToString("x2", CultureInfo.InvariantCulture));
            return sb.ToString();
        }

        // ------------------------------------------------------------------ the header

        /// <summary>Parses the header (no password). Throws <see cref="KeyVaultException"/> for anything that is not a keys file.</summary>
        public static Header ReadHeader(string text)
        {
            JObject o;
            try
            {
                using (var r = new JsonTextReader(new StringReader(text ?? "")) { DateParseHandling = DateParseHandling.None, FloatParseHandling = FloatParseHandling.Decimal })
                    o = JToken.ReadFrom(r) as JObject;
            }
            catch (Exception) { o = null; }
            if (o == null) throw new KeyVaultException("هذا ليس ملف مفاتيح سنبلة (ليس JSON صحيحاً).");
            if (Str(o, "format") != FormatName) throw new KeyVaultException("هذا ليس ملف مفاتيح سنبلة.");
            if (Int(o, "version") != FormatVersion) throw new KeyVaultException("إصدار ملف المفاتيح غير معروف لهذا المركز. حدّث مركز الإدارة.");
            if (Str(o, "cipher") != CipherName) throw new KeyVaultException("طريقة تشفير ملف المفاتيح غير معروفة.");
            var kdf = o["kdf"] as JObject;
            if (kdf == null || Str(kdf, "name") != KdfName) throw new KeyVaultException("طريقة اشتقاق كلمة المرور في الملف غير معروفة.");

            var h = new Header { Revision = Int(o, "revision"), SavedUtc = Str(o, "saved_utc"), Iterations = Int(kdf, "iterations") };
            if (h.Revision < 1) throw new KeyVaultException("رقم نسخة ملف المفاتيح غير صحيح.");
            if (string.IsNullOrEmpty(h.SavedUtc)) throw new KeyVaultException("ملف المفاتيح لا يحمل تاريخ حفظه.");
            if (h.Iterations < AcceptedMinimumIterations || h.Iterations > MaximumIterations)
                throw new KeyVaultException("عدد دورات كلمة المرور في الملف (" + h.Iterations + ") خارج المقبول: الملف ليس من هذا المركز.");
            h.Salt = B64(kdf, "salt", 16); h.Iv = B64(o, "iv", 16); h.Mac = B64(o, "mac", 32); h.Data = B64(o, "data", -1);
            if (h.Data.Length == 0 || h.Data.Length % 16 != 0) throw new KeyVaultException(WrongPasswordOrChanged);

            var keys = o["keys"] as JArray;
            if (keys == null || keys.Count == 0) throw new KeyVaultException("ملف المفاتيح لا يذكر مفاتيحه.");
            foreach (var t in keys)
            {
                var k = t as JObject;
                if (k == null) throw new KeyVaultException("ملف المفاتيح لا يذكر مفاتيحه.");
                h.Keys.Add(new KeyEntry { Name = Str(k, "name") ?? "", PublicSha256 = Str(k, "public_sha256") ?? "" });
            }
            return h;
        }

        static string Str(JObject o, string name)
        {
            var t = o[name];
            return t != null && t.Type == JTokenType.String ? (string)t : null;
        }
        static int Int(JObject o, string name)
        {
            var t = o[name];
            if (t == null || t.Type != JTokenType.Integer) return -1;
            try { return (int)t; } catch { return -1; }
        }
        static byte[] B64(JObject o, string name, int length)
        {
            string s = Str(o, name);
            byte[] b;
            try { b = Convert.FromBase64String(s ?? "*"); }
            catch (FormatException) { throw new KeyVaultException(WrongPasswordOrChanged); }
            if (length >= 0 && b.Length != length) throw new KeyVaultException(WrongPasswordOrChanged);
            return b;
        }

        /// <summary>The bytes the MAC is computed over (see the class comment for the order).</summary>
        public static byte[] MacInput(Header h)
        {
            using (var ms = new MemoryStream())
            {
                Action<byte[]> put = b =>
                {
                    int n = b.Length;
                    ms.WriteByte((byte)(n >> 24)); ms.WriteByte((byte)(n >> 16)); ms.WriteByte((byte)(n >> 8)); ms.WriteByte((byte)n);
                    ms.Write(b, 0, n);
                };
                var utf8 = new UTF8Encoding(false);
                Action<string> text = s => put(utf8.GetBytes(s ?? ""));
                Action<int> number = i => text(i.ToString(CultureInfo.InvariantCulture));
                text(MacTag);
                text(FormatName);
                number(FormatVersion);
                number(h.Revision);
                text(h.SavedUtc);
                number(h.Keys.Count);
                foreach (var k in h.Keys) { text(k.Name); text(k.PublicSha256); }
                text(KdfName);
                number(h.Iterations);
                put(h.Salt);
                text(CipherName);
                put(h.Iv);
                put(h.Data);
                return ms.ToArray();
            }
        }

        // ------------------------------------------------------------------ writing

        /// <summary>The file's text for a header (mac included). Indented JSON, fixed field order.</summary>
        static string Serialize(Header h)
        {
            var keys = new JArray();
            foreach (var k in h.Keys) keys.Add(new JObject { { "name", k.Name }, { "public_sha256", k.PublicSha256 } });
            var o = new JObject
            {
                { "format", FormatName },
                { "version", FormatVersion },
                { "revision", h.Revision },
                { "saved_utc", h.SavedUtc },
                { "keys", keys },
                { "kdf", new JObject { { "name", KdfName }, { "iterations", h.Iterations }, { "salt", Convert.ToBase64String(h.Salt) } } },
                { "cipher", CipherName },
                { "iv", Convert.ToBase64String(h.Iv) },
                { "data", Convert.ToBase64String(h.Data) },
                { "mac", Convert.ToBase64String(h.Mac) },
            };
            return o.ToString(Formatting.Indented);
        }

        internal static void Derive(string password, byte[] salt, int iterations, out byte[] encKey, out byte[] macKey)
        {
            using (var kdf = new Rfc2898DeriveBytes(password, salt, iterations, HashAlgorithmName.SHA256))
            {
                byte[] all = kdf.GetBytes(64);
                encKey = new byte[32]; macKey = new byte[32];
                Buffer.BlockCopy(all, 0, encKey, 0, 32);
                Buffer.BlockCopy(all, 32, macKey, 0, 32);
                Array.Clear(all, 0, all.Length);
            }
        }

        static byte[] Random(int n)
        {
            var b = new byte[n];
            using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(b);
            return b;
        }

        static void CheckPassword(string password)
        {
            if (password == null || password.Length < MinPasswordLength)
                throw new KeyVaultException("كلمة مرور ملف المفاتيح " + MinPasswordLength + " حرفاً على الأقل.");
        }

        /// <summary>Encrypts the two keys under the derived keys into a complete file text.</summary>
        static string Seal(string licenceXml, string releaseXml, byte[] encKey, byte[] macKey, byte[] salt, int iterations, int revision, DateTime savedUtc)
        {
            var h = new Header
            {
                Revision = revision,
                SavedUtc = savedUtc.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
                Iterations = iterations,
                Salt = salt,
                Iv = Random(16),
            };
            h.Keys.Add(new KeyEntry { Name = LicenceName, PublicSha256 = PublicSha256OfPrivate(licenceXml) });
            h.Keys.Add(new KeyEntry { Name = ReleaseName, PublicSha256 = PublicSha256OfPrivate(releaseXml) });

            byte[] plain = new UTF8Encoding(false).GetBytes(new JObject { { LicenceName, licenceXml }, { ReleaseName, releaseXml } }.ToString(Formatting.None));
            try
            {
                using (var aes = Aes.Create())
                {
                    aes.Mode = CipherMode.CBC; aes.Padding = PaddingMode.PKCS7; aes.KeySize = 256;
                    aes.Key = encKey; aes.IV = h.Iv;
                    using (var enc = aes.CreateEncryptor()) h.Data = enc.TransformFinalBlock(plain, 0, plain.Length);
                }
            }
            finally { Array.Clear(plain, 0, plain.Length); }
            using (var hmac = new HMACSHA256(macKey)) h.Mac = hmac.ComputeHash(MacInput(h));
            return Serialize(h);
        }

        /// <summary>Checks a private key: a private RSA key at all, and the half the program carries.</summary>
        static void CheckKey(string privateXml, string expectedPublic, string title)
        {
            if (string.IsNullOrWhiteSpace(privateXml)) throw new KeyVaultException(title + " غير موجود.");
            try
            {
                using (var rsa = new RSACryptoServiceProvider())
                {
                    try { rsa.FromXmlString(privateXml); if (rsa.PublicOnly) throw new KeyVaultException(title + ": هذا مفتاح عام، وليس المفتاح الخاص."); }
                    finally { rsa.PersistKeyInCsp = false; }
                }
            }
            catch (KeyVaultException) { throw; }
            catch (Exception) { throw new KeyVaultException(title + ": ليس مفتاح RSA صحيحاً."); }
            if (string.IsNullOrEmpty(expectedPublic) || !LicenceCore.MatchesPublic(privateXml, expectedPublic))
                throw new KeyVaultException(title + " لا يطابق المفتاح العام الذي يحمله برنامج سنبلة.");
        }

        public const string LicenceTitle = "مفتاح التراخيص", ReleaseTitle = "مفتاح التوقيع";

        /// <summary>
        /// A new keys file (revision 1 unless told) for two private keys, each checked against the public half the program carries.
        /// </summary>
        public static string Create(string licenceXml, string releaseXml, string password, Expected expected = null, int revision = 1, DateTime? now = null)
        {
            expected = expected ?? Expected.Program;
            CheckPassword(password);
            CheckKey(licenceXml, expected.Licence, LicenceTitle);
            CheckKey(releaseXml, expected.Release, ReleaseTitle);
            if (revision < 1) throw new ArgumentOutOfRangeException("revision");
            byte[] salt = Random(16), encKey, macKey;
            int iterations = NewFileIterations;
            Derive(password, salt, iterations, out encKey, out macKey);
            try { return Seal(licenceXml, releaseXml, encKey, macKey, salt, iterations, revision, now ?? DateTime.UtcNow); }
            finally { Array.Clear(encKey, 0, 32); Array.Clear(macKey, 0, 32); }
        }

        /// <summary>
        /// Opens a keys file with its password: the MAC first (constant time), then the keys, each checked against the header's
        /// fingerprint and against the public half the program carries. Throws <see cref="KeyVaultException"/>.
        /// </summary>
        public static KeySession Open(string text, string password, Expected expected = null, string path = null)
        {
            expected = expected ?? Expected.Program;
            Header h = ReadHeader(text);
            if (string.IsNullOrEmpty(password)) throw new KeyVaultException(WrongPasswordOrChanged);
            byte[] encKey, macKey;
            Derive(password, h.Salt, h.Iterations, out encKey, out macKey);
            bool ok = false;
            try
            {
                byte[] mac;
                using (var hmac = new HMACSHA256(macKey)) mac = hmac.ComputeHash(MacInput(h));
                if (!FixedTimeEquals(mac, h.Mac)) throw new KeyVaultException(WrongPasswordOrChanged);

                byte[] plain;
                try
                {
                    using (var aes = Aes.Create())
                    {
                        aes.Mode = CipherMode.CBC; aes.Padding = PaddingMode.PKCS7; aes.KeySize = 256;
                        aes.Key = encKey; aes.IV = h.Iv;
                        using (var dec = aes.CreateDecryptor()) plain = dec.TransformFinalBlock(h.Data, 0, h.Data.Length);
                    }
                }
                catch (CryptographicException) { throw new KeyVaultException(WrongPasswordOrChanged); }

                string licence, release;
                try
                {
                    var o = JObject.Parse(new UTF8Encoding(false).GetString(plain));
                    licence = (string)o[LicenceName]; release = (string)o[ReleaseName];
                }
                catch (Exception) { throw new KeyVaultException(WrongPasswordOrChanged); }
                finally { Array.Clear(plain, 0, plain.Length); }

                CheckKey(licence, expected.Licence, LicenceTitle);
                CheckKey(release, expected.Release, ReleaseTitle);
                if (h.ShaOf(LicenceName) != PublicSha256OfPrivate(licence) || h.ShaOf(ReleaseName) != PublicSha256OfPrivate(release))
                    throw new KeyVaultException(WrongPasswordOrChanged);

                var s = new KeySession(licence, release, h, encKey, macKey, path);
                ok = true;
                return s;
            }
            finally
            {
                if (!ok) { Array.Clear(encKey, 0, 32); Array.Clear(macKey, 0, 32); }
            }
        }

        /// <summary>Reads the file and opens it.</summary>
        public static KeySession OpenFile(string path, string password, Expected expected = null)
        {
            return Open(File.ReadAllText(path, Encoding.UTF8), password, expected, path);
        }

        /// <summary>The same keys under a new password: a new salt and iv, revision + 1. The session now holds the new keys.</summary>
        public static string ChangePassword(KeySession session, string newPassword, DateTime? now = null)
        {
            if (session == null || session.Closed) throw new KeyVaultException("ملف المفاتيح غير مفتوح.");
            CheckPassword(newPassword);
            byte[] salt = Random(16), encKey, macKey;
            int iterations = NewFileIterations;
            Derive(newPassword, salt, iterations, out encKey, out macKey);
            string text = Seal(session.LicenceXml, session.ReleaseXml, encKey, macKey, salt, iterations, session.Revision + 1, now ?? DateTime.UtcNow);
            session.Rekey(ReadHeader(text), encKey, macKey);
            return text;
        }

        /// <summary>
        /// The same keys and password written again (a new iv), at revision + 1 or at <paramref name="revision"/> when given
        /// (the upload's renumbering after offline saves). The session follows.
        /// </summary>
        public static string Save(KeySession session, int? revision = null, DateTime? now = null)
        {
            if (session == null || session.Closed) throw new KeyVaultException("ملف المفاتيح غير مفتوح.");
            int rev = revision ?? session.Revision + 1;
            if (rev < 1) throw new ArgumentOutOfRangeException("revision");
            string text = Seal(session.LicenceXml, session.ReleaseXml, session.EncKey, session.MacKey, session.Header.Salt, session.Header.Iterations, rev, now ?? DateTime.UtcNow);
            session.Rekey(ReadHeader(text), null, null);
            return text;
        }

        /// <summary>UTF-8 without a BOM, through a temporary file so a crash never leaves half a file.</summary>
        public static void WriteFile(string path, string text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            string tmp = path + ".tmp-" + Guid.NewGuid().ToString("N");
            File.WriteAllText(tmp, text, new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(tmp, path, null);
            else File.Move(tmp, path);
        }

        static bool FixedTimeEquals(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            int diff = 0;
            for (int i = 0; i < a.Length; i++) diff |= a[i] ^ b[i];
            return diff == 0;
        }

        /// <summary>Whether a header's two fingerprints are the program's public halves (no password needed).</summary>
        public static bool HeaderMatches(Header h, Expected expected = null)
        {
            expected = expected ?? Expected.Program;
            return h != null && !string.IsNullOrEmpty(expected.Licence) && !string.IsNullOrEmpty(expected.Release)
                && h.ShaOf(LicenceName) == PublicSha256(expected.Licence) && h.ShaOf(ReleaseName) == PublicSha256(expected.Release);
        }
    }

    /// <summary>
    /// The two private keys of an opened keys file, for this run of the centre only: never written anywhere, dropped on
    /// <see cref="Dispose"/> (the centre's close). The derived AES / HMAC keys are kept so the file can be saved again without
    /// asking the password; they are zeroed on close. (.NET strings cannot be wiped; the references are dropped.)
    /// </summary>
    public sealed class KeySession : IDisposable
    {
        string licence, release;
        internal byte[] EncKey, MacKey;
        public KeyVault.Header Header { get; private set; }
        public string Path { get; internal set; }
        public bool Closed { get; private set; }

        internal KeySession(string licence, string release, KeyVault.Header header, byte[] encKey, byte[] macKey, string path)
        {
            this.licence = licence; this.release = release; Header = header; EncKey = encKey; MacKey = macKey; Path = path;
        }

        public int Revision { get { return Header.Revision; } }

        public string LicenceXml { get { if (Closed) throw new KeyVaultException("ملف المفاتيح مغلق."); return licence; } }
        public string ReleaseXml { get { if (Closed) throw new KeyVaultException("ملف المفاتيح مغلق."); return release; } }

        internal void Rekey(KeyVault.Header header, byte[] encKey, byte[] macKey)
        {
            Header = header;
            if (encKey != null) { Array.Clear(EncKey, 0, EncKey.Length); EncKey = encKey; }
            if (macKey != null) { Array.Clear(MacKey, 0, MacKey.Length); MacKey = macKey; }
        }

        public void Dispose()
        {
            if (Closed) return;
            Closed = true;
            licence = release = null;
            if (EncKey != null) Array.Clear(EncKey, 0, EncKey.Length);
            if (MacKey != null) Array.Clear(MacKey, 0, MacKey.Length);
        }
    }
}
