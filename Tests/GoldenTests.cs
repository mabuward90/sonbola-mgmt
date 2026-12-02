using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;

namespace LicenceIssuer.Tests
{
    /// <summary>
    /// THE CENTRE IS THE REFERENCE (owner, 2026-11-18): the PowerShell scripts that signed licences, database updates and custom
    /// reports, gave the support codes and made the keys were deleted. Before that they were run one last time with a TEST key
    /// and a TEST secret; what they wrote is in Golden\ (never the owner's keys). The centre must give the same bytes:
    ///   licences\*.lic                 licence-sign.ps1 (normal, trial, legacy, database, database + legacy)
    ///   dbpatch\*.update.json          the centre, 2026-12-02 (the two keys: release key, "sonbola-dbpatch|", "key":"release");
    ///                                  the script's own files are in legacy\dbpatch (same payloads, old raw signature)
    ///   reports\&lt;code&gt;-v&lt;n&gt;.sonrpt     the centre, 2026-12-02 (release key, "sonbola-report|", "key":"release"); the
    ///                                  script's (custom-report-sign.ps1) are in legacy\reports
    ///   In both, the test key stands for Sonbola's release key; the desktop's tests can read them as they are.
    ///   support\codes.tsv              support-code.ps1 (daily codes, unlock codes)
    ///   support\support-code.html      support-code.ps1 -PhonePage's template with the test secret. The script's own run
    ///                                  garbled the page's Arabic (Windows PowerShell 5.1 read the BOM-less .ps1 as ANSI), so
    ///                                  this is the page as written; its codes are checked against codes.tsv by Node.js.
    /// A change to any of these formats is made in the centre and in the desktop's reader together, and these files are
    /// re-recorded from the centre on purpose - never edited to make a test pass.
    /// </summary>
    [TestClass]
    public class GoldenTests
    {
        static string Golden(params string[] parts)
        {
            return Path.Combine(new[] { AppDomain.CurrentDomain.BaseDirectory, "Golden" }.Concat(parts).ToArray());
        }

        static string TestKey { get { return File.ReadAllText(Golden("test-only-key.xml")); } }
        /// <summary>The test key's public half: in these tests it stands for Sonbola's RELEASE public key.</summary>
        static string TestPublic { get { return LicenceCore.PublicXml(TestKey); } }

        static void SameBytes(string goldenPath, string mine, string what)
        {
            byte[] expected = File.ReadAllBytes(goldenPath), actual = new UTF8Encoding(false).GetBytes(mine);
            if (!expected.SequenceEqual(actual))
                Assert.Fail(what + ": not the recorded bytes\nrecorded: " + File.ReadAllText(goldenPath, Encoding.UTF8) + "\ncentre:   " + mine);
        }

        static string PayloadOf(string file) { return (string)JObject.Parse(File.ReadAllText(file, Encoding.UTF8))["payload"]; }

        /// <summary>A field of a payload as written (no date conversion).</summary>
        static string FieldOf(string payload, string name)
        {
            using (var r = new Newtonsoft.Json.JsonTextReader(new StringReader(payload)) { DateParseHandling = Newtonsoft.Json.DateParseHandling.None })
                return (string)JObject.Load(r)[name];
        }

        // ------------------------------------------------------------------ licences

        const string Customer = "شركة النور & <أخوان>' \"تجربة\" \\ للتجارة";
        const string Fingerprint = "3f9c1a2b4c.7e2d1f0a9b.1c2d3e4f5a";

