using System;
using System.IO;

namespace LicenceIssuer
{
    /// <summary>
    /// Where the centre's two signing keys come from in this run (docs\TWO-KEYS.md):
    /// <list type="bullet">
    /// <item>once <c>sonbola-keys.sonkeys</c> is in the keys folder: ONLY from it, opened with its password once per run
    /// (<see cref="Session"/>); without the password every signing page says «يحتاج كلمة المرور» and the rest of the centre works.</item>
    /// <item>before the migration (no keys file): from the plain files as before - licence-private.xml and
    /// update-signing-private.xml.</item>
    /// </list>
    /// The licence key signs licences; the RELEASE key signs releases, database updates and custom reports. The old
    /// dbpatch-private.xml / custom-reports-private.xml sign nothing any more.
    /// </summary>
    public static class SigningKeys
    {
        public enum Role { Licence, Release }

        /// <summary>The opened keys file of this run, or null.</summary>
        public static KeySession Session { get; private set; }

        public static bool VaultExists { get { return KeyVault.Exists(); } }

        public static bool Unlocked { get { return Session != null && !Session.Closed; } }

        /// <summary>The vault is there but not opened: the page offers «إدخال كلمة المرور».</summary>
        public static bool NeedsPassword { get { return VaultExists && !Unlocked; } }

        public const string NeedsPasswordText = "يحتاج كلمة المرور";

        public static void SetSession(KeySession s)
        {
            if (Session != null && Session != s) Session.Dispose();
            Session = s;
        }

        /// <summary>Drops the keys (the centre's close, or a keys file replaced from the site).</summary>
        public static void Close()
        {
            if (Session != null) Session.Dispose();
            Session = null;
        }

        public static string Title(Role r) { return r == Role.Licence ? KeyVault.LicenceTitle : KeyVault.ReleaseTitle; }

        static string PlainPath(Role r) { return r == Role.Licence ? Keys.LicencePrivate : Keys.UpdateSigningPrivate; }
        static string ProgramPublic(Role r) { return r == Role.Licence ? ProgramKeys.Licence : ProgramKeys.Update; }

        /// <summary>Null = the key is at hand and is the one Sonbola carries; else why not, in Arabic.</summary>
        public static string Why(Role r)
        {
            if (VaultExists)
            {
                if (!Unlocked) return "ملف المفاتيح المشفّر " + NeedsPasswordText + ": أدخلها مرة واحدة لهذه الجلسة.";
                return null;   // opened = already checked against the program's public halves
            }
            string path = PlainPath(r), title = Title(r);
            try
            {
                if (!File.Exists(path)) return title + " غير موجود في مجلد المفاتيح: " + path;
                if (string.IsNullOrEmpty(ProgramPublic(r))) return title + ": نصفه العام غير مسجّل في المركز بعد (ProgramKeys).";
                if (!LicenceCore.MatchesPublic(LicenceCore.ReadKey(path), ProgramPublic(r))) return title + " لا يطابق المفتاح العام الذي يحمله برنامج سنبلة.";
            }
            catch (Exception ex) { return "تعذّرت قراءة " + title + ": " + ex.Message; }
            return null;
        }

        /// <summary>The private key XML to sign with. Throws InvalidOperationException (Arabic) when it is not at hand.</summary>
        public static string Get(Role r)
        {
            string why = Why(r);
            if (why != null) throw new InvalidOperationException(why);
            if (VaultExists) return r == Role.Licence ? Session.LicenceXml : Session.ReleaseXml;
            return LicenceCore.ReadKey(PlainPath(r));
        }

        /// <summary>The nav badge for a section that signs with this key: null when ready.</summary>
        public static string Badge(Role r)
        {
            if (VaultExists) return Unlocked ? null : NeedsPasswordText;
            return Keys.Present(PlainPath(r)) ? null : "يحتاج المفتاح";
        }
    }
}
