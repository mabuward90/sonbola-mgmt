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
        public enum State { Ok, Missing, Mismatch, Unreadable, Present }

        public sealed class Known
        {
            public string File, Title, Purpose, Section;
            public string ProgramPublicKey;   // a private RSA key checked against the program's public half
            public bool Critical;              // losing it stops a section of the centre
        }

        public static readonly Known[] Catalog =
        {
            new Known { File = "licence-private.xml", Title = "مفتاح التراخيص", Purpose = "يوقّع ملفات الترخيص (.lic). بدونه لا تُصدر رخص.", Section = "licences", ProgramPublicKey = ProgramKeys.Licence, Critical = true },
            new Known { File = "support-secret.txt", Title = "سر كود المشرف", Purpose = "يحسب كود superadmin اليومي وكود فك كلمة المرور.", Section = "support-code", Critical = true },
            new Known { File = "custom-reports-private.xml", Title = "مفتاح التقارير الخاصة", Purpose = "يوقّع حزم التقارير الخاصة (.sonrpt).", Section = "reports", ProgramPublicKey = ProgramKeys.CustomReports, Critical = true },
            new Known { File = "dbpatch-private.xml", Title = "مفتاح تحديثات قاعدة البيانات", Purpose = "يوقّع تحديثات قاعدة البيانات التي تُرفع على موقع الإدارة.", Section = "dbpatch", ProgramPublicKey = ProgramKeys.DbPatch, Critical = true },
            // the release signature (2026-11-27): the SYSTEM updater and the update window install only a setup signed with it
            new Known { File = "update-signing-private.xml", Title = "مفتاح توقيع الإصدارات", Purpose = "يوقّع كل إصدار من البرنامج (ملفَي المثبّت). بدونه لا يُبنى إصدار، ولا تثبّت نسخ الزبائن تحديثاً.", Section = "release", ProgramPublicKey = ProgramKeys.Update, Critical = true },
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
                        case State.Present: return "✓ موجود";
                        case State.Mismatch: return "✗ لا يطابق البرنامج";
                        case State.Unreadable: return "✗ تعذّرت قراءته";
                        default: return "✗ غير موجود";
                    }
                }
            }
            public bool Good { get { return State == State.Ok || State == State.Present; } }
        }

        public static Entry Check(Known k, string folder)
        {
            var e = new Entry { Known = k, Name = k.Title, Path = System.IO.Path.Combine(folder, k.File) };
            Fill(e);
            if (e.State == State.Present && k.ProgramPublicKey != null)
            {
                try { e.State = LicenceCore.MatchesPublic(File.ReadAllText(e.Path), k.ProgramPublicKey) ? State.Ok : State.Mismatch; }
                catch { e.State = State.Unreadable; }
            }
            return e;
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
