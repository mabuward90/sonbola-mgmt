using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;

namespace LicenceIssuer.Tests
{
    /// <summary>
    /// The release signature (ReleaseSigner, 2026-11-27): what is signed, how a setup is signed and checked, the .sig file, the
    /// command line the build script runs - all with the TEST key of Golden\, never the owner's.
    /// </summary>
    [TestClass]
    public class ReleaseSignerTests
    {
        static string Golden(params string[] parts) { return Path.Combine(new[] { AppDomain.CurrentDomain.BaseDirectory, "Golden" }.Concat(parts).ToArray()); }
        static string TestKey { get { return File.ReadAllText(Golden("test-only-key.xml")); } }
        static string TestPublic { get { return LicenceCore.PublicXml(TestKey); } }

        static string TempSetup(byte[] bytes = null)
        {
            string path = Path.Combine(Path.GetTempPath(), "release-signer-" + Guid.NewGuid().ToString("N") + ".exe");
            File.WriteAllBytes(path, bytes ?? new byte[] { (byte)'M', (byte)'Z', 1, 2, 3, 4, 5 });
            return path;
        }

        static string OtherPublic()
        {
            using (var rsa = new RSACryptoServiceProvider(2048)) { rsa.PersistKeyInCsp = false; return rsa.ToXmlString(false); }
        }

        [TestMethod]
        public void Canonical_text_is_the_prefix_the_four_part_version_and_the_lower_case_hash()
        {
            string hash = new string('A', 64);
            Assert.AreEqual("sonbola-release|1.7.8.0|" + new string('a', 64), ReleaseSigner.Canonical("1.7.8", hash));
            Assert.AreEqual("sonbola-release|1.7.8.0|" + new string('a', 64), ReleaseSigner.Canonical(" 1.7.8.0 ", " " + hash + " "));
            Assert.AreEqual("1.7.0.0", ReleaseSigner.NormalizeVersion("1.7"));
            Assert.IsNull(ReleaseSigner.NormalizeVersion("abc"));
            Assert.IsNull(ReleaseSigner.NormalizeVersion(""));
            Assert.IsNull(ReleaseSigner.NormalizeSha256(new string('a', 63)));
            Assert.IsNull(ReleaseSigner.NormalizeSha256(new string('g', 64)));
            Assert.ThrowsException<ArgumentException>(() => ReleaseSigner.Canonical("x", hash));
            Assert.ThrowsException<ArgumentException>(() => ReleaseSigner.Canonical("1.7.8.0", "short"));
        }

        [TestMethod]
        public void A_signed_setup_verifies_and_anything_changed_does_not()
        {
            string setup = TempSetup();
            try
            {
                var r = ReleaseSigner.Sign(setup, "1.7.8", TestKey, TestPublic, new DateTime(2026, 11, 27, 10, 0, 0, DateTimeKind.Utc));
                Assert.AreEqual("1.7.8.0", r.Version);
                Assert.AreEqual(ReleaseSigner.Sha256Of(setup), r.Sha256);
                Assert.AreEqual(256, Convert.FromBase64String(r.Signature).Length, "RSA-2048 gives a 256-byte signature");
                Assert.IsTrue(ReleaseSigner.Verify(r.Version, r.Sha256, r.Signature, TestPublic));
                Assert.IsTrue(ReleaseSigner.Verify("1.7.8", r.Sha256.ToUpperInvariant(), " " + r.Signature + " ", TestPublic), "the version and hash are normalised before the check");
                Assert.IsFalse(ReleaseSigner.Verify("1.7.9.0", r.Sha256, r.Signature, TestPublic), "another version under the same signature");
                Assert.IsFalse(ReleaseSigner.Verify(r.Version, new string('0', 64), r.Signature, TestPublic), "another file under the same signature");
                Assert.IsFalse(ReleaseSigner.Verify(r.Version, r.Sha256, "not base64 ***", TestPublic));
                Assert.IsFalse(ReleaseSigner.Verify(r.Version, r.Sha256, null, TestPublic));
                Assert.IsFalse(ReleaseSigner.Verify(r.Version, r.Sha256, r.Signature, ""), "no public key, no trust");
                Assert.IsFalse(ReleaseSigner.Verify(r.Version, r.Sha256, r.Signature, OtherPublic()), "another key");

                // the .sig file: fixed order, one line, read back by Json.NET
                string json = ReleaseSigner.Json(r);
                var o = JObject.Parse(json);
                Assert.AreEqual(Path.GetFileName(setup), (string)o["file"]);
                Assert.AreEqual("1.7.8.0", (string)o["version"]);
                Assert.AreEqual(r.Sha256, (string)o["sha256"]);
                Assert.AreEqual(r.Signature, (string)o["signature"]);
                StringAssert.Contains(json, "\"signed_utc\":\"2026-11-27T10:00:00Z\"", "the time as written, not as Json.NET re-reads it");
                Assert.IsFalse(json.Contains("\n"));
                Assert.AreEqual(setup + ".sig", ReleaseSigner.DefaultOut(setup));
            }
            finally { File.Delete(setup); }
        }

