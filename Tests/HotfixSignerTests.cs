using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;

namespace LicenceIssuer.Tests
{
    /// <summary>
    /// «الإصلاح السريع» (HotfixSigner, 2026-12-03): the text the program checks (digital_gate UpdateSignature.HotfixCanonical), a
    /// hotfix signature that is not a release's, the .sig file and the command line build-installer.ps1 -Hotfix runs - with the TEST
    /// key of Golden\, never the owner's.
    /// </summary>
    [TestClass]
    public class HotfixSignerTests
    {
        static string Golden(params string[] parts) { return Path.Combine(new[] { AppDomain.CurrentDomain.BaseDirectory, "Golden" }.Concat(parts).ToArray()); }
        static string TestKey { get { return File.ReadAllText(Golden("test-only-key.xml")); } }
        static string TestPublic { get { return LicenceCore.PublicXml(TestKey); } }

        static string TempZip()
        {
            string path = Path.Combine(Path.GetTempPath(), "Sonbola-Hotfix-" + Guid.NewGuid().ToString("N") + ".zip");
            File.WriteAllBytes(path, new byte[] { (byte)'P', (byte)'K', 3, 4, 9, 8, 7 });
            return path;
        }

        [TestMethod]
        public void Canonical_text_is_the_programs_and_only_a_hotfix_of_its_base_is_signed()
        {
            string hash = new string('B', 64);
            // the very text Project 1\system_code\AutoUpdate\UpdateSignature.HotfixCanonical builds
            Assert.AreEqual("sonbola-hotfix|1.7.9|1.7.9.2|" + new string('b', 64), HotfixSigner.Canonical("1.7.9", "1.7.9.2", hash));
            Assert.AreEqual("sonbola-hotfix|1.7.9|1.7.9.2|" + new string('b', 64), HotfixSigner.Canonical(" 1.7.9.0 ", "1.7.9.2", " " + hash + " "));
            Assert.ThrowsException<ArgumentException>(() => HotfixSigner.Canonical("1.7.9", "1.7.9.0", hash), "the release itself is not a hotfix");
            Assert.ThrowsException<ArgumentException>(() => HotfixSigner.Canonical("1.7.9", "1.7.8.3", hash), "a hotfix of another release");
            Assert.ThrowsException<ArgumentException>(() => HotfixSigner.Canonical("1.7.9", "1.7.10.1", hash));
            Assert.ThrowsException<ArgumentException>(() => HotfixSigner.Canonical("x", "1.7.9.1", hash));
            Assert.ThrowsException<ArgumentException>(() => HotfixSigner.Canonical("1.7.9", "1.7.9.1", "short"));
        }

        [TestMethod]
        public void A_signed_hotfix_verifies_and_is_never_taken_for_a_release()
        {
            string zip = TempZip();
            try
            {
                var r = HotfixSigner.Sign(zip, "1.7.9", "1.7.9.1", TestKey, TestPublic, new DateTime(2026, 12, 3, 10, 0, 0, DateTimeKind.Utc));
                Assert.AreEqual("1.7.9", r.Base);
                Assert.AreEqual("1.7.9.1", r.Version);
                Assert.AreEqual(ReleaseSigner.Sha256Of(zip), r.Sha256);
                Assert.IsTrue(HotfixSigner.Verify("1.7.9", "1.7.9.1", r.Sha256, r.Signature, TestPublic));
                Assert.IsFalse(HotfixSigner.Verify("1.7.9", "1.7.9.2", r.Sha256, r.Signature, TestPublic), "another hotfix number");
                Assert.IsFalse(HotfixSigner.Verify("1.7.9", "1.7.9.1", new string('0', 64), r.Signature, TestPublic), "another package");
                Assert.IsFalse(ReleaseSigner.Verify("1.7.9.1", r.Sha256, r.Signature, TestPublic), "a hotfix's signature is not a release's");
                var rel = ReleaseSigner.Sign(zip, "1.7.9.1", TestKey, TestPublic);
                Assert.IsFalse(HotfixSigner.Verify("1.7.9", "1.7.9.1", rel.Sha256, rel.Signature, TestPublic), "nor the other way");

                var o = JObject.Parse(HotfixSigner.Json(r));
                Assert.AreEqual(Path.GetFileName(zip), (string)o["file"]);
                Assert.AreEqual("1.7.9", (string)o["base"]);
                Assert.AreEqual("1.7.9.1", (string)o["version"]);
                Assert.AreEqual(r.Signature, (string)o["signature"]);
                StringAssert.Contains(HotfixSigner.Json(r), "\"signed_utc\":\"2026-12-03T10:00:00Z\"");

                using (var rsa = new RSACryptoServiceProvider(2048))
                {
                    rsa.PersistKeyInCsp = false;
                    Assert.ThrowsException<InvalidOperationException>(() => HotfixSigner.Sign(zip, "1.7.9", "1.7.9.1", rsa.ToXmlString(true), TestPublic),
                        "a key whose public half the program does not carry");
                }
                Assert.ThrowsException<InvalidOperationException>(() => HotfixSigner.Sign(zip, "1.7.9", "1.7.9.1", TestKey, ""));
            }
            finally { File.Delete(zip); }
        }

