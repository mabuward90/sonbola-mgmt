using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace LicenceIssuer.Tests
{
    /// <summary>
    /// «مفتاحان بدل أربعة» (docs\TWO-KEYS.md in digital_gate, 2026-12-02): the encrypted keys file, the domain separation of the
    /// release key, the command line with several setups and the keys file, moving the plain keys out, and the site's key vault
    /// (against a fake server on loopback). Only TEST keys: the Golden test key plays the release key, a key made here the
    /// licence key. The owner's keys folder is never read: Settings.KeysFolder points at a temporary folder for every test.
    /// </summary>
    [TestClass]
    public class TwoKeysTests
    {
        const string Password = "a long test password 1";

        static string Golden(params string[] parts) { return Path.Combine(new[] { AppDomain.CurrentDomain.BaseDirectory, "Golden" }.Concat(parts).ToArray()); }
        static string ReleaseKey { get { return File.ReadAllText(Golden("test-only-key.xml")); } }
        static string ReleasePublic { get { return LicenceCore.PublicXml(ReleaseKey); } }

        static string licenceKey;
        static string LicenceKey
        {
            get
            {
                if (licenceKey == null)
                    using (var rsa = new RSACryptoServiceProvider(2048)) { rsa.PersistKeyInCsp = false; licenceKey = rsa.ToXmlString(true); }
                return licenceKey;
            }
        }
        static KeyVault.Expected Expected { get { return new KeyVault.Expected { Licence = LicenceCore.PublicXml(LicenceKey), Release = ReleasePublic }; } }

        static string OtherKey()
        {
            using (var rsa = new RSACryptoServiceProvider(2048)) { rsa.PersistKeyInCsp = false; return rsa.ToXmlString(true); }
        }

        string folder, savedKeysFolder;
        int savedNew, savedMin;

        [TestInitialize]
        public void Init()
        {
            savedKeysFolder = Settings.KeysFolder; savedNew = KeyVault.NewFileIterations; savedMin = KeyVault.AcceptedMinimumIterations;
            folder = Path.Combine(Path.GetTempPath(), "two-keys-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            Settings.KeysFolder = folder;                 // never the owner's folder
            KeyVault.NewFileIterations = 1000;            // fast; the shipped program writes 600,000
            KeyVault.AcceptedMinimumIterations = 1000;
        }

        [TestCleanup]
        public void Cleanup()
        {
            SigningKeys.Close();
            Settings.KeysFolder = savedKeysFolder; KeyVault.NewFileIterations = savedNew; KeyVault.AcceptedMinimumIterations = savedMin;
            try { Directory.Delete(folder, true); } catch { }
        }

        static string NewVault(int revision = 1) { return KeyVault.Create(LicenceKey, ReleaseKey, Password, Expected, revision, new DateTime(2026, 12, 2, 10, 0, 0, DateTimeKind.Utc)); }

        // ------------------------------------------------------------------ the keys file

        [TestMethod]
        public void Keys_file_round_trip_and_its_header()
        {
            string text = NewVault();
            var h = KeyVault.ReadHeader(text);
            Assert.AreEqual(1, h.Revision);
            Assert.AreEqual(1000, h.Iterations);
            Assert.AreEqual(KeyVault.PublicSha256(Expected.Licence), h.ShaOf("licence"));
            Assert.AreEqual(KeyVault.PublicSha256(ReleasePublic), h.ShaOf("release"));
            Assert.IsTrue(KeyVault.HeaderMatches(h, Expected));
            Assert.IsFalse(KeyVault.HeaderMatches(h, new KeyVault.Expected { Licence = Expected.Licence, Release = LicenceCore.PublicXml(OtherKey()) }));
            Assert.IsFalse(text.Contains("<RSAKeyValue>") || text.Contains("<D>") || text.Contains(Password), "nothing of a key or the password in the file");

            var o = JObject.Parse(text);
            Assert.AreEqual("sonbola-keys", (string)o["format"]);
            Assert.AreEqual(1, (int)o["version"]);
            Assert.AreEqual("PBKDF2-SHA256", (string)o["kdf"]["name"]);
            Assert.AreEqual("AES-256-CBC+HMAC-SHA256", (string)o["cipher"]);
            Assert.AreEqual(16, Convert.FromBase64String((string)o["kdf"]["salt"]).Length);
            Assert.AreEqual(16, Convert.FromBase64String((string)o["iv"]).Length);
            Assert.AreEqual(32, Convert.FromBase64String((string)o["mac"]).Length);

            string path = Path.Combine(folder, KeyVault.FileName);
            KeyVault.WriteFile(path, text);
            byte[] bytes = File.ReadAllBytes(path);
            Assert.IsFalse(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF, "UTF-8 without a BOM");
            using (var s = KeyVault.OpenFile(path, Password, Expected))
            {
                Assert.AreEqual(LicenceKey, s.LicenceXml);
                Assert.AreEqual(ReleaseKey, s.ReleaseXml);
                Assert.AreEqual(1, s.Revision);
                Assert.AreEqual(path, s.Path);
            }
            Assert.AreEqual(KeyVault.DefaultPath, path, "the default path is in the keys folder");
        }

        [TestMethod]
        public void A_wrong_password_or_any_change_to_the_file_is_one_refusal()
        {
            string text = NewVault();
            var e = Assert.ThrowsException<KeyVaultException>(() => KeyVault.Open(text, Password + "x", Expected));
            Assert.AreEqual(KeyVault.WrongPasswordOrChanged, e.Message);
            Assert.AreEqual("كلمة المرور خاطئة أو الملف تغيّر", KeyVault.WrongPasswordOrChanged);
            Assert.ThrowsException<KeyVaultException>(() => KeyVault.Open(text, "", Expected));

            Func<Action<JObject>, string> tampered = change =>
            {
                var o = JObject.Parse(text);
                change(o);
                return o.ToString(Formatting.Indented);
            };
            Func<string, string> flip = b64 => { var b = Convert.FromBase64String(b64); b[b.Length - 1] ^= 1; return Convert.ToBase64String(b); };
            var cases = new Dictionary<string, string>
            {
                { "revision", tampered(o => o["revision"] = 2) },
                { "saved_utc", tampered(o => o["saved_utc"] = "2026-12-03T10:00:00Z") },
                { "key name", tampered(o => o["keys"][0]["name"] = "licencx") },
                { "key fingerprint", tampered(o => o["keys"][1]["public_sha256"] = new string('0', 64)) },
                { "keys order", tampered(o => { var k = (JArray)o["keys"]; var first = k[0]; k.RemoveAt(0); k.Add(first); }) },
                { "iterations", tampered(o => o["kdf"]["iterations"] = 1001) },
                { "salt", tampered(o => o["kdf"]["salt"] = flip((string)o["kdf"]["salt"])) },
                { "iv", tampered(o => o["iv"] = flip((string)o["iv"])) },
                { "data", tampered(o => o["data"] = flip((string)o["data"])) },
                { "mac", tampered(o => o["mac"] = flip((string)o["mac"])) },
            };
            foreach (var c in cases)
            {
                var ex = Assert.ThrowsException<KeyVaultException>(() => KeyVault.Open(c.Value, Password, Expected), c.Key);
                Assert.AreEqual(KeyVault.WrongPasswordOrChanged, ex.Message, c.Key);
            }
            // not a keys file at all / a newer version / too few rounds: refused before any password is tried
            Assert.ThrowsException<KeyVaultException>(() => KeyVault.ReadHeader("{}"));
            Assert.ThrowsException<KeyVaultException>(() => KeyVault.ReadHeader("not json"));
            Assert.ThrowsException<KeyVaultException>(() => KeyVault.ReadHeader(tampered(o => o["version"] = 2)));
            Assert.ThrowsException<KeyVaultException>(() => KeyVault.ReadHeader(tampered(o => o["cipher"] = "AES-128")));
            KeyVault.AcceptedMinimumIterations = KeyVault.MinimumIterations;
            Assert.ThrowsException<KeyVaultException>(() => KeyVault.ReadHeader(text), "1,000 rounds are refused outside the tests");
            Assert.AreEqual(100000, KeyVault.MinimumIterations);
            Assert.AreEqual(600000, KeyVault.DefaultIterations);
        }

        [TestMethod]
        public void The_keys_must_be_the_programs_and_the_password_long_enough()
        {
            Assert.ThrowsException<KeyVaultException>(() => KeyVault.Create(LicenceKey, ReleaseKey, "short pass", Expected), "fewer than 12 characters");
            Assert.AreEqual(12, KeyVault.MinPasswordLength);
            Assert.ThrowsException<KeyVaultException>(() => KeyVault.Create(OtherKey(), ReleaseKey, Password, Expected), "a licence key the program does not carry");
            Assert.ThrowsException<KeyVaultException>(() => KeyVault.Create(LicenceKey, OtherKey(), Password, Expected), "a release key the program does not carry");
            Assert.ThrowsException<KeyVaultException>(() => KeyVault.Create(ReleaseKey, LicenceKey, Password, Expected), "the two keys swapped");
            Assert.ThrowsException<KeyVaultException>(() => KeyVault.Create(LicenceKey, ReleasePublic, Password, Expected), "a public half");
            // a file made for other public keys does not open against these
            string text = NewVault();
            Assert.ThrowsException<KeyVaultException>(() => KeyVault.Open(text, Password, new KeyVault.Expected { Licence = Expected.Licence, Release = LicenceCore.PublicXml(OtherKey()) }));
            // with the program's own keys (the default), a file of test keys does not open
            Assert.ThrowsException<KeyVaultException>(() => KeyVault.Open(text, Password));
        }

        [TestMethod]
        public void Saving_and_changing_the_password_move_the_revision_on()
        {
            string text = NewVault();
            using (var s = KeyVault.Open(text, Password, Expected))
            {
                string saved = KeyVault.Save(s);
                Assert.AreEqual(2, KeyVault.ReadHeader(saved).Revision);
                Assert.AreEqual(2, s.Revision);
                Assert.AreNotEqual(JObject.Parse(text)["iv"].ToString(), JObject.Parse(saved)["iv"].ToString(), "a new iv");
                Assert.AreEqual(JObject.Parse(text)["kdf"]["salt"].ToString(), JObject.Parse(saved)["kdf"]["salt"].ToString(), "the same password, the same salt");
                using (var again = KeyVault.Open(saved, Password, Expected)) Assert.AreEqual(ReleaseKey, again.ReleaseXml);

                string renumbered = KeyVault.Save(s, 7);
                Assert.AreEqual(7, KeyVault.ReadHeader(renumbered).Revision);

                Assert.ThrowsException<KeyVaultException>(() => KeyVault.ChangePassword(s, "too short"));
                const string newPassword = "another long password 2";
                string changed = KeyVault.ChangePassword(s, newPassword);
                var h = KeyVault.ReadHeader(changed);
                Assert.AreEqual(8, h.Revision);
                Assert.AreNotEqual(JObject.Parse(renumbered)["kdf"]["salt"].ToString(), JObject.Parse(changed)["kdf"]["salt"].ToString(), "a new salt");
                Assert.ThrowsException<KeyVaultException>(() => KeyVault.Open(changed, Password, Expected), "the old password no longer opens it");
                using (var n = KeyVault.Open(changed, newPassword, Expected)) Assert.AreEqual(LicenceKey, n.LicenceXml);
                // the session follows the new password: a save after the change opens with it
                using (var n = KeyVault.Open(KeyVault.Save(s), newPassword, Expected)) Assert.AreEqual(9, n.Revision);
            }
            var closed = KeyVault.Open(text, Password, Expected);
            closed.Dispose();
            Assert.IsTrue(closed.Closed);
            Assert.ThrowsException<KeyVaultException>(() => closed.ReleaseXml.ToString());
            Assert.ThrowsException<KeyVaultException>(() => KeyVault.Save(closed));
        }

        [TestMethod]
        public void The_mac_input_is_length_prefixed_in_the_documented_order()
        {
            var h = KeyVault.ReadHeader(NewVault());
            byte[] m = KeyVault.MacInput(h);
            var parts = new List<byte[]>();
            for (int i = 0; i < m.Length;)
            {
                int n = (m[i] << 24) | (m[i + 1] << 16) | (m[i + 2] << 8) | m[i + 3];
                parts.Add(m.Skip(i + 4).Take(n).ToArray()); i += 4 + n;
            }
            Func<int, string> s = i => Encoding.UTF8.GetString(parts[i]);
            Assert.AreEqual(16, parts.Count);
            Assert.AreEqual("sonbola-keys-mac/1", s(0));
            Assert.AreEqual("sonbola-keys", s(1));
            Assert.AreEqual("1", s(2));
            Assert.AreEqual("1", s(3));
            Assert.AreEqual(h.SavedUtc, s(4));
            Assert.AreEqual("2", s(5));
            Assert.AreEqual("licence", s(6)); Assert.AreEqual(h.ShaOf("licence"), s(7));
            Assert.AreEqual("release", s(8)); Assert.AreEqual(h.ShaOf("release"), s(9));
            Assert.AreEqual("PBKDF2-SHA256", s(10));
            Assert.AreEqual("1000", s(11));
            CollectionAssert.AreEqual(h.Salt, parts[12]);
            Assert.AreEqual("AES-256-CBC+HMAC-SHA256", s(13));
            CollectionAssert.AreEqual(h.Iv, parts[14]);
            CollectionAssert.AreEqual(h.Data, parts[15]);
        }

        // ------------------------------------------------------------------ one key, three kinds

        [TestMethod]
        public void A_signature_made_for_one_kind_is_never_taken_for_another()
        {
            const string payload = "{\"name\":\"0999_x.sql\",\"sql\":\"SELECT 1\"}";
            string asPatch = DomainSigning.Sign(DomainSigning.DbPatchPrefix, payload, ReleaseKey);
            string asReport = DomainSigning.Sign(DomainSigning.ReportPrefix, payload, ReleaseKey);
            string raw = LicenceCore.Sign(payload, ReleaseKey);
            Assert.IsTrue(DomainSigning.Verify(DomainSigning.DbPatchPrefix, payload, asPatch, ReleasePublic));
            Assert.IsTrue(DomainSigning.Verify(DomainSigning.ReportPrefix, payload, asReport, ReleasePublic));
            Assert.IsFalse(DomainSigning.Verify(DomainSigning.ReportPrefix, payload, asPatch, ReleasePublic), "an update's signature is not a report's");
            Assert.IsFalse(DomainSigning.Verify(DomainSigning.DbPatchPrefix, payload, asReport, ReleasePublic), "a report's signature is not an update's");
            Assert.IsFalse(DomainSigning.Verify("sonbola-release|", payload, asPatch, ReleasePublic), "nor a release's");
            Assert.IsFalse(DomainSigning.Verify(DomainSigning.DbPatchPrefix, payload, raw, ReleasePublic), "the release key over the raw payload is refused");
            Assert.IsFalse(DomainSigning.Verify(DomainSigning.DbPatchPrefix, payload, DomainSigning.Sign(DomainSigning.DbPatchPrefix, payload, OtherKey()), ReleasePublic), "another key");

            string file = DomainSigning.Envelope(payload, asPatch);
            Assert.AreEqual("{\"payload\":" + JsonConvert.ToString(payload) + ",\"signature\":\"" + asPatch + "\",\"key\":\"release\"}", file);
            Assert.IsNull(DomainSigning.VerifyFile(file, DomainSigning.DbPatchPrefix, ReleasePublic, null));
            Assert.IsNotNull(DomainSigning.VerifyFile(file, DomainSigning.ReportPrefix, ReleasePublic, null), "an update file read as a report");
            Assert.IsNotNull(DomainSigning.VerifyFile(DomainSigning.Envelope(payload, raw), DomainSigning.DbPatchPrefix, ReleasePublic, null), "a raw signature in a new envelope");
            Assert.IsNotNull(DomainSigning.VerifyFile(file.Replace("\"key\":\"release\"", "\"key\":\"licence\""), DomainSigning.DbPatchPrefix, ReleasePublic, ReleasePublic), "an unknown key");
            Assert.IsNotNull(DomainSigning.VerifyFile(file.Replace("\"key\":\"release\"", "\"key\":1"), DomainSigning.DbPatchPrefix, ReleasePublic, ReleasePublic), "a key that is not text");
            string noKey = LicenceCore.Envelope(payload, asPatch);
            Assert.IsNotNull(DomainSigning.VerifyFile(noKey, DomainSigning.DbPatchPrefix, ReleasePublic, ReleasePublic), "the key field removed: checked as an OLD file, raw, and the prefixed signature fails");
            Assert.IsNotNull(DomainSigning.VerifyFile(LicenceCore.Envelope(payload, raw), DomainSigning.DbPatchPrefix, ReleasePublic, null), "old files are not taken when no old key is given");
            Assert.IsNull(DomainSigning.VerifyFile(LicenceCore.Envelope(payload, raw), DomainSigning.DbPatchPrefix, ReleasePublic, ReleasePublic), "an old file with its old key");
            Assert.IsNotNull(DomainSigning.VerifyFile("not json", DomainSigning.DbPatchPrefix, ReleasePublic, null));
            Assert.IsNotNull(DomainSigning.VerifyFile("{\"payload\":1,\"signature\":\"x\",\"key\":\"release\"}", DomainSigning.DbPatchPrefix, ReleasePublic, null));
        }

        [TestMethod]
        public void A_database_update_and_a_report_carry_the_new_envelope_and_the_release_key()
        {
            string sql = Path.Combine(folder, "0999_two_keys.sql");
            File.WriteAllText(sql, "SELECT 1", new UTF8Encoding(false));
            var r = new DbPatchSigner.Request { SqlPath = sql, MinVersion = "1.7.5.0", Out = Path.Combine(folder, "a.update.json") };
            DbPatchSigner.Sign(r, ReleaseKey, ReleasePublic);
            var o = JObject.Parse(File.ReadAllText(r.Out));
            CollectionAssert.AreEqual(new[] { "payload", "signature", "key" }, o.Properties().Select(p => p.Name).ToArray());
            Assert.AreEqual("release", (string)o["key"]);
            StringAssert.Contains((string)o["payload"], "\"min_version\":\"1.7.9.0\"");
            Assert.AreEqual("1.7.9.0", r.MinVersion, "the page shows the version written");
            Assert.IsTrue(DomainSigning.Verify("sonbola-dbpatch|", (string)o["payload"], (string)o["signature"], ReleasePublic));

            var high = new DbPatchSigner.Request { SqlPath = sql, MinVersion = "1.8.0.0", Out = Path.Combine(folder, "b.update.json") };
            DbPatchSigner.Sign(high, ReleaseKey, ReleasePublic);
            StringAssert.Contains((string)JObject.Parse(File.ReadAllText(high.Out))["payload"], "\"min_version\":\"1.8.0.0\"");

            // the default check is the program's own release key: the test key is refused and nothing is written
            var refused = new DbPatchSigner.Request { SqlPath = sql, Out = Path.Combine(folder, "c.update.json") };
            Assert.ThrowsException<InvalidOperationException>(() => DbPatchSigner.Sign(refused, ReleaseKey));
            Assert.IsFalse(File.Exists(refused.Out));

            string def = Golden("reports", "sales_by_customer.json");
            string outPath = Path.Combine(folder, "r.sonrpt");
            var ok = CustomReportSigner.SignAsync(def, outPath, ReleaseKey, ReleasePublic).Result;
            Assert.IsTrue(ok.Ok, ok.Message);
            StringAssert.Contains(ok.Message, "1.7.9");
            Assert.IsNull(CustomReportSigner.Check(outPath, ReleasePublic));
            Assert.IsNotNull(CustomReportSigner.Check(outPath), "the program's own release key does not take a test signature");
            var bad = CustomReportSigner.SignAsync(def, Path.Combine(folder, "s.sonrpt"), ReleaseKey).Result;
            Assert.IsFalse(bad.Ok);
            Assert.IsFalse(File.Exists(Path.Combine(folder, "s.sonrpt")));
        }

        // ------------------------------------------------------------------ SigningKeys and the inventory

        [TestMethod]
        public void Before_the_migration_the_plain_release_key_signs_and_after_it_the_session()
        {
            Assert.IsFalse(SigningKeys.VaultExists);
            Assert.IsNotNull(SigningKeys.Why(SigningKeys.Role.Release), "no key at all");
            Assert.ThrowsException<InvalidOperationException>(() => SigningKeys.Get(SigningKeys.Role.Release));

            KeyVault.WriteFile(KeyVault.DefaultPath, NewVault());
            Assert.IsTrue(SigningKeys.VaultExists);
            Assert.IsTrue(SigningKeys.NeedsPassword);
            StringAssert.Contains(SigningKeys.Why(SigningKeys.Role.Release), SigningKeys.NeedsPasswordText);
            Assert.AreEqual(SigningKeys.NeedsPasswordText, SigningKeys.Badge(SigningKeys.Role.Release));
            Assert.ThrowsException<InvalidOperationException>(() => SigningKeys.Get(SigningKeys.Role.Licence));

            SigningKeys.SetSession(KeyVault.OpenFile(KeyVault.DefaultPath, Password, Expected));
            Assert.IsTrue(SigningKeys.Unlocked);
            Assert.AreEqual(ReleaseKey, SigningKeys.Get(SigningKeys.Role.Release));
            Assert.AreEqual(LicenceKey, SigningKeys.Get(SigningKeys.Role.Licence));
            SigningKeys.Close();
            Assert.IsFalse(SigningKeys.Unlocked);
            Assert.ThrowsException<InvalidOperationException>(() => SigningKeys.Get(SigningKeys.Role.Release));
        }

        [TestMethod]
        public void The_retired_keys_are_listed_as_old_and_the_keys_file_is_in_the_inventory()
        {
            var db = KeyInventory.Catalog.First(x => x.File == "dbpatch-private.xml");
            var rep = KeyInventory.Catalog.First(x => x.File == "custom-reports-private.xml");
            Assert.IsTrue(db.Retired && !db.Critical);
            Assert.IsTrue(rep.Retired && !rep.Critical);
            var vault = KeyInventory.Catalog.FirstOrDefault(x => x.File == KeyVault.FileName);
            Assert.IsNotNull(vault, "the keys file is listed");
            Assert.IsTrue(vault.Vault);
            Assert.IsNotNull(KeyInventory.Catalog.First(x => x.File == "licence-private.xml").InVault);
            Assert.IsNotNull(KeyInventory.Catalog.First(x => x.File == "update-signing-private.xml").InVault);
        }

        [TestMethod]
        public void Moving_the_plain_keys_copies_and_compares_before_deleting()
        {
            foreach (var f in KeyInventory.RawPrivateKeys) File.WriteAllText(Path.Combine(folder, f), "test content of " + f);
            File.WriteAllText(Path.Combine(folder, "support-secret.txt"), "stays");
            Assert.ThrowsException<InvalidOperationException>(() => KeyInventory.MoveRawKeys(folder, folder, DateTime.Now), "into the keys folder itself");
            Assert.ThrowsException<InvalidOperationException>(() => KeyInventory.MoveRawKeys(folder, Path.Combine(folder, "sub"), DateTime.Now), "under it");
            Assert.AreEqual(4, KeyInventory.RawKeysPresent(folder).Count, "nothing moved by a refusal");

            string target = folder + "-out";
            try
            {
                var now = new DateTime(2026, 12, 2, 11, 30, 0);
                string dest = KeyInventory.MoveRawKeys(folder, target, now);
                Assert.AreEqual(Path.Combine(target, "DigitalGate-raw-keys-2026-12-02-1130"), dest);
                foreach (var f in KeyInventory.RawPrivateKeys)
                {
                    Assert.IsFalse(File.Exists(Path.Combine(folder, f)), f + " left the keys folder");
                    Assert.AreEqual("test content of " + f, File.ReadAllText(Path.Combine(dest, f)));
                }
                Assert.IsTrue(File.Exists(Path.Combine(folder, "support-secret.txt")), "only the four private keys move");
                Assert.ThrowsException<InvalidOperationException>(() => KeyInventory.MoveRawKeys(folder, target, now), "nothing left to move");
                File.WriteAllText(Path.Combine(folder, "licence-private.xml"), "again");
                Assert.ThrowsException<IOException>(() => KeyInventory.MoveRawKeys(folder, target, now), "never into a folder that is there");
                Assert.IsTrue(File.Exists(Path.Combine(folder, "licence-private.xml")));
            }
            finally { try { Directory.Delete(target, true); } catch { } }
        }

        // ------------------------------------------------------------------ the command line

        [TestMethod]
        public void Command_line_signs_several_setups_with_the_keys_file()
        {
            string a = Path.Combine(folder, "Sonbola-Setup-1.7.9.exe"), b = Path.Combine(folder, "Sonbola-Update-1.7.9.exe");
            File.WriteAllBytes(a, new byte[] { (byte)'M', (byte)'Z', 1 });
            File.WriteAllBytes(b, new byte[] { (byte)'M', (byte)'Z', 2 });
            string vault = Path.Combine(folder, "elsewhere.sonkeys");
            KeyVault.WriteFile(vault, NewVault());
            int asked = 0;
            Func<string, KeySession> unlock = p => { asked++; Assert.AreEqual(vault, p); return KeyVault.OpenFile(p, Password, Expected); };

            var stdout = new StringWriter(); var stderr = new StringWriter();
            Assert.AreEqual(0, ReleaseSigner.RunCommandLine(new[] { "--sign-release", a, b, "--version", "1.7.9", "--keys", vault }, stdout, stderr, ReleasePublic, unlock), stderr.ToString());
            Assert.AreEqual(1, asked, "the password is asked once for both");
            foreach (var setup in new[] { a, b })
            {
                var o = JObject.Parse(File.ReadAllText(setup + ".sig"));
                Assert.IsTrue(ReleaseSigner.Verify("1.7.9.0", (string)o["sha256"], (string)o["signature"], ReleasePublic), setup);
            }
            Assert.IsFalse(stdout.ToString().Contains("<RSAKeyValue>") || stdout.ToString().Contains(Password));
            StringAssert.Contains(ReleaseSigner.Usage, "--keys");

            // the default keys file (Settings.KeysFolder) is used when no --key / --keys is given
            File.Delete(a + ".sig");
            KeyVault.WriteFile(KeyVault.DefaultPath, NewVault());
            Func<string, KeySession> unlockDefault = p => { Assert.AreEqual(KeyVault.DefaultPath, p); return KeyVault.OpenFile(p, Password, Expected); };
            Assert.AreEqual(0, ReleaseSigner.RunCommandLine(new[] { "--sign-release", a, "--version", "1.7.9.0" }, new StringWriter(), new StringWriter(), ReleasePublic, unlockDefault));
            Assert.IsTrue(File.Exists(a + ".sig"));

            Assert.AreEqual(2, ReleaseSigner.RunCommandLine(new[] { "--sign-release", a, b, "--version", "1.7.9.0", "--out", Path.Combine(folder, "x.sig"), "--keys", vault }, new StringWriter(), new StringWriter(), ReleasePublic, unlock), "--out with two setups");
            Assert.AreEqual(2, ReleaseSigner.RunCommandLine(new[] { "--sign-release", a, a, "--version", "1.7.9.0", "--keys", vault }, new StringWriter(), new StringWriter(), ReleasePublic, unlock), "the same setup twice");
            Assert.AreEqual(2, ReleaseSigner.RunCommandLine(new[] { "--sign-release", a, "--version", "1.7.9.0", "--keys", vault, "--key", vault }, new StringWriter(), new StringWriter(), ReleasePublic, unlock), "--key and --keys");
            Assert.AreEqual(3, ReleaseSigner.RunCommandLine(new[] { "--sign-release", a, "--version", "1.7.9.0", "--keys", vault + ".gone" }, new StringWriter(), new StringWriter(), ReleasePublic, unlock), "keys file missing");
            Assert.AreEqual(5, ReleaseSigner.RunCommandLine(new[] { "--sign-release", a, "--version", "1.7.9.0", "--keys", vault }, new StringWriter(), new StringWriter(), ReleasePublic, p => null), "password cancelled");
            Assert.AreEqual(5, ReleaseSigner.RunCommandLine(new[] { "--sign-release", a, "--version", "1.7.9.0", "--keys", vault }, new StringWriter(), new StringWriter(), ReleasePublic,
                p => KeyVault.OpenFile(p, Password + "x", Expected)), "wrong password");
            Assert.AreEqual(5, ReleaseSigner.RunCommandLine(new[] { "--sign-release", a, "--version", "1.7.9.0", "--keys", vault }, new StringWriter(), new StringWriter(), ReleasePublic, null), "no way to ask");
            var err4 = new StringWriter();
            Assert.AreEqual(4, ReleaseSigner.RunCommandLine(new[] { "--sign-release", a, "--version", "1.7.9.0", "--keys", vault }, new StringWriter(), err4, LicenceCore.PublicXml(OtherKey()), unlock), "not the program's release key");
            StringAssert.Contains(err4.ToString(), "refused");

            // nothing at all: no keys file and no plain key in the keys folder
            File.Delete(KeyVault.DefaultPath);
            Assert.AreEqual(3, ReleaseSigner.RunCommandLine(new[] { "--sign-release", a, "--version", "1.7.9.0" }, new StringWriter(), new StringWriter(), ReleasePublic, unlock));
            // before the migration: the plain update-signing-private.xml in the keys folder
            File.WriteAllText(Keys.UpdateSigningPrivate, ReleaseKey);
            File.Delete(a + ".sig");
            Assert.AreEqual(0, ReleaseSigner.RunCommandLine(new[] { "--sign-release", a, "--version", "1.7.9.0" }, new StringWriter(), new StringWriter(), ReleasePublic, unlock));
            Assert.IsTrue(File.Exists(a + ".sig"));
        }

        // ------------------------------------------------------------------ the site's key vault (a fake server on loopback)

        /// <summary>The site's contract (docs\TWO-KEYS.md «العقد بين المركز والموقع»), kept in memory.</summary>
        sealed class FakeVaultSite : IDisposable
        {
            readonly TcpListener listener;
            readonly Thread thread;
            volatile bool stop;
            public string Url;
            public string File;            // the site's newest keys file text
            public int Revision;
            public int Puts, Gets;
            public bool ConflictNextPut;
            public string LastSignInDevice;
            public readonly List<string> Actions = new List<string>();
            const string Token = "test-token-1";

            public FakeVaultSite()
            {
                listener = new TcpListener(IPAddress.Loopback, 0);
                listener.Start();
                Url = "http://127.0.0.1:" + ((IPEndPoint)listener.LocalEndpoint).Port + "/api/v1/key-vault.php";
                thread = new Thread(Loop) { IsBackground = true };
                thread.Start();
            }

            void Loop()
            {
                while (!stop)
                {
                    TcpClient c;
                    try { c = listener.AcceptTcpClient(); } catch { return; }
                    try { using (c) Serve(c.GetStream()); } catch { }
                }
            }

            void Serve(NetworkStream s)
            {
                var head = new StringBuilder();
                int b;
                while ((b = s.ReadByte()) >= 0) { head.Append((char)b); if (head.Length >= 4 && head.ToString().EndsWith("\r\n\r\n")) break; }
                var lines = head.ToString().Split(new[] { "\r\n" }, StringSplitOptions.None);
                int length = 0; string auth = null;
                foreach (var l in lines)
                {
                    int i = l.IndexOf(':');
                    if (i <= 0) continue;
                    string k = l.Substring(0, i).Trim(), v = l.Substring(i + 1).Trim();
                    if (k.Equals("Content-Length", StringComparison.OrdinalIgnoreCase)) length = int.Parse(v);
                    if (k.Equals("Authorization", StringComparison.OrdinalIgnoreCase)) auth = v;
                }
                var body = new byte[length];
                for (int read = 0; read < length;) { int n = s.Read(body, read, length - read); if (n <= 0) break; read += n; }
                int status; JObject answer;
                Handle(JObject.Parse(Encoding.UTF8.GetString(body)), auth, out status, out answer);
                byte[] payload = Encoding.UTF8.GetBytes(answer.ToString(Formatting.None));
                byte[] h = Encoding.ASCII.GetBytes("HTTP/1.1 " + status + " X\r\nContent-Type: application/json; charset=utf-8\r\nContent-Length: " + payload.Length + "\r\nConnection: close\r\n\r\n");
                s.Write(h, 0, h.Length); s.Write(payload, 0, payload.Length); s.Flush();
            }

            static JObject Error(string code, string message = null) { return new JObject { { "ok", false }, { "error", code }, { "message", message ?? code } }; }

            void Handle(JObject req, string auth, out int status, out JObject answer)
            {
                string action = (string)req["action"];
                lock (Actions) Actions.Add(action);
                if (action == "signin")
                {
                    LastSignInDevice = (string)req["device"];
                    if ((string)req["username"] != "owner" || (string)req["password"] != "site password") { status = 401; answer = Error("wrong"); return; }
                    if (string.IsNullOrEmpty((string)req["code"])) { status = 401; answer = Error("code_required"); return; }
                    if ((string)req["code"] != "123456") { status = 401; answer = Error("code_wrong"); return; }
                    status = 200; answer = new JObject { { "ok", true }, { "token", Token }, { "expires_utc", DateTime.UtcNow.AddMinutes(15).ToString("yyyy-MM-ddTHH:mm:ssZ") } };
                    return;
                }
                if (auth != "Bearer " + Token) { status = 401; answer = Error("token"); return; }
                switch (action)
                {
                    case "status":
                        status = 200;
                        answer = new JObject { { "ok", true }, { "revision", Revision }, { "sha256", File == null ? JValue.CreateNull() : new JValue(KeyVault.Sha256OfText(File)) }, { "size", File == null ? 0 : Encoding.UTF8.GetByteCount(File) },
                            { "saved_utc", JValue.CreateNull() }, { "uploaded_utc", JValue.CreateNull() }, { "uploaded_by", "owner" }, { "device", "PC" } };
                        return;
                    case "get":
                        Gets++;
                        if (File == null) { status = 404; answer = Error("none"); return; }
                        status = 200; answer = new JObject { { "ok", true }, { "revision", Revision }, { "sha256", KeyVault.Sha256OfText(File) }, { "file", File } };
                        return;
                    case "put":
                        string file = (string)req["file"]; int baseRev = (int)req["base_revision"];
                        if (ConflictNextPut || baseRev != Revision) { ConflictNextPut = false; status = 409; answer = new JObject { { "ok", false }, { "error", "conflict" }, { "message", "conflict" }, { "revision", Revision + (baseRev == Revision ? 1 : 0) } }; return; }
                        int rev;
                        try { rev = KeyVault.ReadHeader(file).Revision; } catch { status = 400; answer = Error("bad_file", "not a keys file"); return; }
                        if (rev != baseRev + 1) { status = 400; answer = Error("bad_file", "revision"); return; }
                        Puts++; File = file; Revision = rev;
                        status = 200; answer = new JObject { { "ok", true }, { "revision", rev }, { "sha256", KeyVault.Sha256OfText(file) } };
                        return;
                    case "signout":
                        status = 200; answer = new JObject { { "ok", true } };
                        return;
                }
                status = 400; answer = Error("action");
            }

            public void Dispose() { stop = true; try { listener.Stop(); } catch { } }
        }

        [TestMethod]
        public void Signing_in_to_the_site_and_its_refusals()
        {
            using (var site = new FakeVaultSite())
            {
                var c = new KeyVaultClient(site.Url) { TimeoutMs = 10000 };
                Assert.IsFalse(c.SignedIn);
                var e = Assert.ThrowsException<KeyVaultApiException>(() => c.Status());
                Assert.AreEqual("token", e.Code, "nothing goes to the site before signing in");
                Assert.AreEqual(0, site.Actions.Count);

                e = Assert.ThrowsException<KeyVaultApiException>(() => c.SignIn("owner", "nope", "123456"));
                Assert.AreEqual(401, e.Status); Assert.AreEqual("wrong", e.Code); Assert.AreEqual(KeyVaultClient.Message("wrong"), e.Message);
                Assert.AreEqual("code_required", Assert.ThrowsException<KeyVaultApiException>(() => c.SignIn("owner", "site password", "")).Code);
                Assert.AreEqual("code_wrong", Assert.ThrowsException<KeyVaultApiException>(() => c.SignIn("owner", "site password", "000000")).Code);
                c.SignIn("owner", "site password", " 123456 ");
                Assert.IsTrue(c.SignedIn);
                Assert.AreEqual(Environment.MachineName, site.LastSignInDevice);
                Assert.AreEqual(0, c.Status().Revision, "nothing uploaded yet");
                Assert.AreEqual("none", Assert.ThrowsException<KeyVaultApiException>(() => c.Get()).Code);
                c.SignOut();
                Assert.IsFalse(c.SignedIn);
            }
            Assert.ThrowsException<ArgumentException>(() => new KeyVaultClient("http://sonbolasoft.com/api/v1/key-vault.php"), "plain http only on loopback");
            Assert.ThrowsException<ArgumentException>(() => new KeyVaultClient("not a url"));
            Assert.AreEqual("https://sonbolasoft.com/api/v1/key-vault.php", KeyVaultClient.DefaultUrl);
        }

        [TestMethod]
        public void Upload_and_download_keep_the_newest_and_never_go_back()
        {
            using (var site = new FakeVaultSite())
            {
                var c = new KeyVaultClient(site.Url) { TimeoutMs = 10000 };
                c.SignIn("owner", "site password", "123456");
                string local = KeyVault.DefaultPath;
                KeyVault.WriteFile(local, NewVault());

                // the first upload
                var up = KeyVaultSync.Upload(c, local);
                Assert.AreEqual(KeyVaultSync.UploadResult.Uploaded, up.Result, up.Message);
                Assert.AreEqual(1, site.Revision);
                Assert.AreEqual(File.ReadAllText(local), site.File);
                Assert.AreEqual(KeyVaultSync.UploadResult.UpToDate, KeyVaultSync.Upload(c, local).Result);
                Assert.AreEqual(KeyVaultSync.DownloadResult.UpToDate, KeyVaultSync.Download(c, local, (l, s) => true).Result);

                // a change saved here goes up as the next revision
                using (var s = KeyVault.OpenFile(local, Password, Expected))
                {
                    KeyVault.WriteFile(local, KeyVault.Save(s));
                    Assert.AreEqual(KeyVaultSync.UploadResult.Uploaded, KeyVaultSync.Upload(c, local).Result);
                    Assert.AreEqual(2, site.Revision);

                    // two changes saved offline: renumbered to site + 1 with the password open, kept as .bak
                    KeyVault.WriteFile(local, KeyVault.Save(s));
                    KeyVault.WriteFile(local, KeyVault.Save(s));
                    Assert.AreEqual(4, KeyVault.ReadHeader(File.ReadAllText(local)).Revision);
                    Assert.AreEqual(KeyVaultSync.UploadResult.NeedsRenumber, KeyVaultSync.Upload(c, local).Result, "no session: asks for the password");
                    var renumbered = KeyVaultSync.Upload(c, local, s);
                    Assert.AreEqual(KeyVaultSync.UploadResult.Uploaded, renumbered.Result, renumbered.Message);
                    Assert.AreEqual(3, site.Revision);
                    Assert.AreEqual(3, KeyVault.ReadHeader(File.ReadAllText(local)).Revision);
                    Assert.IsTrue(File.Exists(local + ".bak-4"));

                    // a 409: another PC uploaded meanwhile
                    KeyVault.WriteFile(local, KeyVault.Save(s));
                    site.ConflictNextPut = true;
                    var e = Assert.ThrowsException<KeyVaultApiException>(() => KeyVaultSync.Upload(c, local));
                    Assert.AreEqual(409, e.Status); Assert.AreEqual("conflict", e.Code);
                    Assert.AreEqual(4, e.SiteRevision);
                    StringAssert.Contains(e.Message, "4");
                }

                // the site holds a NEWER copy (another PC): replaced here only on the owner's yes, the old one kept
                string otherPc = Path.Combine(folder, "other");
                using (var s2 = KeyVault.OpenFile(local, Password, Expected)) { site.File = KeyVault.Save(s2, 9); site.Revision = 9; }
                Assert.AreEqual(KeyVaultSync.UploadResult.SiteNewer, KeyVaultSync.Upload(c, local).Result, "never written over a newer site copy");
                string before = File.ReadAllText(local);
                var declined = KeyVaultSync.Download(c, local, (l, s) => false);
                Assert.AreEqual(KeyVaultSync.DownloadResult.Declined, declined.Result);
                Assert.AreEqual(before, File.ReadAllText(local));
                int askedLocal = -1, askedSite = -1;
                var replaced = KeyVaultSync.Download(c, local, (l, s) => { askedLocal = l; askedSite = s; return true; });
                Assert.AreEqual(KeyVaultSync.DownloadResult.Replaced, replaced.Result, replaced.Message);
                Assert.AreEqual(4, askedLocal); Assert.AreEqual(9, askedSite);
                StringAssert.StartsWith(replaced.BackupPath, local + ".bak-4", "the local revision in the name (a second copy of the same revision gets -2)");
                Assert.AreEqual(before, File.ReadAllText(replaced.BackupPath));
                Assert.AreEqual(site.File, File.ReadAllText(local));

                // the site holds an OLDER copy: refused, nothing asked
                using (var s3 = KeyVault.OpenFile(local, Password, Expected)) { site.File = KeyVault.Save(s3, 5); site.Revision = 5; }
                string mine = File.ReadAllText(local);
                var older = KeyVaultSync.Download(c, local, (l, s) => { Assert.Fail("never asked"); return true; });
                Assert.AreEqual(KeyVaultSync.DownloadResult.SiteOlderRefused, older.Result);
                Assert.AreEqual(mine, File.ReadAllText(local));

                // the same revision with other bytes: refused
                using (var s4 = KeyVault.OpenFile(local, Password, Expected)) { site.File = KeyVault.Save(s4, 9); site.Revision = 9; }
                Assert.AreEqual(KeyVaultSync.DownloadResult.SameRevisionDiffers, KeyVaultSync.Download(c, local, (l, s) => true).Result);
                Assert.AreEqual(mine, File.ReadAllText(local));

                // a new PC: no file here, the site's is written
                Directory.CreateDirectory(otherPc);
                string fresh = Path.Combine(otherPc, KeyVault.FileName);
                Assert.AreEqual(KeyVaultSync.DownloadResult.Written, KeyVaultSync.Download(c, fresh, null).Result);
                Assert.AreEqual(site.File, File.ReadAllText(fresh));

                // a file that does not match its fingerprint in the answer, or is not a keys file, is never used
                site.File = "{\"format\":\"something else\"}"; site.Revision = 10;
                Assert.ThrowsException<KeyVaultException>(() => KeyVaultSync.Download(c, fresh, (l, s) => true));
                Assert.AreEqual(9, KeyVault.ReadHeader(File.ReadAllText(fresh)).Revision);
            }
        }
    }
}
