using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace LicenceIssuer
{
    /// <summary>
    /// The centre's few settings, in %APPDATA%\SonbolaAdminCenter\settings.txt (key=value, UTF-8). 2026-11-18: ONE keys folder
    /// instead of a path per key (every key file is named inside it), set on the «الإعدادات» page only - the pages themselves no
    /// longer carry path boxes. A key's CONTENTS are never copied, kept or embedded: only where the folder is.
    /// </summary>
    public static class Settings
    {
        public const string DefaultLicencesFolder = @"C:\licences";

        public static string AppDir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SonbolaAdminCenter"); }
        }
        static string FilePath { get { return Path.Combine(AppDir, "settings.txt"); } }
        static string LegacyFilePath { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SonbolaLicenceIssuer", "settings.txt"); } }

        public static string DefaultKeysFolder { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "DigitalGate-keys"); } }
        public static string DefaultQuotesFolder { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "عروض أسعار سنبلة"); } }

        public static string KeysFolder = DefaultKeysFolder;
        public static string Folder = DefaultLicencesFolder;     // licences (.lic) and Licences.csv
        public static string QuotesFolder = DefaultQuotesFolder;
        public static string ToolsFolder = "";                   // "" = found beside the program
        public static string PythonPath = "";                    // "" = found on the PATH
        public static DateTime? LastKeysBackup;
        /// <summary>The admin site's copy of the keys file (docs\TWO-KEYS.md): its address, and what the last sync saw.</summary>
        public static string KeyVaultUrl = KeyVaultClient.DefaultUrl;
        public static DateTime? KeyVaultLastSync;
        public static int? KeyVaultSiteRevision;
        /// <summary>Sonbola's own details as the contracts' first party (filled once on «العقود», kept here): name, reg, address, rep, title, phone, email.</summary>
        public static readonly Dictionary<string, string> Company = new Dictionary<string, string>();
        public static string ContractsFolder { get { return Path.Combine(QuotesFolder, "العقود"); } }

        public static string RegisterPath { get { return Path.Combine(Folder, "Licences.csv"); } }

        public static void Load()
        {
            try
            {
                string path = File.Exists(FilePath) ? FilePath : (File.Exists(LegacyFilePath) ? LegacyFilePath : null);
                if (path == null) return;
                foreach (var line in File.ReadAllLines(path, Encoding.UTF8))
                {
                    int i = line.IndexOf('='); if (i <= 0) continue;
                    string k = line.Substring(0, i).Trim(), v = line.Substring(i + 1).Trim();
                    if (v.Length == 0) continue;
                    if (k.StartsWith("company_", StringComparison.Ordinal)) { Company[k.Substring(8)] = v; continue; }
                    switch (k)
                    {
                        case "keys": KeysFolder = v; break;
                        case "folder": Folder = v; break;
                        case "quotes": QuotesFolder = v; break;
                        case "tools": ToolsFolder = v; break;
                        case "python": PythonPath = v; break;
                        case "keys_backup":
                            DateTime d;
                            if (DateTime.TryParseExact(v, "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) LastKeysBackup = d;
                            break;
                        case "key_vault_url": KeyVaultUrl = v; break;
                        case "key_vault_sync":
                            DateTime ds;
                            if (DateTime.TryParseExact(v, "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out ds)) KeyVaultLastSync = ds;
                            break;
                        case "key_vault_site_revision":
                            int rv;
                            if (int.TryParse(v, NumberStyles.None, CultureInfo.InvariantCulture, out rv)) KeyVaultSiteRevision = rv;
                            break;
                        // the version 1.1 file named each key's path; the folder of the licence key is the keys folder
                        case "key":
                            try { string dir = Path.GetDirectoryName(v); if (Directory.Exists(dir)) KeysFolder = dir; } catch { }
                            break;
                    }
                }
            }
            catch { }
        }

        public static void Save()
        {
            try
            {
                Directory.CreateDirectory(AppDir);
                var lines = new List<string>
                {
                    "keys=" + KeysFolder,
                    "folder=" + Folder,
                    "quotes=" + QuotesFolder,
                    "tools=" + ToolsFolder,
                    "python=" + PythonPath,
                    "keys_backup=" + (LastKeysBackup.HasValue ? LastKeysBackup.Value.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) : ""),
                    "key_vault_url=" + (KeyVaultUrl ?? ""),
                    "key_vault_sync=" + (KeyVaultLastSync.HasValue ? KeyVaultLastSync.Value.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) : ""),
                    "key_vault_site_revision=" + (KeyVaultSiteRevision.HasValue ? KeyVaultSiteRevision.Value.ToString(CultureInfo.InvariantCulture) : ""),
                };
                foreach (var kv in Company) lines.Add("company_" + kv.Key + "=" + (kv.Value ?? "").Replace("\r", " ").Replace("\n", " ").Trim());
                File.WriteAllLines(FilePath, lines, new UTF8Encoding(false));
            }
            catch { }
        }
    }
}