        [TestMethod]
        public void Licence_files_are_the_recorded_bytes()
        {
            var cases = new[]
            {
                Tuple.Create("normal.lic", new LicenceRequest { Customer = Customer, Fingerprint = Fingerprint, Expires = new DateTime(2027, 9, 3), LicenceId = "L-GOLDEN-1", Tier = "Standard" }),
                Tuple.Create("trial.lic", new LicenceRequest { Customer = Customer, Fingerprint = Fingerprint, Expires = new DateTime(2026, 12, 18), LicenceId = "L-GOLDEN-2", Tier = "Pro", Kind = LicenceKind.Trial, TrialDays = 45, TrialInvoices = 900 }),
                Tuple.Create("legacy.lic", new LicenceRequest { Customer = Customer, Fingerprint = Fingerprint, Expires = new DateTime(9999, 12, 31), LicenceId = "L-GOLDEN-3", Tier = "Standard", Kind = LicenceKind.Legacy }),
                Tuple.Create("database.lic", new LicenceRequest { Customer = Customer, DatabaseScope = true, InstallationId = "3F2C9A1E-0000-4000-8000-000000000001", Devices = 6, Branches = 4, Expires = new DateTime(2027, 10, 31), LicenceId = "L-GOLDEN-4", Tier = "Starter" }),
                Tuple.Create("database-legacy.lic", new LicenceRequest { Customer = "بلا حد", DatabaseScope = true, InstallationId = "3f2c9a1e-0000-4000-8000-000000000002", Devices = 0, Branches = 0, Expires = new DateTime(9999, 12, 31), LicenceId = "L-GOLDEN-5", Tier = "Standard", Kind = LicenceKind.Legacy }),
            };
            foreach (var c in cases)
            {
                string path = Golden("licences", c.Item1);
                var r = c.Item2;
                r.Issued = DateTime.ParseExact(FieldOf(PayloadOf(path), "issued"), "yyyy-MM-dd", CultureInfo.InvariantCulture);
                Assert.IsNull(LicenceCore.Validate(r), c.Item1);
                string payload;
                SameBytes(path, LicenceCore.Build(r, TestKey, out payload), c.Item1);
            }
        }

        // ------------------------------------------------------------------ database updates

        static readonly string Sql = Golden("dbpatch", "0999_golden_patch.sql");

        /// <summary>The two database-update cases; their signed_utc is the one the scripts' last run recorded (legacy\dbpatch).</summary>
        static Tuple<string, DbPatchSigner.Request>[] DbPatchCases()
        {
            var cases = new[]
            {
                Tuple.Create("0999_golden_patch.sql.update.json", new DbPatchSigner.Request { SqlPath = Sql, MinVersion = "1.2.3.4", MaxVersion = "9.0.0.0", Notes = "ملاحظة <1> & 'ب'" }),
                Tuple.Create("renamed.update.json", new DbPatchSigner.Request { SqlPath = Sql, Name = "1234_renamed-Patch.sql" }),
            };
            foreach (var c in cases)
                c.Item2.SignedUtc = DateTime.ParseExact(FieldOf(PayloadOf(Golden("legacy", "dbpatch", c.Item1)), "signed_utc"), "yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture,
                    DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal);
            return cases;
        }

        /// <summary>
        /// Since the two keys (docs\TWO-KEYS.md, 2026-12-02): signed with the RELEASE key (here the test key) over "sonbola-dbpatch|" +
        /// payload, envelope {"payload","signature","key":"release"}, min_version raised to 1.7.9.0. Re-recorded ON PURPOSE on
        /// 2026-12-02 with that change; the old files are in Golden\legacy\dbpatch.
        /// </summary>
        [TestMethod]
        public void Database_update_files_are_the_recorded_bytes()
        {
            foreach (var c in DbPatchCases())
            {
                var r = c.Item2;
                Assert.IsNull(DbPatchSigner.Validate(r), c.Item1);
                SameBytes(Golden("dbpatch", c.Item1), DbPatchSigner.Build(r, File.ReadAllText(Sql, Encoding.UTF8), TestKey), c.Item1);
                Assert.AreEqual("1.7.9.0", r.MinVersion, "min_version raised");
                Assert.IsNull(DbPatchSigner.Check(File.ReadAllText(Golden("dbpatch", c.Item1), Encoding.UTF8), TestPublic), c.Item1 + " verifies with the test key as the release key");
            }

            // a key that is not Sonbola's release key is refused before anything is written
            string dir = Path.Combine(Path.GetTempPath(), "golden-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var refused = new DbPatchSigner.Request { SqlPath = Sql, Out = Path.Combine(dir, "x.update.json") };
                Assert.ThrowsException<InvalidOperationException>(() => DbPatchSigner.Sign(refused, TestKey));
                Assert.IsFalse(File.Exists(refused.Out));
                // with the test key as the release key the file is written, and verifies
                var ok = new DbPatchSigner.Request { SqlPath = Sql, Out = Path.Combine(dir, "y.update.json") };
                Assert.AreEqual(ok.Out, DbPatchSigner.Sign(ok, TestKey, TestPublic));
                Assert.IsNull(DbPatchSigner.Check(File.ReadAllText(ok.Out, Encoding.UTF8), TestPublic));
            }
            finally { Directory.Delete(dir, true); }
        }

