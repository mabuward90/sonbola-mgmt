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
        public static string DbPatchPrivate { get { return Path.Combine(Folder, "dbpatch-private.xml"); } }
        public static string CustomReportsPrivate { get { return Path.Combine(Folder, "custom-reports-private.xml"); } }
        /// <summary>Signs every release of the program (ReleaseSigner, 2026-11-27): the SYSTEM updater and the update window install nothing else.</summary>
        public static string UpdateSigningPrivate { get { return Path.Combine(Folder, "update-signing-private.xml"); } }

        public static bool Present(string path)
        {
            try { return !string.IsNullOrWhiteSpace(path) && File.Exists(path); }
            catch { return false; }
        }
    }
}
