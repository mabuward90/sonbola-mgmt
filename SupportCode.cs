using System;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace LicenceIssuer
{
    /// <summary>
    /// The built-in administrator's daily code ("superadmin"): the same HMAC as
    /// Project 1\system_code\SupportAccess.cs. THE REFERENCE (owner, 2026-11-18; tools\support-code.ps1 was deleted). The application accepts yesterday's, today's and tomorrow's code.
    /// </summary>
    public static class SupportCode
    {
        /// <summary>Mixed into the date before hashing, so this secret's codes can never be confused with any other use.</summary>
        public const string Purpose = "sonbola-support|";

        /// <summary>
        /// The code for one calendar day: 8 digits. HMAC-SHA256(secret, "sonbola-support|yyyy-MM-dd"), the first
        /// four bytes read as an unsigned big-endian number, modulo 100 000 000, padded to eight digits.
        /// </summary>
        public static string CodeFor(byte[] secret, DateTime day)
        {
            if (secret == null || secret.Length == 0) throw new ArgumentException("the support secret is empty", "secret");
            byte[] message = Encoding.UTF8.GetBytes(Purpose + day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            using (var hmac = new HMACSHA256(secret))
            {
                byte[] h = hmac.ComputeHash(message);
                uint n = ((uint)h[0] << 24) | ((uint)h[1] << 16) | ((uint)h[2] << 8) | h[3];
                return (n % 100000000u).ToString("D8", CultureInfo.InvariantCulture);
            }
        }

        /// <summary>Groups eight digits the way they are read over the phone: "48219307" → "4821 9307".</summary>
        public static string FormatGrouped(string code)
        {
            if (code == null) return "";
            string digits = code.Replace(" ", "").Replace("-", "").Trim();
            if (digits.Length != 8) return code.Trim();
            return digits.Substring(0, 4) + " " + digits.Substring(4);
        }

        /// <summary>
        /// True when the typed password is the code for yesterday, today or tomorrow (spaces and dashes ignored),
        /// matching SupportAccess.Matches.
        /// </summary>
        public static bool Matches(byte[] secret, string password, DateTime today)
        {
            if (secret == null || password == null) return false;
            string typed = password.Replace(" ", "").Replace("-", "").Trim();
            if (typed.Length != 8) return false;
            today = today.Date;
            return typed == CodeFor(secret, today)
                || typed == CodeFor(secret, today.AddDays(-1))
                || typed == CodeFor(secret, today.AddDays(1));
        }

        // ------------------------------------------------------------------ «نسيت كلمة المرور» (docs\PASSWORD-RESET.md, section 2290)
        /// <summary>
        /// The request code as typed or read over the phone: Arabic-Indic and Persian digits become 0-9, spaces, dashes and
        /// no-break spaces go, anything else stays (so a letter makes the code invalid). The same as PasswordReset.cs.
        /// </summary>
        public static string ResetDigits(string text)
        {
            var sb = new StringBuilder();
            foreach (char ch in text ?? "")
            {
                int c = ch;
                if (c >= '0' && c <= '9') sb.Append(ch);
                else if (c >= 0x660 && c <= 0x669) sb.Append((char)('0' + c - 0x660));
                else if (c >= 0x6F0 && c <= 0x6F9) sb.Append((char)('0' + c - 0x6F0));
                else if (ch == ' ' || ch == '-' || c == 0xA0) { }
                else sb.Append(ch);
            }
            return sb.ToString();
        }

        /// <summary>Ten digits whose last is a Luhn check digit (a misheard digit is caught before anything is computed).</summary>
        public static bool ResetCodeValid(string digits)
        {
            if (digits == null || digits.Length != 10) return false;
            foreach (char c in digits) if (c < '0' || c > '9') return false;
            int sum = 0; bool twice = false;
            for (int i = digits.Length - 1; i >= 0; i--)
            {
                int d = digits[i] - '0';
                if (twice) { d *= 2; if (d > 9) d -= 9; }
                sum += d; twice = !twice;
            }
            return sum % 10 == 0;
        }

        /// <summary>
        /// The UNLOCK code for one request code and the user name support verified: HMAC-SHA256(secret,
        /// "sonbola-reset|&lt;ten digits&gt;|&lt;user name, trimmed, lower case&gt;"), cut to eight digits like the daily code.
        /// The same as Project 1\system_code\PasswordReset.cs.
        /// </summary>
        public static string ResetUnlock(byte[] secret, string digits, string userName)
        {
            if (secret == null || secret.Length == 0) throw new ArgumentException("the support secret is empty", "secret");
            if (!ResetCodeValid(digits)) throw new ArgumentException("the request code is not valid", "digits");
            if (string.IsNullOrWhiteSpace(userName)) throw new ArgumentException("the user name is required", "userName");
            byte[] message = Encoding.UTF8.GetBytes("sonbola-reset|" + digits + "|" + userName.Trim().ToLowerInvariant());
            using (var hmac = new HMACSHA256(secret))
            {
                byte[] h = hmac.ComputeHash(message);
                uint n = ((uint)h[0] << 24) | ((uint)h[1] << 16) | ((uint)h[2] << 8) | h[3];
                return (n % 100000000u).ToString("D8", CultureInfo.InvariantCulture);
            }
        }

        /// <summary>
        /// The phone page (it was support-code.ps1 -PhonePage, recorded in Tests\Golden\support): one self-contained HTML file -
        /// SHA-256 and HMAC in plain JavaScript, since a phone's browser may refuse the built-in crypto on a file opened from
        /// storage - that shows the daily code for any day and the unlock code for a request. It CONTAINS THE SECRET.
        /// </summary>
        public static string PhonePage(string secretPath)
        {
            string secret = File.ReadAllText(secretPath, Encoding.UTF8).Trim();
            if (secret.Length == 0) throw new InvalidOperationException("the support secret file is empty: " + secretPath);
            string template;
            using (var s = typeof(SupportCode).Assembly.GetManifestResourceStream("LicenceIssuer.PhonePage.html"))
            using (var r = new StreamReader(s, Encoding.UTF8)) template = r.ReadToEnd();
            // a JavaScript string; a plain secret (letters, digits, dashes) is written exactly as the script wrote it
            string js = secret.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "\\r").Replace("\n", "\\n").Replace("</", "<\\/");
            return template.Replace("\r\n", "\n").Replace("__SECRET__", js);
        }

        /// <summary>Reads and trims the secret file (UTF-8), the same way the program does. The bytes are not stored.</summary>
        public static byte[] ReadSecret(string path)
        {
            string text = File.ReadAllText(path, Encoding.UTF8).Trim();
            if (text.Length == 0) throw new InvalidOperationException("the support secret file is empty: " + path);
            return Encoding.UTF8.GetBytes(text);
        }
    }
}