        /// <summary>The old files (before 2026-12-02): the payload is unchanged, only the signing changed.</summary>
        [TestMethod]
        public void Legacy_database_update_files_still_come_from_the_same_payload()
        {
            var cases = DbPatchCases();
            cases[0].Item2.MinVersion = "1.2.3.4";   // the old files were not raised
            foreach (var c in cases)
            {
                string payload = DbPatchSigner.Payload(c.Item2, File.ReadAllText(Sql, Encoding.UTF8));
                SameBytes(Golden("legacy", "dbpatch", c.Item1), LicenceCore.Envelope(payload, LicenceCore.Sign(payload, TestKey)), "legacy " + c.Item1);
            }
        }

        [TestMethod]
        public void Database_update_min_version_is_raised_to_the_first_version_with_the_release_key()
        {
            Assert.AreEqual("1.7.9.0", DbPatchSigner.FirstVersionWithReleaseKey);
            Assert.AreEqual("1.7.9.0", DbPatchSigner.EffectiveMinVersion(""));
            Assert.AreEqual("1.7.9.0", DbPatchSigner.EffectiveMinVersion(null));
            Assert.AreEqual("1.7.9.0", DbPatchSigner.EffectiveMinVersion("1.7.8.0"));
            Assert.AreEqual("1.7.9.0", DbPatchSigner.EffectiveMinVersion("1.7.9.0"));
            Assert.AreEqual("1.8.0.0", DbPatchSigner.EffectiveMinVersion("1.8.0.0"), "a higher version entered is kept");
            Assert.AreEqual("2.0.0.0", DbPatchSigner.EffectiveMinVersion(" 2.0.0.0 "));
            Assert.IsNotNull(DbPatchSigner.Validate(new DbPatchSigner.Request { SqlPath = Sql, MaxVersion = "1.7.8.0" }), "a maximum below 1.7.9.0 reaches no program");
            Assert.IsNull(DbPatchSigner.Validate(new DbPatchSigner.Request { SqlPath = Sql, MaxVersion = "1.7.9.0" }));
            Assert.IsNotNull(DbPatchSigner.Validate(new DbPatchSigner.Request { SqlPath = Sql, MinVersion = "2.0.0.0", MaxVersion = "1.9.0.0" }), "max below min");
        }

        // ------------------------------------------------------------------ custom reports

        /// <summary>definition → the package file, &lt;code&gt;-v&lt;version&gt;.sonrpt (what the centre names it), re-recorded 2026-12-02.</summary>
        static readonly string[][] ReportCases =
        {
            new[] { "sales_by_customer", "example_sales_by_customer-v1.sonrpt" },
            new[] { "invoices_document", "example_invoices_document-v1.sonrpt" },
            new[] { "edge_cases", "golden_edge_cases-v3.sonrpt" },
        };

