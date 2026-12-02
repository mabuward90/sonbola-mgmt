using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace LicenceIssuer
{
    /// <summary>A refusal of the admin site's key vault, with its HTTP status and error code and an Arabic sentence.</summary>
    public sealed class KeyVaultApiException : Exception
    {
        public readonly int Status;
        public readonly string Code;
        public readonly int? SiteRevision;   // the 409 conflict's current revision
        public KeyVaultApiException(int status, string code, string message, int? siteRevision = null) : base(message)
        {
            Status = status; Code = code; SiteRevision = siteRevision;
        }
    }

    /// <summary>
    /// The admin site's copy of the keys file (docs\TWO-KEYS.md, «العقد بين المركز والموقع»): one POST with a JSON body carrying
    /// "action" to api/v1/key-vault.php (Settings.KeyVaultUrl). Every action but signin carries "Authorization: Bearer &lt;token&gt;";
    /// the token (15 minutes) lives in this object only. signin needs the owner's Sonbola Admin user, password and two-step code
    /// every time, and the PC's name. The keys file's own password is never sent: the site keeps a file it cannot open.
    /// Only https is spoken, except to this PC itself (the tests' fake site).
    /// </summary>
    public sealed class KeyVaultClient
    {
        public const string DefaultUrl = "https://sonbolasoft.com/api/v1/key-vault.php";
        public readonly string Url;
        string token;
        public DateTime? ExpiresUtc { get; private set; }
        public int TimeoutMs = 30000;

        public KeyVaultClient(string url = null)
        {
            Url = string.IsNullOrWhiteSpace(url) ? (string.IsNullOrWhiteSpace(Settings.KeyVaultUrl) ? DefaultUrl : Settings.KeyVaultUrl) : url.Trim();
            Uri u;
            if (!Uri.TryCreate(Url, UriKind.Absolute, out u)) throw new ArgumentException("عنوان خزنة المفاتيح غير صحيح: " + Url);
            if (u.Scheme != Uri.UriSchemeHttps && !(u.Scheme == Uri.UriSchemeHttp && u.IsLoopback))
                throw new ArgumentException("عنوان خزنة المفاتيح يجب أن يكون https: " + Url);
        }

        public bool SignedIn { get { return token != null && (!ExpiresUtc.HasValue || ExpiresUtc.Value > DateTime.UtcNow.AddSeconds(20)); } }

        public sealed class SiteStatus
        {
            public int Revision;
            public string Sha256, SavedUtc, UploadedUtc, UploadedBy, Device;
            public long Size;
        }

        public sealed class SiteFile { public int Revision; public string Sha256, File; }

        // ------------------------------------------------------------------ the actions

        public void SignIn(string username, string password, string code)
        {
            var o = Post(new JObject { { "action", "signin" }, { "username", username ?? "" }, { "password", password ?? "" }, { "code", (code ?? "").Trim() }, { "device", Environment.MachineName } }, false);
            string t = (string)o["token"];
            if (string.IsNullOrEmpty(t)) throw new KeyVaultApiException(200, "bad_answer", "ردّ الموقع لا يحمل رمز دخول.");
            token = t;
            DateTime exp;
            ExpiresUtc = DateTime.TryParse((string)o["expires_utc"], CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out exp)
                ? exp : DateTime.UtcNow.AddMinutes(15);
        }

        public SiteStatus Status()
        {
            var o = Post(new JObject { { "action", "status" } }, true);
            return new SiteStatus
            {
                Revision = (int?)o["revision"] ?? 0, Sha256 = (string)o["sha256"], Size = (long?)o["size"] ?? 0,
                SavedUtc = (string)o["saved_utc"], UploadedUtc = (string)o["uploaded_utc"], UploadedBy = (string)o["uploaded_by"], Device = (string)o["device"],
            };
        }

        /// <summary>The site's newest file. Its fingerprint is checked against the answer's sha256.</summary>
        public SiteFile Get()
        {
            var o = Post(new JObject { { "action", "get" } }, true);
            var f = new SiteFile { Revision = (int?)o["revision"] ?? 0, Sha256 = (string)o["sha256"], File = (string)o["file"] };
            if (string.IsNullOrEmpty(f.File)) throw new KeyVaultApiException(200, "bad_answer", "ردّ الموقع لا يحمل الملف.");
            if (!string.Equals(KeyVault.Sha256OfText(f.File), (f.Sha256 ?? "").Trim(), StringComparison.OrdinalIgnoreCase))
                throw new KeyVaultApiException(200, "bad_answer", "الملف الذي وصل من الموقع لا يطابق بصمته: لم يُستعمل.");
            return f;
        }

        /// <summary>Uploads a file whose revision is <paramref name="baseRevision"/> + 1. Returns the site's new revision.</summary>
        public int Put(string fileText, int baseRevision)
        {
            var o = Post(new JObject { { "action", "put" }, { "file", fileText }, { "base_revision", baseRevision } }, true);
            int rev = (int?)o["revision"] ?? 0;
            if (!string.Equals((string)o["sha256"] ?? "", KeyVault.Sha256OfText(fileText), StringComparison.OrdinalIgnoreCase))
                throw new KeyVaultApiException(200, "bad_answer", "الموقع حفظ ملفاً لا يطابق بصمة ما رُفع. افحص صفحة «ملف المفاتيح» على الموقع.");
            return rev;
        }

        public void SignOut()
        {
            if (token == null) return;
            try { Post(new JObject { { "action", "signout" } }, true); }
            catch (Exception) { }   // the token runs out on its own
            finally { token = null; ExpiresUtc = null; }
        }

        // ------------------------------------------------------------------ the wire

        JObject Post(JObject body, bool auth)
        {
            if (auth && token == null) throw new KeyVaultApiException(401, "token", Message("token"));
            try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; } catch { }
            var req = (HttpWebRequest)WebRequest.Create(Url);
            req.Method = "POST";
            req.ContentType = "application/json; charset=utf-8";
            req.Accept = "application/json";
            req.UserAgent = "SonbolaAdminCenter/" + typeof(KeyVaultClient).Assembly.GetName().Version;
            req.Timeout = TimeoutMs; req.ReadWriteTimeout = TimeoutMs;
            req.AllowAutoRedirect = false;          // a redirect must never carry the token elsewhere
            if (auth) req.Headers[HttpRequestHeader.Authorization] = "Bearer " + token;
            byte[] data = new UTF8Encoding(false).GetBytes(body.ToString(Formatting.None));
            int status; string text;
            try
            {
                using (var s = req.GetRequestStream()) s.Write(data, 0, data.Length);
                using (var resp = (HttpWebResponse)req.GetResponse()) { status = (int)resp.StatusCode; text = Read(resp); }
            }
            catch (WebException ex)
            {
                var resp = ex.Response as HttpWebResponse;
                if (resp == null) throw new KeyVaultApiException(0, "offline", "تعذّر الوصول إلى موقع الإدارة: " + ex.Message);
                using (resp) { status = (int)resp.StatusCode; text = Read(resp); }
            }
            finally { Array.Clear(data, 0, data.Length); }

            JObject o = null;
            try
            {
                using (var r = new JsonTextReader(new StringReader(text ?? "")) { DateParseHandling = DateParseHandling.None })
                    o = JToken.ReadFrom(r) as JObject;
            }
            catch (Exception) { }
            if (status >= 200 && status < 300 && o != null && (bool?)o["ok"] == true) return o;
            if (status == 401 && auth) { token = null; ExpiresUtc = null; }
            string code = o != null ? (string)o["error"] ?? "" : "";
            if (o == null && status >= 200 && status < 300) code = "bad_answer";
            int? siteRev = o != null ? (int?)o["revision"] : null;
            string msg = Message(code);
            if (msg == null) msg = "رفض موقع الإدارة الطلب (" + status + (code.Length > 0 ? " " + code : "") + ")" + (o != null && o["message"] != null ? ": " + (string)o["message"] : ".");
            if (code == "conflict" && siteRev.HasValue) msg = "رفع جهاز آخر نسخة أحدث إلى الموقع (النسخة " + siteRev.Value + "). نزّلها أولاً، ثم أعد التغيير.";
            if (code == "bad_file" && o != null && o["message"] != null) msg += " " + (string)o["message"];
            throw new KeyVaultApiException(status, code, msg, siteRev);
        }

        static string Read(HttpWebResponse resp)
        {
            using (var s = resp.GetResponseStream())
            using (var r = new StreamReader(s, Encoding.UTF8)) return r.ReadToEnd();
        }

        /// <summary>The site's error codes in Arabic (null = not one of them).</summary>
        public static string Message(string code)
        {
            switch (code)
            {
                case "wrong": return "اسم المستخدم أو كلمة المرور خاطئة.";
                case "code_required": return "اكتب رمز التحقق بخطوتين.";
                case "code_wrong": return "رمز التحقق بخطوتين خاطئ.";
                case "not_allowed": return "هذا الحساب لا يحق له ملف المفاتيح (ليس في key_vault_users على الخادم).";
                case "enrol_two_step": return "فعّل التحقق بخطوتين لحسابك في سنبلة أدمن أولاً (من «حسابي»).";
                case "locked": return "أُوقف الدخول مؤقتاً بعد محاولات خاطئة. حاول بعد قليل.";
                case "not_ready": return "خزنة المفاتيح غير جاهزة على موقع الإدارة بعد.";
                case "token": return "انتهت جلسة الموقع. سجّل الدخول مرة أخرى.";
                case "none": return "لا يوجد ملف مفاتيح على الموقع بعد.";
                case "conflict": return "رفع جهاز آخر نسخة أحدث إلى الموقع. نزّلها أولاً.";
                case "bad_file": return "رفض الموقع الملف (ليس بالصيغة، أو رقم نسخته ليس التالي، أو حجمه أكبر من 64 KB).";
                case "bad_answer": return "ردّ موقع الإدارة غير مفهوم.";
                default: return null;
            }
        }
    }

    /// <summary>
    /// Bringing the keys file and the site's copy together (docs\TWO-KEYS.md, decision 3): the PC's copy works offline and every
    /// change goes up; a new PC takes the site's. The site can never take the owner BACK: a site copy older than the local one is
    /// refused.
    /// </summary>
    public static class KeyVaultSync
    {
        public enum DownloadResult { Written, Replaced, UpToDate, SiteOlderRefused, SameRevisionDiffers, Declined, NoneOnSite }

        public sealed class DownloadOutcome
        {
            public DownloadResult Result;
            public int LocalRevision, SiteRevision;
            public string BackupPath, Message;
        }

        /// <summary>
        /// Takes the site's newest file into <paramref name="localPath"/>: written when there is none here; when the site's is
        /// NEWER, only after <paramref name="confirmReplace"/>(local, site) says yes, the local file kept as
        /// &lt;file&gt;.bak-&lt;local revision&gt;; refused when the site's is older, or the same revision with other bytes.
        /// </summary>
        public static DownloadOutcome Download(KeyVaultClient client, string localPath, Func<int, int, bool> confirmReplace)
        {
            var o = new DownloadOutcome();
            KeyVaultClient.SiteFile site;
            try { site = client.Get(); }
            catch (KeyVaultApiException ex) when (ex.Code == "none") { o.Result = DownloadResult.NoneOnSite; o.Message = ex.Message; return o; }
            KeyVault.Header siteHeader = KeyVault.ReadHeader(site.File);   // a file that is not a keys file is refused here
            o.SiteRevision = siteHeader.Revision;
            if (site.Revision != 0 && site.Revision != siteHeader.Revision)
                throw new KeyVaultException("رقم النسخة في ردّ الموقع (" + site.Revision + ") لا يطابق رقمها داخل الملف (" + siteHeader.Revision + ").");

            if (!File.Exists(localPath))
            {
                KeyVault.WriteFile(localPath, site.File);
                o.Result = DownloadResult.Written;
                o.Message = "نُزّل ملف المفاتيح (النسخة " + o.SiteRevision + ").";
                return o;
            }
            string localText = File.ReadAllText(localPath, Encoding.UTF8);
            int local;
            try { local = KeyVault.ReadHeader(localText).Revision; }
            catch (KeyVaultException) { local = 0; }   // a broken local file: the site's replaces it after the owner's yes
            o.LocalRevision = local;
            if (o.SiteRevision < local)
            {
                o.Result = DownloadResult.SiteOlderRefused;
                o.Message = "نسخة الموقع (" + o.SiteRevision + ") أقدم من نسخة هذا الجهاز (" + local + "): لم تُستبدل. ارفع نسخة هذا الجهاز بدلاً من ذلك.";
                return o;
            }
            if (o.SiteRevision == local)
            {
                bool same = string.Equals(KeyVault.Sha256OfText(localText), KeyVault.Sha256OfText(site.File), StringComparison.Ordinal);
                o.Result = same ? DownloadResult.UpToDate : DownloadResult.SameRevisionDiffers;
                o.Message = same ? "نسخة هذا الجهاز هي نسخة الموقع نفسها (" + local + ")."
                                 : "نسخة الموقع تحمل رقم نسخة هذا الجهاز نفسه (" + local + ") بمحتوى آخر: لم تُستبدل. افحص صفحة «ملف المفاتيح» على الموقع.";
                return o;
            }
            if (confirmReplace == null || !confirmReplace(local, o.SiteRevision)) { o.Result = DownloadResult.Declined; o.Message = "لم يُستبدل ملف هذا الجهاز."; return o; }
            string bak = localPath + ".bak-" + local.ToString(CultureInfo.InvariantCulture);
            for (int i = 2; File.Exists(bak); i++) bak = localPath + ".bak-" + local.ToString(CultureInfo.InvariantCulture) + "-" + i;
            File.Copy(localPath, bak, false);
            KeyVault.WriteFile(localPath, site.File);
            o.Result = DownloadResult.Replaced; o.BackupPath = bak;
            o.Message = "استُبدل ملف هذا الجهاز بنسخة الموقع " + o.SiteRevision + ". النسخة السابقة باقية: " + Path.GetFileName(bak);
            return o;
        }

        public enum UploadResult { Uploaded, UpToDate, SiteNewer, NeedsRenumber }

        public sealed class UploadOutcome
        {
            public UploadResult Result;
            public int LocalRevision, SiteRevision;
            public string Message;
        }

        /// <summary>
        /// Puts the local file up with base_revision = the site's current. The site takes only revision = base + 1:
        /// <list type="bullet">
        /// <item>local = site + 1 → put.</item>
        /// <item>local = site, same bytes → nothing to do.</item>
        /// <item>local ≤ site otherwise → refused: the site has a newer or another copy; download first.</item>
        /// <item>local &gt; site + 1 (changes saved offline) → with an open <paramref name="session"/> the file is written again at
        /// site + 1 (the old one kept as .bak-&lt;revision&gt;) and put; without one: NeedsRenumber.</item>
        /// </list>
        /// A 409 from the site comes back as <see cref="KeyVaultApiException"/> (Code "conflict").
        /// </summary>
        public static UploadOutcome Upload(KeyVaultClient client, string localPath, KeySession session = null)
        {
            var o = new UploadOutcome();
            string text = File.ReadAllText(localPath, Encoding.UTF8);
            o.LocalRevision = KeyVault.ReadHeader(text).Revision;
            var st = client.Status();
            o.SiteRevision = st.Revision;
            if (o.LocalRevision <= st.Revision)
            {
                bool same = o.LocalRevision == st.Revision && string.Equals(KeyVault.Sha256OfText(text), (st.Sha256 ?? "").Trim(), StringComparison.OrdinalIgnoreCase);
                o.Result = same ? UploadResult.UpToDate : UploadResult.SiteNewer;
                o.Message = same ? "نسخة الموقع هي نسخة هذا الجهاز نفسها (" + st.Revision + ")."
                                 : "على الموقع نسخة " + st.Revision + " وعلى هذا الجهاز " + o.LocalRevision + ": نزّل نسخة الموقع أولاً، فلا يُكتب فوقها.";
                return o;
            }
            if (o.LocalRevision > st.Revision + 1)
            {
                if (session == null || session.Closed)
                {
                    o.Result = UploadResult.NeedsRenumber;
                    o.Message = "حُفظت تغييرات على هذا الجهاز دون رفع (النسخة " + o.LocalRevision + "، والموقع " + st.Revision + "). أدخل كلمة مرور ملف المفاتيح ليُعاد ترقيمه ويُرفع.";
                    return o;
                }
                string bak = localPath + ".bak-" + o.LocalRevision.ToString(CultureInfo.InvariantCulture);
                if (!File.Exists(bak)) File.Copy(localPath, bak, false);
                text = KeyVault.Save(session, st.Revision + 1);
                KeyVault.WriteFile(localPath, text);
                o.LocalRevision = st.Revision + 1;
            }
            o.SiteRevision = client.Put(text, st.Revision);
            o.Result = UploadResult.Uploaded;
            o.Message = "رُفع ملف المفاتيح إلى الموقع (النسخة " + o.SiteRevision + ").";
            return o;
        }
    }
}
