using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace LicenceIssuer
{
    /// <summary>
    /// Every file in the owner's keys folder (%USERPROFILE%\DigitalGate-keys): what it is for, whether it is there and - for a
    /// private signing key - whether it is the one whose public half Sonbola carries. NOTHING here reads a secret into the
    /// screen: a private key is opened only to compare its public half, and a secret file only for its presence.
    /// </summary>
    public static class KeyInventory
    {
        public enum State { Ok, Missing, Mismatch, Unreadable, Present, InVault }

        public sealed class Known
        {
            public string File, Title, Purpose, Section;
            public string ProgramPublicKey;   // a private RSA key checked against the program's public half
            public bool Critical;              // losing it stops a section of the centre
            public bool Retired;               // an old signing key that signs nothing any more (docs/TWO-KEYS.md)
            public string InVault;             // "licence" / "release": the plain file of a key the keys file now holds
            public bool Vault;                 // the encrypted keys file itself
            public bool RandomSecret;          // a random secret the centre makes when missing (never replaced)
            public string SecretGoes;          // where a new secret must also go
        }

        public static readonly Known[] Catalog =
        {
            // the two keys (docs/TWO-KEYS.md, 2026-12-02): the licence key and the release key in ONE encrypted file, also on the admin site
            new Known { File = KeyVault.FileName, Title = "ملف المفاتيح المشفّر", Purpose = "مفتاح التراخيص ومفتاح التوقيع مشفّرين بكلمة مرور لا يعرفها الخادم. نسخته على موقع الإدارة.", Section = "keys", Vault = true },
            new Known { File = "licence-private.xml", Title = "مفتاح التراخيص (ملف خام)", Purpose = "يوقّع ملفات الترخيص (.lic). بعد الترحيل صار في الملف المشفّر، وينقل المركز هذا الملف إلى مجلد تختاره.", Section = "licences", ProgramPublicKey = ProgramKeys.Licence, Critical = true, InVault = KeyVault.LicenceName },
            new Known { File = "support-secret.txt", Title = "سر كود المشرف", Purpose = "يحسب كود superadmin اليومي وكود فك كلمة المرور.", Section = "support-code", Critical = true },
            // «رمز الفني» (2026-12-02, digital_gate docs/TECHNICIAN-CODE.md): the program and the admin site derive each
            // technician's authenticator secret from it; a new one stops every technician's code until each makes a new QR
            new Known { File = "tech-code-secret.txt", Title = "مفتاح رموز الفنيين", Purpose = "يُبنى داخل البرنامج وعلى موقع الإدارة: منه يُشتق رمز كل فني يدخل كسوبر أدمن برمز تطبيق المصادقة دون إنترنت.", RandomSecret = true,
                SecretGoes = "• يُبنى داخل البرنامج تلقائياً من مجلد المفاتيح (أعد بناء البرنامج)" + "\n" + "• 'tech_code_key' في _support_keys.php لموقع الإدارة (api/v1 والجذر)" },
            // the release signature (2026-11-27): the SYSTEM updater and the update window install only a setup signed with it; since
            // 2026-12-02 it also signs database updates and custom reports (with their own prefixes)
            new Known { File = "update-signing-private.xml", Title = "مفتاح التوقيع (ملف خام)", Purpose = "يوقّع الإصدارات وتحديثات قاعدة البيانات والتقارير الخاصة. بعد الترحيل صار في الملف المشفّر، وينقل المركز هذا الملف إلى مجلد تختاره.", Section = "release", ProgramPublicKey = ProgramKeys.Update, Critical = true, InVault = KeyVault.ReleaseName },
            // retired 2026-12-02: their public halves stay in the program for what was signed before; the centre never signs with them
            new Known { File = "custom-reports-private.xml", Title = "مفتاح التقارير الخاصة (قديم، لا يوقّع)", Purpose = "متوقف: التقارير الخاصة تُوقَّع بمفتاح التوقيع. نصفه العام باقٍ في البرنامج ليقبل الحزم الموقّعة قبل التغيير.", Section = "reports", ProgramPublicKey = ProgramKeys.CustomReports, Retired = true },
            new Known { File = "dbpatch-private.xml", Title = "مفتاح تحديثات قاعدة البيانات (قديم، لا يوقّع)", Purpose = "متوقف: التحديثات تُوقَّع بمفتاح التوقيع. نصفه العام باقٍ في البرنامج وموقع الإدارة ليقبل ما وُقّع قبل التغيير.", Section = "dbpatch", ProgramPublicKey = ProgramKeys.DbPatch, Retired = true },
            new Known { File = "licence-public.xml", Title = "المفتاح العام للتراخيص", Purpose = "النصف العام فقط (موجود داخل البرنامج أيضاً)." },
            new Known { File = "custom-reports-public.xml", Title = "المفتاح العام للتقارير", Purpose = "النصف العام فقط (موجود داخل البرنامج أيضاً)." },
            new Known { File = "dbpatch-public.xml", Title = "المفتاح العام للتحديثات", Purpose = "النصف العام فقط (موجود داخل البرنامج أيضاً)." },
            new Known { File = "update-signing-public.xml", Title = "المفتاح العام لتوقيع الإصدارات", Purpose = "النصف العام فقط (في البرنامج والمركز وموقع الإدارة)." },
            new Known { File = "sonbola-api-key.txt", Title = "مفتاح API لموقع سنبلة", Purpose = "يُبنى داخل البرنامج للاتصال بـ sonbolasoft.com (التحديثات وتقارير الأخطاء)." },
            new Known { File = "openai.txt", Title = "مفتاح OpenAI", Purpose = "لخدمات سنبلة AI." },
            new Known { File = "google-drive-oauth.json", Title = "بيانات Google Drive", Purpose = "للنسخ الاحتياطي إلى Google Drive." },
            new Known { File = "dev-emergency-password.txt", Title = "كلمة طوارئ المطوّر", Purpose = "للطوارئ على أجهزة التطوير." },
            new Known { File = "support-code.html", Title = "صفحة الكود للهاتف", Purpose = "تحتوي السر نفسه: عاملها معاملة المفتاح." },
            new Known { File = Path.Combine("sonbola-support", "update-signing.key"), Title = "مفتاح تحديثات «دعم سنبلة»", Purpose = "يوقّع تحديثات برنامج الدعم عن بُعد." },
            // the technicians sign in with their Sonbola Admin accounts (api-v1.20, 2026-11-18); the old support-team keys
            // (agent-1.txt / agent-2.txt) were removed on 2026-11-22 (owner: «لا داعي له الان اصبح الagent بناء على تسجيل دخول من سنبلة ادمن»)
            new Known { File = Path.Combine("sonbola-support", "_support_keys.php"), Title = "مفاتيح حسابات «دعم سنبلة»", Purpose = "مفتاح دفاتر الفنيين ومفتاح الخادم الوسيط على موقع الإدارة. ضياعه يُضيع دفاتر الفنيين." },
            new Known { File = Path.Combine("sonbola-support", "README.txt"), Title = "ملاحظات مجلد «دعم سنبلة»", Purpose = "شرح ملفات المجلد (لا سرّ فيه)." },
        };

        public sealed class NewKey { public string PrivatePath, PublicPath, PublicXml, Where; }

        /// <summary>
        /// A missing random secret (<see cref="Known.RandomSecret"/>): 32 random bytes as base64, UTF-8 without BOM, made only
        /// where there is none. Returns its path; the secret itself is never shown.
        /// </summary>
        public static string GenerateSecret(string folder, Known k)
        {
            if (!k.RandomSecret) throw new InvalidOperationException("هذا الملف ليس سراً يُنشئه المركز.");
            string path = System.IO.Path.Combine(folder, k.File);
            if (File.Exists(path)) throw new InvalidOperationException("السر موجود مسبقاً ولن يُستبدل: " + path);
            Directory.CreateDirectory(folder);
            byte[] raw = new byte[32];
            using (var rng = System.Security.Cryptography.RandomNumberGenerator.Create()) rng.GetBytes(raw);
            byte[] text = new System.Text.UTF8Encoding(false).GetBytes(Convert.ToBase64String(raw));
            using (var f = new FileStream(path, FileMode.CreateNew, FileAccess.Write)) f.Write(text, 0, text.Length);
            return path;
        }

        /// <summary>Where each signing key's public half lives: the program's constant(s), and the centre's own copy.</summary>
        public static string WhereThePublicHalfGoes(Known k)
        {
            switch (k.File)
            {
                case "licence-private.xml": return @"• PublicKeyXml في Project 1\system_code\Licence.cs" + "\n" + @"• ProgramKeys.Licence في sonbola-mgmt\ProgramKeys.cs";
                case "dbpatch-private.xml": return @"• PublicKeyXml في Project 1\system_code\DbPatches.cs" + "\n" + "• 'db_patch_public_key' في config.php لموقع الإدارة" + "\n" + @"• ProgramKeys.DbPatch في sonbola-mgmt\ProgramKeys.cs";
                case "custom-reports-private.xml": return @"• PublicKeyXml في Project 1\DB\CustomReports.cs" + "\n" + @"• ProgramKeys.CustomReports في sonbola-mgmt\ProgramKeys.cs";
                case "update-signing-private.xml": return @"• PublicKeyXml في Project 1\system_code\AutoUpdate\UpdateSignature.cs" + "\n" + @"• ProgramKeys.Update في sonbola-mgmt\ProgramKeys.cs" + "\n" + "• RELEASE_PUBLIC_KEY في _core.php لموقع الإدارة (أو release_public_key في config.php)";
                default: return "";
            }
        }

        /// <summary>
        /// A new RSA-2048 signing key, as licence-keygen.ps1 / dbpatch-keygen.ps1 made it: &lt;name&gt;-private.xml and
        /// &lt;name&gt;-public.xml (ToXmlString, UTF-8 without BOM). Refuses when the private key is already there.
        /// </summary>
        public static NewKey Generate(string folder, Known k)
        {
            if (k.ProgramPublicKey == null || !k.File.EndsWith("-private.xml", StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("هذا الملف ليس مفتاح توقيع.");
            if (k.Retired) throw new InvalidOperationException("«" + k.Title + "» متوقف: لا يُنشأ مفتاح جديد منه. ما كان يوقّعه يوقّعه مفتاح التوقيع.");
            if (k.InVault != null && File.Exists(System.IO.Path.Combine(folder, KeyVault.FileName)))
                throw new InvalidOperationException("«" + k.Title + "» في ملف المفاتيح المشفّر: لا يُنشأ مفتاح بدله.");
            var n = new NewKey { PrivatePath = System.IO.Path.Combine(folder, k.File) };
            n.PublicPath = n.PrivatePath.Substring(0, n.PrivatePath.Length - "-private.xml".Length) + "-public.xml";
            if (File.Exists(n.PrivatePath)) throw new InvalidOperationException("المفتاح موجود مسبقاً ولن يُستبدل: " + n.PrivatePath);
            Directory.CreateDirectory(folder);
            using (var rsa = new System.Security.Cryptography.RSACryptoServiceProvider(2048))
            {
                rsa.PersistKeyInCsp = false;
                var utf8 = new System.Text.UTF8Encoding(false);
                using (var f = new FileStream(n.PrivatePath, FileMode.CreateNew, FileAccess.Write))
                {
                    byte[] b = utf8.GetBytes(rsa.ToXmlString(true));
                    f.Write(b, 0, b.Length);
                }
                n.PublicXml = rsa.ToXmlString(false);
                File.WriteAllText(n.PublicPath, n.PublicXml, utf8);
            }
            n.Where = WhereThePublicHalfGoes(k);
            return n;
        }

        public sealed class Entry
        {
            public Known Known;               // null = a file the centre does not know
            public string Path, Name;
            public State State;
            public DateTime? Modified;
            public long Size;
            public string StateText
            {
                get
                {
                    switch (State)
                    {
                        case State.Ok: return "✓ مطابق لسنبلة";
                        case State.InVault: return "✓ في الملف المشفّر";
                        case State.Present: return "✓ موجود";
                        case State.Mismatch: return "✗ لا يطابق البرنامج";
                        case State.Unreadable: return "✗ تعذّرت قراءته";
                        default: return "✗ غير موجود";
                    }
                }
            }
            public bool Good { get { return State == State.Ok || State == State.Present || State == State.InVault; } }
            /// <summary>Whether a problem with it stops a section now: a plain key the keys file holds no longer does.</summary>
            public bool CriticalNow;
        }

        public static Entry Check(Known k, string folder)
        {
            var e = new Entry { Known = k, Name = k.Title, Path = System.IO.Path.Combine(folder, k.File) };
            Fill(e);
            bool vault = VaultIn(folder);
            e.CriticalNow = k.Critical && !(vault && k.InVault != null);
            if (k.Vault)
            {
                if (e.State == State.Present)
                {
                    try { e.State = KeyVault.HeaderMatches(KeyVault.ReadHeader(File.ReadAllText(e.Path))) ? State.Ok : State.Mismatch; }
                    catch { e.State = State.Unreadable; }
                }
                return e;
            }
            if (e.State == State.Missing && vault && k.InVault != null) { e.State = State.InVault; return e; }
            if (e.State == State.Present && k.ProgramPublicKey != null)
            {
                try { e.State = LicenceCore.MatchesPublic(File.ReadAllText(e.Path), k.ProgramPublicKey) ? State.Ok : State.Mismatch; }
                catch { e.State = State.Unreadable; }
            }
            return e;
        }

        static bool VaultIn(string folder)
        {
            try { return File.Exists(System.IO.Path.Combine(folder, KeyVault.FileName)); } catch { return false; }
        }

        /// <summary>The four plain private keys the migration leaves behind (decision 3 of docs/TWO-KEYS.md).</summary>
        public static readonly string[] RawPrivateKeys = { "licence-private.xml", "update-signing-private.xml", "dbpatch-private.xml", "custom-reports-private.xml" };

        /// <summary>The plain private keys still in the keys folder.</summary>
        public static List<string> RawKeysPresent(string folder)
        {
            return RawPrivateKeys.Select(f => System.IO.Path.Combine(folder, f)).Where(File.Exists).ToList();
        }

        /// <summary>
        /// Moves the plain private keys out of the keys folder (after a migration that was uploaded and checked, on the owner's yes
        /// each time) into &lt;target&gt;/DigitalGate-raw-keys-yyyy-MM-dd-HHmm: every file is copied and compared byte for byte
        /// BEFORE any is deleted; a target inside the keys folder is refused; nothing is overwritten. Returns the folder made.
        /// </summary>
        public static string MoveRawKeys(string folder, string target, DateTime now)
        {
            var files = RawKeysPresent(folder);
            if (files.Count == 0) throw new InvalidOperationException("لا توجد مفاتيح خام في مجلد المفاتيح.");
            char[] seps = { System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar };
            string full = System.IO.Path.GetFullPath(folder).TrimEnd(seps) + System.IO.Path.DirectorySeparatorChar;
            string to = System.IO.Path.GetFullPath(target).TrimEnd(seps) + System.IO.Path.DirectorySeparatorChar;
            if (to.StartsWith(full, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("اختر مكاناً خارج مجلد المفاتيح نفسه.");
            string dest = System.IO.Path.Combine(target, "DigitalGate-raw-keys-" + now.ToString("yyyy-MM-dd-HHmm", System.Globalization.CultureInfo.InvariantCulture));
            if (Directory.Exists(dest)) throw new IOException("المجلد موجود مسبقاً: " + dest);
            Directory.CreateDirectory(dest);
            foreach (var f in files)
            {
                string copy = System.IO.Path.Combine(dest, System.IO.Path.GetFileName(f));
                File.Copy(f, copy, false);
                if (!File.ReadAllBytes(f).SequenceEqual(File.ReadAllBytes(copy)))
                    throw new IOException("النسخة لا تطابق الأصل: " + copy + ". لم يُحذف شيء.");
            }
            foreach (var f in files) File.Delete(f);
            return dest;
        }

        static void Fill(Entry e)
        {
            try
            {
                if (!File.Exists(e.Path)) { e.State = State.Missing; return; }
                var fi = new FileInfo(e.Path);
                e.State = State.Present; e.Modified = fi.LastWriteTime; e.Size = fi.Length;
            }
            catch { e.State = State.Unreadable; }
        }

        /// <summary>The catalogue in order, then any other file in the folder (by name only).</summary>
        public static List<Entry> Scan(string folder)
        {
            var list = Catalog.Select(k => Check(k, folder)).ToList();
            try
            {
                if (Directory.Exists(folder))
                {
                    var known = new HashSet<string>(Catalog.Select(k => System.IO.Path.GetFullPath(System.IO.Path.Combine(folder, k.File))), StringComparer.OrdinalIgnoreCase);
                    foreach (var f in Directory.GetFiles(folder, "*", SearchOption.AllDirectories))
                    {
                        if (known.Contains(System.IO.Path.GetFullPath(f))) continue;
                        var e = new Entry { Name = f.Substring(folder.TrimEnd('\\').Length + 1), Path = f };
                        Fill(e);
                        list.Add(e);
                    }
                }
            }
            catch { }
            return list;
        }

        /// <summary>
        /// Copies the whole keys folder into &lt;target&gt;\DigitalGate-keys-yyyy-MM-dd-HHmm (a USB stick, say). Nothing is
        /// overwritten. Returns the folder made.
        /// </summary>
        public static string Backup(string folder, string target, DateTime now)
        {
            if (!Directory.Exists(folder)) throw new DirectoryNotFoundException("مجلد المفاتيح غير موجود: " + folder);
            string dest = System.IO.Path.Combine(target, "DigitalGate-keys-" + now.ToString("yyyy-MM-dd-HHmm", System.Globalization.CultureInfo.InvariantCulture));
            if (Directory.Exists(dest)) throw new IOException("النسخة موجودة مسبقاً: " + dest);
            foreach (var f in Directory.GetFiles(folder, "*", SearchOption.AllDirectories))
            {
                string to = System.IO.Path.Combine(dest, f.Substring(folder.TrimEnd('\\').Length + 1));
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(to));
                File.Copy(f, to, false);
            }
            return dest;
        }
    }
}