        /// <summary>
        /// Since the two keys: signed with the RELEASE key (the test key here) over "sonbola-report|" + payload, "key":"release".
        /// Re-recorded ON PURPOSE on 2026-12-02; the payloads are the scripts' (Golden\legacy\reports, the old packages).
        /// </summary>
        [TestMethod]
        public void Custom_report_packages_are_the_recorded_bytes()
        {
            foreach (var c in ReportCases)
            {
                string def = Golden("reports", c[0] + ".json");
                SameBytes(Golden("reports", c[1]), CustomReportSigner.Package(def, TestKey), c[0]);
                Assert.AreEqual(c[1], Path.GetFileName(CustomReportSigner.DefaultOut(def, CustomReportSigner.Read(def))), "the name the centre gives it");
                Assert.IsNull(CustomReportSigner.CheckText(File.ReadAllText(Golden("reports", c[1]), Encoding.UTF8), TestPublic), c[1]);
                // the old package: same payload, raw signature, no "key"
                SameBytes(Golden("legacy", "reports", c[0] + ".sonrpt"), CustomReportSigner.PackageLegacy(def, TestKey), "legacy " + c[0]);
                Assert.AreEqual(PayloadOf(Golden("legacy", "reports", c[0] + ".sonrpt")), PayloadOf(Golden("reports", c[1])), "the payload did not change");
            }
            // the edge case: no "format" and a record layout give format 2 at the end; " Record " and "SUM" are read loosely
            StringAssert.EndsWith(CustomReportSigner.Payload(Golden("reports", "edge_cases.json")), ",\"format\":2}");
        }

        /// <summary>
        /// Writes the re-recorded files into the SOURCE Golden folder, only when SONBOLA_RECORD_GOLDEN names it (a deliberate
        /// re-recording, docs in README «الفحوصات»). Inconclusive otherwise.
        /// </summary>
        [TestMethod]
        public void Record_golden_files_on_purpose()
        {
            string target = Environment.GetEnvironmentVariable("SONBOLA_RECORD_GOLDEN");
            if (string.IsNullOrWhiteSpace(target)) Assert.Inconclusive("set SONBOLA_RECORD_GOLDEN to Tests\\Golden to re-record");
            var utf8 = new UTF8Encoding(false);
            foreach (var c in DbPatchCases())
                File.WriteAllText(Path.Combine(target, "dbpatch", c.Item1), DbPatchSigner.Build(c.Item2, File.ReadAllText(Sql, Encoding.UTF8), TestKey), utf8);
            foreach (var c in ReportCases)
                File.WriteAllText(Path.Combine(target, "reports", c[1]), CustomReportSigner.Package(Golden("reports", c[0] + ".json"), TestKey), utf8);
        }