        [TestMethod]
        public void Signing_is_refused_with_a_key_the_program_does_not_carry_or_no_registered_public_half()
        {
            string setup = TempSetup();
            try
            {
                Assert.ThrowsException<InvalidOperationException>(() => ReleaseSigner.Sign(setup, "1.7.8.0", TestKey, OtherPublic()), "a key that is not the program's");
                Assert.ThrowsException<InvalidOperationException>(() => ReleaseSigner.Sign(setup, "1.7.8.0", TestKey, ""), "the centre without the public half registered");
                Assert.ThrowsException<ArgumentException>(() => ReleaseSigner.Sign(setup, "nope", TestKey, TestPublic));
                Assert.ThrowsException<FileNotFoundException>(() => ReleaseSigner.Sign(setup + ".missing", "1.7.8.0", TestKey, TestPublic));
            }
            finally { File.Delete(setup); }
        }

        [TestMethod]
        public void Command_line_signs_writes_the_sig_and_says_why_it_refuses()
        {
            string setup = TempSetup(), key = Path.Combine(Path.GetTempPath(), "release-signer-key-" + Guid.NewGuid().ToString("N") + ".xml");
            File.WriteAllText(key, TestKey);
            try
            {
                var out1 = new StringWriter(); var err1 = new StringWriter();
                int code = ReleaseSigner.RunCommandLine(new[] { "--sign-release", setup, "--version", "1.7.8", "--key", key }, out1, err1, TestPublic);
                Assert.AreEqual(0, code, err1.ToString());
                Assert.IsTrue(File.Exists(setup + ".sig"), "the .sig beside the setup");
                var o = JObject.Parse(File.ReadAllText(setup + ".sig"));
                Assert.IsTrue(ReleaseSigner.Verify("1.7.8.0", (string)o["sha256"], (string)o["signature"], TestPublic));
                StringAssert.Contains(out1.ToString(), "signature " + (string)o["signature"]);
                Assert.IsFalse(out1.ToString().Contains("<RSAKeyValue>") || out1.ToString().Contains("<D>"), "nothing of the key is printed");

                string outPath = setup + ".other.sig";
                Assert.AreEqual(0, ReleaseSigner.RunCommandLine(new[] { "--sign-release", setup, "--version", "1.7.8.0", "--out", outPath, "--key", key }, new StringWriter(), new StringWriter(), TestPublic));
                Assert.IsTrue(File.Exists(outPath));

                Assert.AreEqual(2, ReleaseSigner.RunCommandLine(new[] { "--sign-release" }, new StringWriter(), new StringWriter(), TestPublic), "no setup");
                Assert.AreEqual(2, ReleaseSigner.RunCommandLine(new[] { "--sign-release", setup }, new StringWriter(), new StringWriter(), TestPublic), "no version");
                Assert.AreEqual(2, ReleaseSigner.RunCommandLine(new[] { "--sign-release", setup, "--version", "x", "--key", key }, new StringWriter(), new StringWriter(), TestPublic), "not a version");
                Assert.AreEqual(2, ReleaseSigner.RunCommandLine(new[] { "--sign-release", setup + ".gone", "--version", "1.7.8.0", "--key", key }, new StringWriter(), new StringWriter(), TestPublic), "setup missing");
                Assert.AreEqual(2, ReleaseSigner.RunCommandLine(new[] { "--sign-release", setup, "--version", "1.7.8.0", "--what", "x" }, new StringWriter(), new StringWriter(), TestPublic), "unknown argument");
                Assert.AreEqual(3, ReleaseSigner.RunCommandLine(new[] { "--sign-release", setup, "--version", "1.7.8.0", "--key", key + ".gone" }, new StringWriter(), new StringWriter(), TestPublic), "key missing");
                var err4 = new StringWriter();
                Assert.AreEqual(4, ReleaseSigner.RunCommandLine(new[] { "--sign-release", setup, "--version", "1.7.8.0", "--key", key }, new StringWriter(), err4, ""), "the program's public half not registered");
                StringAssert.Contains(err4.ToString(), "refused");
                Assert.IsTrue(ReleaseSigner.IsCommandLine(new[] { "--sign-release", "x" }));
                Assert.IsFalse(ReleaseSigner.IsCommandLine(new[] { "--section=keys" }));
                Assert.IsFalse(ReleaseSigner.IsCommandLine(new string[0]));
            }
            finally { foreach (string f in new[] { setup, setup + ".sig", setup + ".other.sig", key }) try { File.Delete(f); } catch { } }
        }

