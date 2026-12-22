using System;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using LicenceIssuer;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace LicenceIssuer.Tests
{
    [TestClass]
    public class LicenceIssuerTests
    {
        static readonly DateTime Issued = new DateTime(2026, 11, 17);

        static LicenceRequest Machine(LicenceKind kind = LicenceKind.Normal) => new LicenceRequest
        {
            Customer = "شركة النور <&'\"\\> للتجارة", Fingerprint = "3f9c1a2b4c.7e2d1f0a9b.1c2d3e4f5a", Tier = "Standard",
            Expires = new DateTime(2027, 9, 3), Kind = kind, LicenceId = "L-20261117-120000", Issued = Issued,
        };

        static string TempKey(out string publicXml)
        {
            using (var rsa = new RSACryptoServiceProvider(2048))
            {
                rsa.PersistKeyInCsp = false;
                publicXml = rsa.ToXmlString(false);
                return rsa.ToXmlString(true);
            }
        }

        [TestMethod]
        public void Machine_payload_is_what_licence_sign_ps1_writes()
        {
            // Windows PowerShell 5.1 ConvertTo-Json -Compress: [ordered] order, no spaces, < > & ' as \u003c \u003e \u0026 \u0027
            const string expected = "{\"licence_id\":\"L-20261117-120000\",\"customer\":\"شركة النور \\u003c\\u0026\\u0027\\\"\\\\\\u003e للتجارة\",\"tier\":\"Standard\","
                + "\"features\":[\"cheques\",\"hr\",\"vat_reports\",\"mobile\"],\"issued\":\"2026-11-17\",\"expires\":\"2027-09-03\","
                + "\"fingerprints\":[\"3f9c1a2b4c\",\"7e2d1f0a9b\",\"1c2d3e4f5a\"],\"trial\":false,\"trial_days\":30,\"trial_invoices\":500}";
            Assert.AreEqual(expected, LicenceCore.Payload(Machine()));
        }

        [TestMethod]
        public void Database_trial_and_legacy_payloads_add_their_fields_in_the_scripts_order()
        {
            var db = Machine(LicenceKind.Legacy); db.DatabaseScope = true; db.InstallationId = "3F2C9A1E-0000-4000-8000-000000000001"; db.Devices = 6; db.Branches = 4; db.Expires = new DateTime(9999, 12, 31);
            string p = LicenceCore.Payload(db);
            StringAssert.EndsWith(p, "\"fingerprints\":[],\"trial\":false,\"trial_days\":30,\"trial_invoices\":500,\"scope\":\"database\",\"installation_id\":\"3f2c9a1e-0000-4000-8000-000000000001\",\"devices\":6,\"branches\":4,\"legacy\":true}");
            var trial = Machine(LicenceKind.Trial); trial.TrialDays = 45; trial.TrialInvoices = 900;
            StringAssert.EndsWith(LicenceCore.Payload(trial), "\"trial\":true,\"trial_days\":45,\"trial_invoices\":900}");
            Assert.IsFalse(LicenceCore.Payload(Machine()).Contains("legacy"), "only a legacy licence carries the flag");
        }

        [TestMethod]
        public void Signed_file_verifies_with_the_keys_public_half_and_the_app_reads_its_envelope()
        {
            string pub; string key = TempKey(out pub);
            string payload; string file = LicenceCore.Build(Machine(), key, out payload);
            // the envelope as the script writes it
            Assert.IsTrue(file.StartsWith("{\"payload\":\"{\\\"licence_id\\\":"), file);
            var env = Newtonsoft.Json.Linq.JObject.Parse(file);
            Assert.AreEqual(payload, (string)env["payload"], "the payload survives the envelope byte for byte");
            using (var rsa = new RSACryptoServiceProvider()) { rsa.FromXmlString(pub); Assert.IsTrue(rsa.VerifyData(Encoding.UTF8.GetBytes(payload), CryptoConfig.MapNameToOID("SHA256"), Convert.FromBase64String((string)env["signature"]))); }
            // the program's check (AppVerify = Licence.Verify, pinned by Verify_agrees_with_the_desktops_Licence_Verify) parses it,
            // and refuses it only because a test key is not Sonbola's
            string error;
            Assert.IsNull(AppVerify.Verify(file, out error));
            Assert.AreEqual("signature does not match", error, "the app read the envelope and checked the signature");
            Assert.IsNotNull(AppVerify.Check(file, Machine()), "the self-check refuses a file the app refuses");
            Assert.IsFalse(LicenceCore.MatchesPublic(key, AppVerify.PublicKeyXml), "a test key is not Sonbola's");
            Assert.IsTrue(LicenceCore.MatchesPublic(key, pub));
        }

        /// <summary>The .lic file tells a person nothing, and gives back the signed text byte for byte (owner, 2026-12-22).</summary>
        [TestMethod]
        public void The_file_is_not_readable_and_gives_back_the_signed_text()
        {
            string pub; string key = TempKey(out pub); string payload;
            string file = LicenceCore.Build(Machine(), key, out payload);

            string old = LicenceSeal.ForProgram(file, LicenceSeal.VersionIn("بصمة الجهاز: a. الإصدار: 1.7.8.0"));
            var env = Newtonsoft.Json.Linq.JObject.Parse(old);
            Assert.AreEqual(payload, (string)env["payload"], "an older program reads the very same payload");
            Assert.AreEqual(old, LicenceSeal.ForProgram(file, null), "no version named: the form every program reads");

            string sealedText = LicenceSeal.ForProgram(file, LicenceSeal.VersionIn("Version: 1.7.9.0"));
            StringAssert.StartsWith(sealedText, LicenceSeal.Mark);
            Assert.AreEqual(file, LicenceSeal.Unseal(sealedText));
            Assert.AreEqual(file, LicenceSeal.Unseal(file), "a file issued before stays readable to the program");
            foreach (string shown in new[] { old, sealedText })
                foreach (string word in new[] { "licence_id", "customer", "expires", Machine().Customer })
                    Assert.IsFalse(shown.Contains(word), "«" + word + "» can be read in the file");

            char[] changed = sealedText.ToCharArray(); int at = sealedText.Length / 2; changed[at] = changed[at] == 'A' ? 'B' : 'A';
            Assert.AreEqual("", LicenceSeal.Unseal(new string(changed)), "a changed sealed file opens to nothing");
        }

        [TestMethod]
        public void With_the_real_key_every_kind_passes_the_apps_own_check()
        {
            string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "DigitalGate-keys", "licence-private.xml");
            if (!File.Exists(path)) Assert.Inconclusive("no signing key on this machine");
            string key = LicenceCore.ReadKey(path);
            Assert.IsTrue(LicenceCore.MatchesPublic(key, AppVerify.PublicKeyXml), "the key is Sonbola's");
            foreach (var kind in new[] { LicenceKind.Normal, LicenceKind.Trial, LicenceKind.Legacy })
            {
                var r = Machine(kind); r.LicenceId = null; string payload;
                string file = LicenceCore.Build(r, key, out payload);
                Assert.IsNull(AppVerify.Check(file, r), kind + " was refused");
            }
        }

        [TestMethod]
        public void Payload_omits_users_and_companies()
        {
            string p = LicenceCore.Payload(Machine());
            Assert.IsFalse(p.Contains("\"users\""), p);
            Assert.IsFalse(p.Contains("\"companies\""), p);
            StringAssert.Contains(p, "\"tier\":\"Standard\"");
        }

        [TestMethod]
        public void Validation_follows_the_script()
        {
            var r = Machine(); Assert.IsNull(LicenceCore.Validate(r));
            r.Fingerprint = "3f9c1a2b4c.7e2d1f0a9b"; Assert.IsNotNull(LicenceCore.Validate(r), "two parts");
            r.Fingerprint = "3f9c1a2b4c..1c2d3e4f5a"; Assert.IsNotNull(LicenceCore.Validate(r), "an empty part");
            r.Fingerprint = "  3F9C1A2B4C.7e2d1f0a9b.1c2d3e4f5a "; Assert.IsNull(LicenceCore.Validate(r), "spaces around and capitals are fine");
            r.Customer = " "; Assert.IsNotNull(LicenceCore.Validate(r));
            var db = Machine(); db.DatabaseScope = true; db.InstallationId = "not-a-guid"; Assert.IsNotNull(LicenceCore.Validate(db));
            db.InstallationId = Guid.NewGuid().ToString(); db.Fingerprint = ""; Assert.IsNull(LicenceCore.Validate(db));
        }

        [TestMethod]
        public void Register_round_trips_arabic_commas_and_quotes_with_one_bom()
        {
            string dir = Path.Combine(Path.GetTempPath(), "licence-register-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(dir);
            try
            {
                string csv = Path.Combine(dir, "Licences.csv");
                var a = Machine(); a.Customer = "شركة \"النور\", فرع 2"; a.Phone = "+970599000000";
                LicenceCore.AppendRegister(csv, LicenceCore.RowFor(a, Path.Combine(dir, "a.lic"), Issued));
                var b = Machine(LicenceKind.Legacy); b.Expires = new DateTime(9999, 12, 31);
                LicenceCore.AppendRegister(csv, LicenceCore.RowFor(b, Path.Combine(dir, "b.lic"), Issued));
                byte[] bytes = File.ReadAllBytes(csv);
                Assert.IsTrue(bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF, "UTF-8 with a BOM for Excel");
                Assert.AreEqual(-1, IndexOf(bytes, new byte[] { 0xEF, 0xBB, 0xBF }, 3), "one BOM only");
                var rows = LicenceCore.ReadRegister(csv);
                Assert.AreEqual(2, rows.Count);
                Assert.AreEqual(a.Customer, rows[0].Customer);
                Assert.AreEqual("'+970599000000", rows[0].Phone, "a leading + is kept as text, not run as a formula");
                Assert.AreEqual("3f9c1a2b4c.7e2d1f0a9b.1c2d3e4f5a", rows[0].Fingerprint);
                Assert.AreEqual("قديم مجاني", rows[1].Kind); Assert.AreEqual("دائم", rows[1].Expires);
                Assert.AreEqual(LicenceKind.Legacy, LicenceCore.KindFromArabic(rows[1].Kind));
                string text = File.ReadAllText(csv, Encoding.UTF8);
                Assert.IsTrue(text.Contains("الباقة"), text);
                Assert.IsFalse(text.Contains("المستخدمون"), "new register files drop the unused count columns");
                Assert.IsFalse(text.Contains("الشركات"), text);

                // an older file that still has those columns is still readable, and a new row keeps the old header aligned
                string oldCsv = Path.Combine(dir, "old.csv");
                string oldHeader = "التاريخ,رقم الترخيص,الزبون,الهاتف,البصمة,النوع,الباقة,المستخدمون,الشركات,الانتهاء,الملف\r\n";
                string oldRow = "2026-11-01 10:00,L-OLD,زبون قديم,,3f9c1a2b4c.7e2d1f0a9b.1c2d3e4f5a,عادي,Standard,3,1,2027-09-03,old.lic\r\n";
                File.WriteAllText(oldCsv, oldHeader + oldRow, new UTF8Encoding(true));
                var oldRows = LicenceCore.ReadRegister(oldCsv);
                Assert.AreEqual(1, oldRows.Count);
                Assert.AreEqual("زبون قديم", oldRows[0].Customer);
                Assert.AreEqual("2027-09-03", oldRows[0].Expires);
                Assert.AreEqual("old.lic", oldRows[0].File);
                LicenceCore.AppendRegister(oldCsv, LicenceCore.RowFor(a, Path.Combine(dir, "a.lic"), Issued));
                var mixed = LicenceCore.ReadRegister(oldCsv);
                Assert.AreEqual(2, mixed.Count);
                Assert.AreEqual(a.Customer, mixed[1].Customer);
                Assert.AreEqual("2027-09-03", mixed[1].Expires);
                string oldText = File.ReadAllText(oldCsv, Encoding.UTF8);
                Assert.IsTrue(oldText.Contains("المستخدمون"), "old header is kept");
                Assert.IsTrue(oldText.Contains("الشركات"), oldText);
            }
            finally { try { Directory.Delete(dir, true); } catch { } }
        }
        static int IndexOf(byte[] h, byte[] n, int from) { for (int i = from; i <= h.Length - n.Length; i++) { int j = 0; while (j < n.Length && h[i + j] == n[j]) j++; if (j == n.Length) return i; } return -1; }

        [TestMethod]
        public void File_names_never_overwrite()
        {
            string dir = Path.Combine(Path.GetTempPath(), "licence-names-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(dir);
            try
            {
                var r = Machine(); r.Customer = "النور/للتجارة: فرع?";
                string first = LicenceCore.FileName(dir, r);
                Assert.AreEqual("النور_للتجارة_ فرع_ - L-20261117-120000.lic", Path.GetFileName(first));
                File.WriteAllText(first, "x");
                Assert.AreEqual("النور_للتجارة_ فرع_ - L-20261117-120000 (2).lic", Path.GetFileName(LicenceCore.FileName(dir, r)));
                var legacy = Machine(LicenceKind.Legacy); legacy.Customer = "زبون";
                Assert.AreEqual("زبون - L-20261117-120000.lic", Path.GetFileName(LicenceCore.FileName(dir, legacy)));
            }
            finally { try { Directory.Delete(dir, true); } catch { } }
        }

        [TestMethod]
        public void WhatsApp_message_names_the_customer_the_date_and_the_steps()
        {
            string m = LicenceCore.WhatsAppMessage(Machine());
            StringAssert.Contains(m, "شركة النور"); StringAssert.Contains(m, "2027-09-03"); StringAssert.Contains(m, "«تفعيل»");
            var legacy = Machine(LicenceKind.Legacy); StringAssert.Contains(LicenceCore.WhatsAppMessage(legacy), "ترخيص دائم");
        }

        // ------------------------------------------------------------------ daily support code (same HMAC as SupportAccess.cs)
        const string TestSecret = "test-secret-for-unit-tests";
        static readonly DateTime Day = new DateTime(2026, 11, 17);

        // Independent copy of SupportAccess.CodeFor, used only as the oracle in this test.
        static string AppAlgorithm(byte[] secret, DateTime day)
        {
            byte[] message = Encoding.UTF8.GetBytes("sonbola-support|" + day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
            using (var hmac = new HMACSHA256(secret))
            {
                byte[] h = hmac.ComputeHash(message);
                uint n = ((uint)h[0] << 24) | ((uint)h[1] << 16) | ((uint)h[2] << 8) | h[3];
                return (n % 100000000u).ToString("D8", System.Globalization.CultureInfo.InvariantCulture);
            }
        }

        [TestMethod]
        public void Daily_support_code_matches_the_app_and_script_algorithm()
        {
            byte[] secret = Encoding.UTF8.GetBytes(TestSecret);
            // hardcoded vectors computed independently (Python hmac + struct.unpack big-endian)
            Assert.AreEqual("23779703", SupportCode.CodeFor(secret, Day));
            Assert.AreEqual("27819797", SupportCode.CodeFor(secret, Day.AddDays(-1)));
            Assert.AreEqual("29972761", SupportCode.CodeFor(secret, Day.AddDays(1)));
            Assert.AreEqual("2377 9703", SupportCode.FormatGrouped("23779703"));
            Assert.AreEqual("2377 9703", SupportCode.FormatGrouped("2377-9703"));
            foreach (var d in new[] { Day.AddDays(-1), Day, Day.AddDays(1) })
                Assert.AreEqual(AppAlgorithm(secret, d), SupportCode.CodeFor(secret, d));
            Assert.IsTrue(SupportCode.Matches(secret, "2377 9703", Day), "spaces are ignored, like SupportAccess.Matches");
            Assert.IsTrue(SupportCode.Matches(secret, "27819797", Day), "yesterday is accepted");
            Assert.IsTrue(SupportCode.Matches(secret, "29972761", Day), "tomorrow is accepted");
            Assert.IsFalse(SupportCode.Matches(secret, "23779703", Day.AddDays(3)), "a code three days away is rejected");
            Assert.IsFalse(SupportCode.Matches(secret, "12345678", Day));
        }

        [TestMethod]
        public void Support_secret_file_is_trimmed_like_the_script()
        {
            string path = Path.Combine(Path.GetTempPath(), "support-secret-test-" + Guid.NewGuid().ToString("N") + ".txt");
            try
            {
                File.WriteAllText(path, "  " + TestSecret + "\n", new UTF8Encoding(false));
                byte[] got = SupportCode.ReadSecret(path);
                Assert.AreEqual("23779703", SupportCode.CodeFor(got, Day));
            }
            finally { try { File.Delete(path); } catch { } }
        }

        [TestMethod]
        public void Keys_Present_is_false_for_a_missing_path()
        {
            Assert.IsFalse(Keys.Present(null));
            Assert.IsFalse(Keys.Present(""));
            Assert.IsFalse(Keys.Present(Path.Combine(Path.GetTempPath(), "no-such-key-" + Guid.NewGuid().ToString("N") + ".xml")));
            string p = Path.Combine(Path.GetTempPath(), "key-present-" + Guid.NewGuid().ToString("N") + ".txt");
            File.WriteAllText(p, "x");
            try { Assert.IsTrue(Keys.Present(p)); }
            finally { try { File.Delete(p); } catch { } }
        }
    }
}