        [TestMethod]
        public void Command_line_signs_writes_the_sig_and_says_why_it_refuses()
        {
            string zip = TempZip(), key = Path.Combine(Path.GetTempPath(), "hotfix-signer-key-" + Guid.NewGuid().ToString("N") + ".xml");
            File.WriteAllText(key, TestKey);
            try
            {
                var out1 = new StringWriter(); var err1 = new StringWriter();
                int code = HotfixSigner.RunCommandLine(new[] { "--sign-hotfix", zip, "--base", "1.7.9", "--version", "1.7.9.1", "--key", key }, out1, err1, TestPublic);
                Assert.AreEqual(0, code, err1.ToString());
                var o = JObject.Parse(File.ReadAllText(zip + ".sig"));
                Assert.IsTrue(HotfixSigner.Verify("1.7.9", "1.7.9.1", (string)o["sha256"], (string)o["signature"], TestPublic));
                Assert.IsFalse(out1.ToString().Contains("<D>"), "nothing of the key is printed");

                Func<string[], int> run = a => HotfixSigner.RunCommandLine(a, new StringWriter(), new StringWriter(), TestPublic);
                Assert.AreEqual(2, run(new[] { "--sign-hotfix" }));
                Assert.AreEqual(2, run(new[] { "--sign-hotfix", zip, "--version", "1.7.9.1", "--key", key }), "no base");
                Assert.AreEqual(2, run(new[] { "--sign-hotfix", zip, "--base", "1.7.9", "--version", "1.7.9.0", "--key", key }), "not a hotfix number");
                Assert.AreEqual(2, run(new[] { "--sign-hotfix", zip + ".gone", "--base", "1.7.9", "--version", "1.7.9.1", "--key", key }), "package missing");
                Assert.AreEqual(2, run(new[] { "--sign-hotfix", zip, "--base", "1.7.9", "--version", "1.7.9.1", "--key", key, "--keys", key }), "two keys");
                Assert.AreEqual(3, run(new[] { "--sign-hotfix", zip, "--base", "1.7.9", "--version", "1.7.9.1", "--key", key + ".gone" }), "key missing");
                Assert.AreEqual(4, HotfixSigner.RunCommandLine(new[] { "--sign-hotfix", zip, "--base", "1.7.9", "--version", "1.7.9.1", "--key", key }, new StringWriter(), new StringWriter(), ""));
                Assert.IsTrue(HotfixSigner.IsCommandLine(new[] { "--SIGN-HOTFIX" }));
                Assert.IsFalse(HotfixSigner.IsCommandLine(new[] { "--sign-release" }));
            }
            finally { File.Delete(zip); File.Delete(zip + ".sig"); File.Delete(key); }
        }
    }
}
