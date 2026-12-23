using System;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace LicenceIssuer
{
    /// <summary>
    /// THE LICENCE FILE IS NOT READABLE (owner, 2026-12-22: «ملف التفعيل شفّره أو غيّر تكويده، مش حابب يكون مقروء»). The signed text of
    /// LicenceCore.Build is unchanged (the golden files, the signature, what the customer's database keeps); only how it is written
    /// to the .lic file differs, by the version the customer's own message names:
    ///   - 1.7.9 and later: SEALED - AES-256-CBC + HMAC-SHA256 under a key both sides derive, Base64 under the line
    ///     «SONBOLA-LICENCE-2» (the program's reader: system_code\Licence.cs Seal / Unseal - change the two together);
    ///   - an older version, or none named: RE-CODED - the same JSON with every character of the payload written as \uXXXX, which
    ///     every program since the first licence reads as it is.
    /// It hides the words only; what stops an invented or changed licence is the RSA signature.
    /// </summary>
    public static class LicenceSeal
    {
        public const string Mark = "SONBOLA-LICENCE-2";
        /// <summary>The first program that opens a sealed file.</summary>
        public static readonly Version SealedSince = new Version(1, 7, 9);

        /// <summary>The program's version in the customer's message («الإصدار: 1.7.8.0» / «Version: 1.7.8.0»); null = none.</summary>
        public static Version VersionIn(string message)
        {
            Match m = Regex.Match(message ?? "", @"(?:الإصدار|Version)\s*[:：]\s*(\d+(?:\.\d+){1,3})", RegexOptions.IgnoreCase);
            Version v;
            return m.Success && Version.TryParse(m.Groups[1].Value, out v) ? v : null;
        }

        /// <summary>The file's text for a customer on <paramref name="program"/> (null = not known: the form every program reads).</summary>
        public static string ForProgram(string fileJson, Version program)
        {
            return program != null && program >= SealedSince ? Seal(fileJson) : Recode(fileJson);
        }

        /// <summary>The envelope with its payload as \uXXXX: the same JSON to every reader, nothing to read for a person.</summary>
        public static string Recode(string fileJson)
        {
            var o = Newtonsoft.Json.Linq.JObject.Parse(fileJson);
            var sb = new StringBuilder("{\"payload\":\"");
            foreach (char c in (string)o["payload"]) sb.Append("\\u").Append(((int)c).ToString("x4"));
            return sb.Append("\",\"signature\":\"").Append((string)o["signature"]).Append("\"}").ToString();
        }

        public static string Seal(string fileJson)
        {
            byte[] body;
            using (var aes = Aes.Create())
            {
                aes.Key = Key("enc");
                aes.GenerateIV();
                byte[] plain = Encoding.UTF8.GetBytes(fileJson);
                using (var t = aes.CreateEncryptor())
                {
                    byte[] cipher = t.TransformFinalBlock(plain, 0, plain.Length);
                    body = new byte[16 + cipher.Length];
                    Buffer.BlockCopy(aes.IV, 0, body, 0, 16);
                    Buffer.BlockCopy(cipher, 0, body, 16, cipher.Length);
                }
            }
            var all = new byte[body.Length + 32];
            Buffer.BlockCopy(body, 0, all, 0, body.Length);
            using (var mac = new HMACSHA256(Key("mac"))) Buffer.BlockCopy(mac.ComputeHash(body), 0, all, body.Length, 32);
            return Mark + "\r\n" + Convert.ToBase64String(all, Base64FormattingOptions.InsertLineBreaks) + "\r\n";
        }

        /// <summary>The signed text of a .lic file, sealed or not; "" for a sealed one that was cut or changed.</summary>
        public static string Unseal(string fileText)
        {
            string text = (fileText ?? "").Trim().TrimStart('\uFEFF');
            if (!text.StartsWith(Mark, StringComparison.Ordinal)) return text;
            try
            {
                byte[] all = Convert.FromBase64String(text.Substring(Mark.Length));
                if (all.Length < 64) return "";
                int n = all.Length - 32;
                using (var mac = new HMACSHA256(Key("mac")))
                {
                    byte[] tag = mac.ComputeHash(all, 0, n);
                    int diff = 0;
                    for (int i = 0; i < 32; i++) diff |= tag[i] ^ all[n + i];
                    if (diff != 0) return "";
                }
                using (var aes = Aes.Create())
                {
                    aes.Key = Key("enc");
                    var iv = new byte[16];
                    Buffer.BlockCopy(all, 0, iv, 0, 16);
                    aes.IV = iv;
                    using (var t = aes.CreateDecryptor()) return Encoding.UTF8.GetString(t.TransformFinalBlock(all, 16, n - 16));
                }
            }
            catch (FormatException) { return ""; }
            catch (CryptographicException) { return ""; }
        }

        private static byte[] Key(string part)
        {
            using (var sha = SHA256.Create()) return sha.ComputeHash(Encoding.UTF8.GetBytes("sonbola-licence-seal|2|" + part));
        }
    }
}