        [TestMethod]
        public void Custom_report_definitions_are_refused_as_the_script_refused_them()
        {
            string dir = Path.Combine(Path.GetTempPath(), "golden-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                Func<string, string> refusal = json =>
                {
                    string p = Path.Combine(dir, Guid.NewGuid().ToString("N") + ".json");
                    File.WriteAllText(p, json, new UTF8Encoding(false));
                    try { CustomReportSigner.Payload(p); return null; }
                    catch (InvalidOperationException ex) { return ex.Message; }
                };
                const string proc = "CREATE PROCEDURE dbo.custom_rpt_ok @group_id int AS SELECT 1";
                Func<string, string> def = extra => "{\"code\":\"ok\",\"version\":1,\"name_ar\":\"س\",\"category\":78,\"procedure\":\"" + proc + "\"" + extra + "}";
                Assert.IsNull(refusal(def("")), "a plain definition is fine");
                Assert.IsNull(refusal(def(",\"layout\":{\"kind\":\"table\"}")), "a table layout stays format 1");
                StringAssert.EndsWith(CustomReportSigner.Payload(WriteAndReturn(dir, def(""))), ",\"format\":1}");

                Assert.IsNotNull(refusal("{\"code\":\"ok\""), "broken JSON");
                Assert.IsNotNull(refusal(def(",\"format\":3")), "a newer format");
                Assert.IsNotNull(refusal(def("").Replace("\"code\":\"ok\"", "\"code\":\"o\"")), "a one-letter code");
                Assert.IsNotNull(refusal(def("").Replace("\"code\":\"ok\"", "\"code\":\"تقرير\"")), "an Arabic code");
                Assert.IsNotNull(refusal(def("").Replace("\"version\":1", "\"version\":0")), "version 0");
                Assert.IsNotNull(refusal(def("").Replace("\"name_ar\":\"س\"", "\"name_ar\":\"\"")), "no name");
                Assert.IsNotNull(refusal(def("").Replace("\"category\":78", "\"category\":83")), "not a reports tab");
                Assert.IsNotNull(refusal(def("").Replace("custom_rpt_ok", "custom_rpt_other")), "another procedure's name");
                Assert.IsNotNull(refusal(def("").Replace("@group_id int", "@company int")), "no @group_id");
                Assert.IsNotNull(refusal(def("").Replace("SELECT 1", "SELECT 1\\nGO\\nSELECT 2")), "GO");
                Assert.IsNotNull(refusal(def(",\"layout\":{\"kind\":\"chart\"}")), "an unknown layout kind");
                Assert.IsNotNull(refusal(def(",\"layout\":{\"kind\":\"record\"}")), "a record page without record_key");
                Assert.IsNotNull(refusal(def(",\"layout\":{\"kind\":\"record\",\"record_key\":\"id\",\"lines\":[{\"header_ar\":\"x\"}]}")), "a line without key");
                Assert.IsNotNull(refusal(def(",\"layout\":{\"kind\":\"record\",\"record_key\":\"id\",\"totals\":[{\"key\":\"t\",\"aggregate\":\"avg\"}]}")), "an aggregate other than sum / first");
                Assert.IsNotNull(refusal(def(",\"procedure_file\":\"missing.sql\"")), "a procedure file that is not there");
            }
            finally { Directory.Delete(dir, true); }
        }

        static string WriteAndReturn(string dir, string json)
        {
            string p = Path.Combine(dir, Guid.NewGuid().ToString("N") + ".json");
            File.WriteAllText(p, json, new UTF8Encoding(false));
            return p;
        }

        /// <summary>
        /// The desktop's own reader (Project 1's build, by reflection) takes a package the centre signed with Sonbola's RELEASE key.
        /// The tests never open the owner's keys folder: the key is read only from SONBOLA_RELEASE_KEY_FOR_TESTS, a plain release key
        /// the owner points to on purpose (else Inconclusive).
        /// </summary>
        [TestMethod]
        public void The_desktop_imports_a_report_the_centre_signed()
        {
            string key = Environment.GetEnvironmentVariable("SONBOLA_RELEASE_KEY_FOR_TESTS");
            if (string.IsNullOrWhiteSpace(key) || !File.Exists(key)) Assert.Inconclusive("SONBOLA_RELEASE_KEY_FOR_TESTS does not name a release key file");
            string repo = RepoTools.DesktopRepository();
            string exe = repo == null ? null : new[] { "Debug", "Release" }.Select(c => Path.Combine(repo, "Project 1", "bin", c, "Digital Wallet.exe")).FirstOrDefault(File.Exists);
            if (exe == null) Assert.Inconclusive("Project 1 is not built on this PC (Digital Wallet.exe)");
            MethodInfo read;
            try { read = Assembly.LoadFrom(exe).GetType("Project_1.DB.CustomReports", true).GetMethod("ReadPackageText", BindingFlags.Public | BindingFlags.Static); }
            catch (Exception ex) { Assert.Inconclusive("could not load the desktop's CustomReports: " + ex.Message); return; }
            Assert.IsNotNull(read, "CustomReports.ReadPackageText is gone from the desktop");
            foreach (var name in new[] { "sales_by_customer", "invoices_document" })
            {
                string package = CustomReportSigner.Package(Golden("reports", name + ".json"), LicenceCore.ReadKey(key));
                var args = new object[] { package, null, null };
                object spec;
                try { spec = read.Invoke(null, args); }
                catch (TargetInvocationException ex) { Assert.Inconclusive("the desktop's reader needs the running program: " + ex.InnerException.Message); return; }
                Assert.IsNotNull(spec, name + " refused by the desktop: " + args[2]);
            }
        }