        /// <summary>
        /// Golden\release\golden-setup.bin.sig was recorded from the centre with the TEST key on 2026-11-27 (RSA PKCS#1 v1.5 is
        /// deterministic, so the same bytes come out every time). A change to the canonical text or the .sig layout is made in the
        /// centre and in the program's UpdateSignature together, and this file is then re-recorded on purpose.
        /// </summary>
        [TestMethod]
        public void Release_signature_file_is_the_recorded_bytes()
        {
            string setup = Golden("release", "golden-setup.bin");
            var r = ReleaseSigner.Sign(setup, "1.7.8.0", TestKey, TestPublic, new DateTime(2026, 11, 27, 0, 0, 0, DateTimeKind.Utc));
            byte[] expected = File.ReadAllBytes(Golden("release", "golden-setup.bin.sig")), actual = new UTF8Encoding(false).GetBytes(ReleaseSigner.Json(r));
            if (!expected.SequenceEqual(actual))
                Assert.Fail("release .sig: not the recorded bytes\nrecorded: " + Encoding.UTF8.GetString(expected) + "\ncentre:   " + ReleaseSigner.Json(r));
        }

        [TestMethod]
        public void The_release_key_is_in_the_inventory_and_can_be_made_once()
        {
            var k = KeyInventory.Catalog.First(x => x.File == "update-signing-private.xml");
            Assert.IsTrue(k.Critical);
            Assert.AreEqual("release", k.Section);
            StringAssert.Contains(KeyInventory.WhereThePublicHalfGoes(k), "UpdateSignature.cs");
            StringAssert.Contains(KeyInventory.WhereThePublicHalfGoes(k), "ProgramKeys.Update");
            StringAssert.Contains(KeyInventory.WhereThePublicHalfGoes(k), "_core.php");
            Assert.IsTrue(Keys.UpdateSigningPrivate.EndsWith("update-signing-private.xml"));
            string dir = Path.Combine(Path.GetTempPath(), "release-key-" + Guid.NewGuid().ToString("N"));
            try
            {
                var n = KeyInventory.Generate(dir, k);
                Assert.AreEqual(Path.Combine(dir, "update-signing-public.xml"), n.PublicPath);
                Assert.IsTrue(LicenceCore.MatchesPublic(File.ReadAllText(n.PrivatePath), n.PublicXml));
                Assert.ThrowsException<InvalidOperationException>(() => KeyInventory.Generate(dir, k), "never replaced");
            }
            finally { try { Directory.Delete(dir, true); } catch { } }
        }
    }
}
