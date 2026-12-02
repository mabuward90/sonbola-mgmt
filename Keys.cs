using System.IO;

namespace LicenceIssuer
{
    /// <summary>
    /// The owner's key files, all inside one folder (Settings.KeysFolder, %USERPROFILE%\DigitalGate-keys by default). The centre
    /// never copies, embeds or displays a key's CONTENTS: a private key is read only to sign or to compare its public half, and
    /// the support secret only long enough to compute an HMAC.
    /// </summary>
    public static class Keys
    {
        public static string Folder { get { return Settings.KeysFolder; } }

        public static string LicencePrivate { get { return Path.Combine(Folder, "licence-private.xml"); } }
        public static string SupportSecret { get { return Path.Combine(Folder, "support-secret.txt"); } }
        /// <summary>RETIRED 2026-12-02 (docs/TWO-KEYS.md): the release key signs database updates and custom reports; these two sign nothing.</summary>
        public static string DbPatchPrivate { get { return Path.Combine(Folder, "dbpatch-private.xml"); } }
        public static string CustomReportsPrivate { get { return Path.Combine(Folder, "custom-reports-private.xml"); } }
        /// <summary>Signs every release of the program (ReleaseSigner, 2026-11-27), and since 2026-12-02 database updates and custom
        /// reports too. Read only before the migration: afterwards the key is inside sonbola-keys.sonkeys (KeyVault, SigningKeys).</summary>
        public static string UpdateSigningPrivate { get { return Path.Combine(Folder, "update-signing-private.xml"); } }

        public static bool Present(string path)
        {
            try { return !string.IsNullOrWhiteSpace(path) && File.Exists(path); }
            catch { return false; }
        }
    }
}