        // ------------------------------------------------------------------ support codes and the phone page

        [TestMethod]
        public void Support_and_unlock_codes_are_the_recorded_ones()
        {
            byte[] secret = SupportCode.ReadSecret(Golden("support", "support-secret.txt"));
            int daily = 0, reset = 0;
            foreach (var line in File.ReadAllLines(Golden("support", "codes.tsv"), Encoding.UTF8).Where(l => l.Length > 0))
            {
                var f = line.Split('\t');
                if (f[0] == "daily")
                {
                    Assert.AreEqual(f[2], SupportCode.CodeFor(secret, DateTime.ParseExact(f[1], "yyyy-MM-dd", CultureInfo.InvariantCulture)), line);
                    daily++;
                }
                else
                {
                    Assert.IsTrue(SupportCode.ResetCodeValid(f[1]), line);
                    Assert.AreEqual(f[3], SupportCode.ResetUnlock(secret, f[1], f[2]), line);
                    reset++;
                }
            }
            Assert.AreEqual(4, daily); Assert.AreEqual(4, reset);
        }

        [TestMethod]
        public void Phone_page_is_the_recorded_page()
        {
            SameBytes(Golden("support", "support-code.html"), SupportCode.PhonePage(Golden("support", "support-secret.txt")), "support-code.html");
            Assert.IsFalse(SupportCode.PhonePage(Golden("support", "support-secret.txt")).Contains("__SECRET__"));
        }

        /// <summary>The page's own JavaScript gives the recorded codes (when Node.js is on the PC).</summary>
        [TestMethod]
        public void Phone_page_computes_the_same_codes_in_the_browser()
        {
            string node = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator)
                .Select(d => { try { return Path.Combine(d.Trim().Trim('"'), "node.exe"); } catch { return null; } })
                .FirstOrDefault(p => p != null && File.Exists(p));
            if (node == null) Assert.Inconclusive("Node.js is not on this PC");
            string html = SupportCode.PhonePage(Golden("support", "support-secret.txt"));
            string script = Regex.Match(html, "<script>(.*)</script>", RegexOptions.Singleline).Groups[1].Value;
            // the page's last lines touch the document: a stand-in for it
            script = "const document={getElementById:()=>({value:'',textContent:''})};" + Environment.NewLine + script;
            string dir = Path.Combine(Path.GetTempPath(), "golden-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var lines = File.ReadAllLines(Golden("support", "codes.tsv"), Encoding.UTF8).Where(l => l.Length > 0).Select(l => l.Split('\t')).ToList();
                var calls = new StringBuilder();
                foreach (var f in lines)
                    calls.Append(f[0] == "daily" ? "console.log(code(" + Js(f[1]) + "));\n" : "console.log(unlock(" + Js(f[1]) + "," + Js(f[2]) + "));\n");
                string js = Path.Combine(dir, "page.js");
                File.WriteAllText(js, script + "\n" + calls, new UTF8Encoding(false));
                var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(node, "\"" + js + "\"")
                { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true, StandardOutputEncoding = Encoding.UTF8 });
                string output = p.StandardOutput.ReadToEnd(), err = p.StandardError.ReadToEnd();
                p.WaitForExit();
                Assert.AreEqual(0, p.ExitCode, err);
                var got = output.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries).Select(s => s.Trim()).ToList();
                CollectionAssert.AreEqual(lines.Select(f => f[0] == "daily" ? f[2] : f[3]).ToList(), got);
            }
            finally { Directory.Delete(dir, true); }
        }

        static string Js(string s) { return Newtonsoft.Json.JsonConvert.ToString(s); }

        // ------------------------------------------------------------------ the keys

        [TestMethod]
        public void A_new_signing_key_is_a_pair_and_never_replaces_one()
        {
            string dir = Path.Combine(Path.GetTempPath(), "golden-" + Guid.NewGuid().ToString("N"));
            try
            {
                var k = KeyInventory.Catalog.First(x => x.File == "licence-private.xml");
                var n = KeyInventory.Generate(dir, k);
                Assert.IsTrue(LicenceCore.MatchesPublic(File.ReadAllText(n.PrivatePath), File.ReadAllText(n.PublicPath)));
                Assert.AreEqual(Path.Combine(dir, "licence-public.xml"), n.PublicPath);
                Assert.AreEqual(n.PublicXml, File.ReadAllText(n.PublicPath));
                StringAssert.Contains(n.Where, "Licence.cs");
                string before = File.ReadAllText(n.PrivatePath);
                Assert.ThrowsException<InvalidOperationException>(() => KeyInventory.Generate(dir, k));
                Assert.AreEqual(before, File.ReadAllText(n.PrivatePath), "an existing key is never replaced");
                Assert.ThrowsException<InvalidOperationException>(() => KeyInventory.Generate(dir, KeyInventory.Catalog.First(x => x.File == "support-secret.txt")));
                // the two keys (2026-12-02): the retired keys are never made again
                Assert.ThrowsException<InvalidOperationException>(() => KeyInventory.Generate(dir, KeyInventory.Catalog.First(x => x.File == "dbpatch-private.xml")));
                Assert.ThrowsException<InvalidOperationException>(() => KeyInventory.Generate(dir, KeyInventory.Catalog.First(x => x.File == "custom-reports-private.xml")));
                Assert.IsFalse(File.Exists(Path.Combine(dir, "dbpatch-private.xml")));
                Assert.IsFalse(File.Exists(Path.Combine(dir, "custom-reports-private.xml")));
                // once the keys file is there, no plain key it holds is made in its place
                File.Delete(n.PrivatePath);
                File.WriteAllText(Path.Combine(dir, KeyVault.FileName), "{}");
                Assert.ThrowsException<InvalidOperationException>(() => KeyInventory.Generate(dir, k));
                Assert.ThrowsException<InvalidOperationException>(() => KeyInventory.Generate(dir, KeyInventory.Catalog.First(x => x.File == "update-signing-private.xml")));
                Assert.IsFalse(File.Exists(n.PrivatePath));

                // «رمز الفني» (2026-12-02): the technicians' key is a random secret, made once, never replaced, never a signing key
                var tech = KeyInventory.Catalog.First(x => x.File == "tech-code-secret.txt");
                string tp = KeyInventory.GenerateSecret(dir, tech);
                string secret = File.ReadAllText(tp);
                Assert.AreEqual(32, Convert.FromBase64String(secret).Length);
                Assert.AreNotEqual(0xEF, File.ReadAllBytes(tp)[0], "no BOM: MainApp.csproj reads the text as it is");
                Assert.ThrowsException<InvalidOperationException>(() => KeyInventory.GenerateSecret(dir, tech));
                Assert.AreEqual(secret, File.ReadAllText(tp), "an existing secret is never replaced");
                Assert.ThrowsException<InvalidOperationException>(() => KeyInventory.Generate(dir, tech));
                Assert.ThrowsException<InvalidOperationException>(() => KeyInventory.GenerateSecret(dir, KeyInventory.Catalog.First(x => x.File == "support-secret.txt")));
                StringAssert.Contains(tech.SecretGoes, "tech_code_key");
            }
            finally { try { Directory.Delete(dir, true); } catch { } }
        }
    }
}
