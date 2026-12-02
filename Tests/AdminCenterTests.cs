using System;
using System.Collections;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace LicenceIssuer.Tests
{
    /// <summary>
    /// The rebuilt centre (2026-11-18) no longer references Sonbola Desktop. These tests hold it to the desktop instead: the
    /// same public keys, the same Verify, the same unlock code. The bytes the deleted scripts wrote are in GoldenTests.
    /// </summary>
    [TestClass]
    public class AdminCenterTests
    {
        /// <summary>Sonbola Desktop's repository, cloned beside this one (digital_gate), or null.</summary>
        static string RepoRoot()
        {
            return RepoTools.DesktopRepository();
        }

        static string TempDir()
        {
            string dir = Path.Combine(Path.GetTempPath(), "admin-centre-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            return dir;
        }

        static string TempKey(out string publicXml)
        {
            using (var rsa = new RSACryptoServiceProvider(2048)) { rsa.PersistKeyInCsp = false; publicXml = rsa.ToXmlString(false); return rsa.ToXmlString(true); }
        }

        static string Run(string exe, string args, out int exit)
        {
            var p = Process.Start(new ProcessStartInfo(exe, args)
            {
                UseShellExecute = false, RedirectStandardError = true, RedirectStandardOutput = true, CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
            });
            string o = p.StandardOutput.ReadToEnd(), e = p.StandardError.ReadToEnd();
            p.WaitForExit(); exit = p.ExitCode;
            return o + e;
        }

        // ------------------------------------------------------------------ the desktop's keys and Verify

        /// <summary>The public key constant in a desktop source file (one literal, or several joined by +).</summary>
        static string KeyIn(string file)
        {
            string src = File.ReadAllText(file);
            int at = src.IndexOf("PublicKeyXml =", StringComparison.Ordinal);
            Assert.IsTrue(at >= 0, "no PublicKeyXml in " + file);
            int end = src.IndexOf(';', at);
            var parts = Regex.Matches(src.Substring(at, end - at), "\"([^\"]*)\"").Cast<Match>().Select(m => m.Groups[1].Value);
            return string.Concat(parts);
        }

        [TestMethod]
        public void ProgramKeys_are_the_desktops_own()
        {
            string root = RepoRoot();
            if (root == null) Assert.Inconclusive("Project 1's source is not beside the tool");
            Assert.AreEqual(KeyIn(Path.Combine(root, "Project 1", "system_code", "Licence.cs")), ProgramKeys.Licence, "Licence.PublicKeyXml changed: copy it into ProgramKeys.cs");
            Assert.AreEqual(KeyIn(Path.Combine(root, "Project 1", "system_code", "DbPatches.cs")), ProgramKeys.DbPatch, "DbPatches.PublicKeyXml changed: copy it into ProgramKeys.cs");
            Assert.AreEqual(KeyIn(Path.Combine(root, "Project 1", "DB", "CustomReports.cs")), ProgramKeys.CustomReports, "CustomReports.PublicKeyXml changed: copy it into ProgramKeys.cs");
            // the release-signing key (2026-11-27): until the owner makes it, both sides are empty and the 2048-bit check below says so
            Assert.AreEqual(KeyIn(Path.Combine(root, "Project 1", "system_code", "AutoUpdate", "UpdateSignature.cs")), ProgramKeys.Update, "UpdateSignature.PublicKeyXml changed: copy it into ProgramKeys.cs");
            Assert.IsFalse(string.IsNullOrEmpty(ProgramKeys.Update), "the release-signing key is not generated yet: make update-signing-private.xml in «المفاتيح», then paste its public half into UpdateSignature.PublicKeyXml, ProgramKeys.Update and the admin site's RELEASE_PUBLIC_KEY");
            foreach (var k in new[] { ProgramKeys.Licence, ProgramKeys.DbPatch, ProgramKeys.CustomReports, ProgramKeys.Update })
                using (var rsa = new RSACryptoServiceProvider()) { rsa.FromXmlString(k); Assert.AreEqual(2048, rsa.KeySize); }
        }

        /// <summary>
        /// AppVerify.Verify and the desktop's Licence.Verify (loaded from Project 1's build by reflection) on the same files:
        /// broken, unsigned, tampered, the wrong key - and, when the owner's key is on the PC, valid files of every kind.
        /// </summary>
        [TestMethod]
        public void Verify_agrees_with_the_desktops_Licence_Verify()
        {
            string root = RepoRoot();
            string exe = root == null ? null : new[] { "Debug", "Release" }.Select(c => Path.Combine(root, "Project 1", "bin", c, "Digital Wallet.exe")).FirstOrDefault(File.Exists);
            if (exe == null) Assert.Inconclusive("Project 1 is not built on this PC (Digital Wallet.exe)");
            MethodInfo verify;
            try
            {
                var type = Assembly.LoadFrom(exe).GetType("Project_1.system_code.Licence", true);
                verify = type.GetMethod("Verify", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(string), typeof(string).MakeByRefType() }, null);
            }
            catch (Exception ex) { Assert.Inconclusive("could not load the desktop's Licence: " + ex.Message); return; }
            Assert.IsNotNull(verify, "Licence.Verify(string, out string) is gone from the desktop");

            string pub; string testKey = TempKey(out pub);
            string payload; string signed = LicenceCore.Build(Sample(LicenceKind.Normal), testKey, out payload);
            var files = new System.Collections.Generic.List<string>
            {
                "", "not json", "{}", "{\"payload\":\"x\"}", "{\"payload\":\"\",\"signature\":\"AAAA\"}",
                signed, signed.Replace("Standard", "Premium"), signed.Replace("\"signature\":\"", "\"signature\":\"AB"),
            };
            string keyPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "DigitalGate-keys", "licence-private.xml");
            bool real = File.Exists(keyPath);
            if (real)
            {
                string key = LicenceCore.ReadKey(keyPath);
                foreach (var kind in new[] { LicenceKind.Normal, LicenceKind.Trial, LicenceKind.Legacy })
                {
                    var r = Sample(kind);
                    files.Add(LicenceCore.Build(r, key, out payload));
                    r.DatabaseScope = true; r.InstallationId = Guid.NewGuid().ToString(); r.Devices = 5; r.Branches = 2;
                    files.Add(LicenceCore.Build(r, key, out payload));
                }
                // signed, but the payload lacks what makes a licence
                files.Add(LicenceCore.Envelope("{\"customer\":\"x\"}", LicenceCore.Sign("{\"customer\":\"x\"}", key)));
            }

            foreach (var f in files)
            {
                string mineError; var mine = AppVerify.Verify(f, out mineError);
                var args = new object[] { f, null };
                object theirs = verify.Invoke(null, args);
                string theirError = (string)args[1];
                Assert.AreEqual(theirError, mineError, "the reason differs for: " + f);
                Assert.AreEqual(theirs == null, mine == null, "accepted by one only: " + f);
                if (mine == null) continue;
                foreach (var field in typeof(LicenceInfo).GetFields())
                {
                    var tf = theirs.GetType().GetField(field.Name);
                    Assert.IsNotNull(tf, "the desktop's LicenceInfo has no " + field.Name);
                    Assert.AreEqual(Show(tf.GetValue(theirs)), Show(field.GetValue(mine)), field.Name + " differs for: " + f);
                }
                Assert.AreEqual(theirs.GetType().GetFields().Length, typeof(LicenceInfo).GetFields().Length, "the desktop's LicenceInfo has a field the centre does not know");
            }
            if (!real) Assert.Inconclusive("refusals agree; the owner's licence key is not on this PC, so valid files were not compared");
        }

        static string Show(object v)
        {
            var list = v as IEnumerable;
            if (list != null && !(v is string)) return "[" + string.Join(",", list.Cast<object>()) + "]";
            return Convert.ToString(v, CultureInfo.InvariantCulture);
        }

        static LicenceRequest Sample(LicenceKind kind)
        {
            return new LicenceRequest
            {
                Customer = "شركة الاختبار & <أخوان>'", Fingerprint = "3f9c1a2b4c.7e2d1f0a9b.1c2d3e4f5a", Tier = "Standard",
                Expires = kind == LicenceKind.Legacy ? new DateTime(9999, 12, 31) : DateTime.Today.AddYears(1), Kind = kind,
            };
        }

        // ------------------------------------------------------------------ the database updates

        [TestMethod]
        public void DbPatch_names_and_versions_follow_the_script()
        {
            string sql = Path.Combine(Path.GetTempPath(), "dbpatch-" + Guid.NewGuid().ToString("N") + ".sql");
            File.WriteAllText(sql, "SELECT 1;");
            try { NamesAndVersions(sql); } finally { File.Delete(sql); }
            Assert.IsNotNull(DbPatchSigner.Validate(new DbPatchSigner.Request { SqlPath = sql + ".gone", Name = "0065_update_groups.sql" }), "a missing file");
        }

        static void NamesAndVersions(string sql)
        {
            Func<string, string, string> v = (name, ver) => DbPatchSigner.Validate(new DbPatchSigner.Request { SqlPath = sql, Name = name, MinVersion = ver });
            Assert.IsNull(v("0065_update_groups.sql", ""));
            Assert.IsNull(v("1234_a-b_C.sql", "1.7.5.0"));
            Assert.IsNotNull(v("65_update.sql", ""));
            Assert.IsNotNull(v("0065_تحديث.sql", ""));
            Assert.IsNotNull(v("0065_update.txt", ""));
            Assert.IsNotNull(v("0065_update.sql", "1.7.5"));
        }

        // ------------------------------------------------------------------ the password reset

        static string WithLuhn(string nine)
        {
            for (int c = 0; c <= 9; c++) if (SupportCode.ResetCodeValid(nine + c)) return nine + c;
            throw new InvalidOperationException();
        }

        [TestMethod]
        public void Reset_request_codes_are_read_like_the_script()
        {
            string code = WithLuhn("482193075");
            Assert.IsTrue(SupportCode.ResetCodeValid(code));
            string arabic = new string(code.Select(ch => (char)('٠' + ch - '0')).ToArray());
            Assert.AreEqual(code, SupportCode.ResetDigits(arabic.Substring(0, 5) + " " + arabic.Substring(5)));
            Assert.AreEqual(code, SupportCode.ResetDigits(new string(code.Select(ch => (char)('۰' + ch - '0')).ToArray())));
            Assert.AreEqual(code, SupportCode.ResetDigits(code.Substring(0, 5) + "-" + code.Substring(5)));
            for (int i = 0; i < 10; i++)
            {
                var wrong = code.ToCharArray(); wrong[i] = (char)('0' + (wrong[i] - '0' + 1) % 10);
                Assert.IsFalse(SupportCode.ResetCodeValid(new string(wrong)), "one misheard digit must be caught (" + i + ")");
            }
            Assert.IsFalse(SupportCode.ResetCodeValid(code.Substring(1)));
            Assert.IsFalse(SupportCode.ResetCodeValid(code + "0"));
            Assert.IsFalse(SupportCode.ResetCodeValid("12345a7890"));
        }

        // ------------------------------------------------------------------ the keys

        [TestMethod]
        public void Key_inventory_checks_each_key_against_the_program_and_never_overwrites_a_backup()
        {
            string dir = TempDir(), usb = TempDir();
            try
            {
                string pub; File.WriteAllText(Path.Combine(dir, "licence-private.xml"), TempKey(out pub));
                File.WriteAllText(Path.Combine(dir, "custom-reports-private.xml"), "not a key");
                File.WriteAllText(Path.Combine(dir, "support-secret.txt"), "s");
                Directory.CreateDirectory(Path.Combine(dir, "sonbola-support"));
                File.WriteAllText(Path.Combine(dir, "sonbola-support", "update-signing.key"), "k");
                File.WriteAllText(Path.Combine(dir, "notes.txt"), "n");

                var list = KeyInventory.Scan(dir);
                Func<string, KeyInventory.Entry> of = f => list.First(e => e.Known != null && e.Known.File == f);
                Assert.AreEqual(KeyInventory.State.Mismatch, of("licence-private.xml").State, "a test key is not the one Sonbola carries");
                Assert.AreEqual(KeyInventory.State.Unreadable, of("custom-reports-private.xml").State);
                Assert.AreEqual(KeyInventory.State.Present, of("support-secret.txt").State);
                Assert.AreEqual(KeyInventory.State.Missing, of("dbpatch-private.xml").State);
                Assert.AreEqual(KeyInventory.State.Present, of(Path.Combine("sonbola-support", "update-signing.key")).State);
                var other = list.Single(e => e.Known == null);
                Assert.AreEqual("notes.txt", other.Name);
                Assert.AreEqual(KeyInventory.Catalog.Length + 1, list.Count);

                var now = new DateTime(2026, 11, 18, 9, 30, 0);
                string copy = KeyInventory.Backup(dir, usb, now);
                Assert.AreEqual(Path.Combine(usb, "DigitalGate-keys-2026-11-18-0930"), copy);
                Assert.IsTrue(File.Exists(Path.Combine(copy, "sonbola-support", "update-signing.key")));
                CollectionAssert.AreEqual(File.ReadAllBytes(Path.Combine(dir, "licence-private.xml")), File.ReadAllBytes(Path.Combine(copy, "licence-private.xml")));
                Assert.ThrowsException<IOException>(() => KeyInventory.Backup(dir, usb, now), "a second backup in the same minute must not overwrite the first");
            }
            finally { try { Directory.Delete(dir, true); Directory.Delete(usb, true); } catch { } }
        }

        [TestMethod]
        public void The_owners_real_keys_are_the_ones_Sonbola_carries()
        {
            string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "DigitalGate-keys");
            if (!Directory.Exists(folder)) Assert.Inconclusive("no keys folder on this PC");
            foreach (var k in KeyInventory.Catalog.Where(k => k.ProgramPublicKey != null))
            {
                var e = KeyInventory.Check(k, folder);
                if (e.State == KeyInventory.State.Missing || e.State == KeyInventory.State.InVault) continue;   // after the migration the plain key is gone
                Assert.AreEqual(KeyInventory.State.Ok, e.State, k.File + ": " + e.StateText);
            }
        }

        // ------------------------------------------------------------------ the register

        [TestMethod]
        public void Licences_needing_renewal_are_the_newest_of_each_customer_and_leave_trials_out()
        {
            string dir = TempDir(), was = Settings.Folder;
            try
            {
                Settings.Folder = dir;
                Action<string, string, LicenceKind, int> add = (customer, fp, kind, days) =>
                {
                    var r = new LicenceRequest { Customer = customer, Fingerprint = fp, Kind = kind, Expires = DateTime.Today.AddDays(days), LicenceId = "L-" + customer + days };
                    if (kind == LicenceKind.Legacy) r.Expires = new DateTime(9999, 12, 31);
                    LicenceCore.AppendRegister(Settings.RegisterPath, LicenceCore.RowFor(r, Path.Combine(dir, customer + ".lic"), DateTime.Now));
                };
                const string fp = "3f9c1a2b4c.7e2d1f0a9b.1c2d3e4f5a";
                add("أ", fp, LicenceKind.Normal, -20);    // renewed below: the newer row counts
                add("أ", fp, LicenceKind.Normal, 10);
                add("ب", fp, LicenceKind.Normal, -5);
                add("ج", fp, LicenceKind.Normal, -100);   // too long ago
                add("د", fp, LicenceKind.Trial, 3);       // a trial
                add("هـ", fp, LicenceKind.Normal, 200);   // fine
                add("و", fp, LicenceKind.Legacy, 0);      // permanent
                add("ز", fp, LicenceKind.Normal, 30);     // the last day of the window
                add("ح", fp, LicenceKind.Normal, 40);
                add("ح", fp, LicenceKind.Normal, -2);     // its newest row expired

                var rows = RegisterStore.Rows(true);
                Assert.IsNull(RegisterStore.Error);
                Assert.AreEqual(10, rows.Count);
                Assert.AreEqual("ح", rows[0].Data.Customer, "newest first");
                Assert.AreEqual(RegisterStore.Status.Permanent, rows.First(r => r.Data.Customer == "و").Status);
                Assert.AreEqual(RegisterStore.Status.Expiring, rows.First(r => r.Data.Customer == "ز").Status);
                Assert.AreEqual("ينتهي خلال 10 يوم", rows.First(r => r.Data.Customer == "أ").StatusText);
                var due = RegisterStore.NeedingRenewal().Select(r => r.Data.Customer).ToArray();
                CollectionAssert.AreEqual(new[] { "ب", "ح", "أ", "ز" }, due);
                Assert.AreSame(rows, RegisterStore.Rows(), "an unchanged file is not read again");
            }
            finally { Settings.Folder = was; RegisterStore.Rows(true); try { Directory.Delete(dir, true); } catch { } }
        }

        // ------------------------------------------------------------------ price quotes

        [TestMethod]
        public void Quote_lines_use_the_approved_prices_and_numbers_follow_the_folder()
        {
            var items = PriceQuote.DefaultItems(3);
            Assert.AreEqual(3 * 220 + 230 + 120, PriceQuote.Sum(items));
            Assert.AreEqual("3 نسخة", items[0].Quantity);
            Assert.AreEqual("660", items[0].Total);
            Assert.IsTrue(items.Where(i => i.Included).All(i => i.Total == "" && i.UnitPrice == ""));
            var extra = new PriceQuote.Item { Name = "تدريب", Count = 2, UnitPrice = "37.5" };
            PriceQuote.Recompute(extra);
            Assert.AreEqual("75", extra.Total);
            extra.UnitPrice = "12.25"; PriceQuote.Recompute(extra);
            Assert.AreEqual("24.5", extra.Total);

            string dir = TempDir();
            try
            {
                var today = new DateTime(2026, 11, 18);
                Assert.AreEqual("SON-2026-101", PriceQuote.NextNumber(dir, today));
                foreach (var n in new[] { "SON-2026-105", "SON-2026-103", "SON-2025-900", "other" })
                    File.WriteAllText(Path.Combine(dir, n + ".json"), Newtonsoft.Json.JsonConvert.SerializeObject(new PriceQuote.Quote { Number = n }));
                File.WriteAllText(Path.Combine(dir, "broken.json"), "{");
                Assert.AreEqual("SON-2026-106", PriceQuote.NextNumber(dir, today));
                Assert.AreEqual("SON-2025-901", PriceQuote.NextNumber(dir, new DateTime(2025, 1, 1)));
            }
            finally { try { Directory.Delete(dir, true); } catch { } }
            Assert.AreEqual("عرض سعر - شركة _ج_ - SON-2026-101", PriceQuote.FileStem(new PriceQuote.Quote { Client = "شركة /ج:", Number = "SON-2026-101" }));
        }

        /// <summary>The whole way: the screen's data → JSON → build-quote.py --data → a .docx that says what the screen said.</summary>
        [TestMethod]
        public void Quote_builds_a_docx_with_the_screens_data()
        {
            if (RepoTools.FindPython() == null) Assert.Inconclusive("Python is not on this PC");
            string script = RepoTools.Script(Path.Combine("price-quote", "build-quote.py"));
            if (script == null || !File.Exists(script)) Assert.Inconclusive("price-quote\\build-quote.py not found");
            string dir = TempDir();
            try
            {
                var items = PriceQuote.DefaultItems(4);
                items.Add(new PriceQuote.Item { Name = "بند اختبار فريد", Description = "وصف البند", Quantity = "مرة واحدة", Count = 1, UnitPrice = "55" });
                PriceQuote.Recompute(items[items.Count - 1]);
                string total = PriceQuote.Money(PriceQuote.Sum(items));
                var q = new PriceQuote.Quote { Client = "مؤسسة الاختبار التجريبية", Number = "SON-2026-777", Date = "18 / 11 / 2026", ValidUntil = "18 / 12 / 2026", Total = total, Renew = total, Items = items };
                var o = PriceQuote.BuildAsync(q, dir).GetAwaiter().GetResult();
                Assert.IsTrue(o.Ok, o.Message);
                Assert.IsTrue(File.Exists(o.Json));
                string xml;
                using (var zip = ZipFile.OpenRead(o.Docx))
                using (var r = new StreamReader(zip.GetEntry("word/document.xml").Open(), Encoding.UTF8)) xml = r.ReadToEnd();
                string text = Regex.Replace(xml, "<[^>]+>", "");
                foreach (var s in new[] { "مؤسسة الاختبار التجريبية", "SON-2026-777", "بند اختبار فريد", "4 نسخة", "1285 $", "4 نسخ من سنبلة ديسكتوب", "وربط النسخ وتسليم" })
                    StringAssert.Contains(text, s, "the quote lacks " + s);
                Assert.AreEqual("1285", total, "4 × 220 + 230 + 120 + 55");
                Assert.IsFalse(text.Contains("نسختان"), "the introduction must follow the copies, not say two");
                var back = PriceQuote.Load(o.Json);
                Assert.AreEqual(items.Count, back.Items.Count);
                Assert.AreEqual("SON-2026-778", PriceQuote.NextNumber(dir, new DateTime(2026, 11, 18)));
            }
            finally { try { Directory.Delete(dir, true); } catch { } }
        }

        /// <summary>The owner's notes of 2026-11-22: only the lines «في العرض» reach the document and its text follows them (a
        /// desktop-only offer says nothing of the web or the server), the approval / signature page is gone, and a right-aligned
        /// paragraph is written as Word reads it in a right-to-left paragraph (jc «left» = the start, the right edge).</summary>
        [TestMethod]
        public void Quote_document_follows_the_ticked_lines_and_reads_right_to_left()
        {
            if (RepoTools.FindPython() == null) Assert.Inconclusive("Python is not on this PC");
            string script = RepoTools.Script(Path.Combine("price-quote", "build-quote.py"));
            if (script == null || !File.Exists(script)) Assert.Inconclusive(@"price-quote\build-quote.py not found");
            string dir = TempDir();
            try
            {
                var items = PriceQuote.DefaultItems(1);
                foreach (var i in items) i.Selected = i.Key == "desktop";
                string total = PriceQuote.Money(PriceQuote.Sum(items));
                Assert.AreEqual("220", total, "lines out of the offer add nothing");
                var q = new PriceQuote.Quote { Client = "مؤسسة الديسكتوب وحده", Number = "SON-2026-555", Date = "22 / 11 / 2026", ValidUntil = "31 / 12 / 2026", Total = total, Renew = total, Items = items };
                var o = PriceQuote.BuildAsync(q, dir).GetAwaiter().GetResult();
                Assert.IsTrue(o.Ok, o.Message);
                string xml;
                using (var zip = ZipFile.OpenRead(o.Docx))
                using (var r = new StreamReader(zip.GetEntry("word/document.xml").Open(), Encoding.UTF8)) xml = r.ReadToEnd();
                string text = Regex.Replace(xml, "<[^>]+>", "");
                foreach (var s in new[] { "نسخة واحدة من سنبلة ديسكتوب", "1 نسخة", "220 $", "خطة التنفيذ", "الشروط والأحكام" })
                    StringAssert.Contains(text, s, "the quote lacks " + s);
                foreach (var s in new[] { "سنبلة ويب", "VPS", "مواصفات الخادم", "سنبلة AI", "الدعم الفني والمتابعة", "التقارير الخاصة", "دليل الحسابات", "عن شركة سنبلة للحلول الرقمية", "التوقيع", "بدون مقابل" })
                    Assert.IsFalse(text.Contains(s), "a desktop-only quote still says " + s);
                var heading = Regex.Match(xml, @"<w:p>(?:(?!</w:p>).)*?تفصيل الأسعار");
                Assert.IsTrue(heading.Success);
                StringAssert.Contains(heading.Value, "<w:jc w:val=\"left\"/>", "a right-aligned heading in a bidi paragraph is jc left");
            }
            finally { try { Directory.Delete(dir, true); } catch { } }
        }

        /// <summary>«العقود» (2026-11-22): a contract takes the quote's ticked lines and total, numbers itself CON-yyyy-NNN, runs a
        /// year, and build-contract.py writes the parties, the court and the special terms - and nothing of a line left out.</summary>
        [TestMethod]
        public void Contract_is_built_from_the_quotes_ticked_lines()
        {
            var items = PriceQuote.DefaultItems(3);
            foreach (var i in items) i.Selected = i.Key == "desktop" || i.Key == "support";
            var quote = new PriceQuote.Quote { Client = "شركة العقد التجريبية", Number = "SON-2026-321", Date = "20 / 11 / 2026", Items = items };
            var d = Contract.FromQuote(quote);
            Assert.AreEqual(2, d.Items.Count, "only the lines in the offer");
            Assert.AreEqual("660", d.Total);
            Assert.AreEqual("شركة العقد التجريبية", d.Second.Name);
            Assert.AreEqual("SON-2026-321", d.QuoteNumber);
            Assert.AreEqual(new DateTime(2027, 11, 30), Contract.EndOf(new DateTime(2026, 12, 1)));
            Assert.IsNotNull(Contract.Validate(new Contract.Doc { Number = "x", Second = new Contract.Party { Name = "ع" } }), "no lines is refused");

            if (RepoTools.FindPython() == null) Assert.Inconclusive("Python is not on this PC");
            string script = RepoTools.Script(Path.Combine("price-quote", "build-contract.py"));
            if (script == null || !File.Exists(script)) Assert.Inconclusive(@"price-quote\build-contract.py not found");
            string dir = TempDir();
            try
            {
                Assert.AreEqual("CON-2026-101", Contract.NextNumber(dir, new DateTime(2026, 11, 22)));
                d.Number = "CON-2026-777"; d.Date = "22 / 11 / 2026"; d.Start = "01 / 12 / 2026"; d.End = "30 / 11 / 2027";
                d.First = new Contract.Party { Name = "شركة سنبلة للحلول الرقمية", Rep = "ممثل سنبلة", Title = "المدير العام" };
                d.Second.Reg = "1010 223 344"; d.Second.Rep = "ممثل العميل";
                d.Court = "محاكم مدينة الاختبار"; d.Special = "شرط خاص أول\r\nشرط خاص ثانٍ";
                var o = Contract.BuildAsync(d, dir).GetAwaiter().GetResult();
                Assert.IsTrue(o.Ok, o.Message);
                string xml;
                using (var zip = ZipFile.OpenRead(o.Docx))
                using (var r = new StreamReader(zip.GetEntry("word/document.xml").Open(), Encoding.UTF8)) xml = r.ReadToEnd();
                string text = Regex.Replace(xml, "<[^>]+>", "");
                foreach (var s in new[] { "عقد اشتراك وخدمات", "CON-2026-777", "شركة العقد التجريبية", "SON-2026-321", "660 $", "3 نسخ من سنبلة ديسكتوب",
                                          "محاكم مدينة الاختبار", "شرط خاص أول", "شرط خاص ثانٍ", "ممثل العميل", "المدير العام", "‎1010 223 344‎", "الدعم الفني" })
                    StringAssert.Contains(text, s, "the contract lacks " + s);
                foreach (var s in new[] { "سنبلة ويب", "VPS", "سنبلة AI", "دليل الحسابات" })
                    Assert.IsFalse(text.Contains(s), "a line left out still shows: " + s);
                var back = Contract.Load(o.Json);
                Assert.AreEqual("CON-2026-777", back.Number); Assert.AreEqual(2, back.Items.Count); Assert.AreEqual("1010 223 344", back.Second.Reg);
                Assert.AreEqual("CON-2026-778", Contract.NextNumber(dir, new DateTime(2026, 11, 22)));
            }
            finally { try { Directory.Delete(dir, true); } catch { } }
        }

        /// <summary>
        /// A contract with no quote (owner 2026-11-22: «مش شرط اكون مرسل عرض سعر ممكن العقد مباشرة») and empty fields («اذا الحقل
        /// فارغ ما تضيفه في العقد»): a typed line, no register / tax / payment - none of their headings shows, no quote is named.
        /// The footer stays a left-to-right line (the mail icon beside the address) and a section's number comes before its title.
        /// </summary>
        [TestMethod]
        public void Contract_without_a_quote_leaves_out_empty_fields()
        {
            var line = new PriceQuote.Item { Name = "تدريب الموظفين في الموقع", Count = 2, Unit = "يوم", UnitPrice = "75" };
            PriceQuote.Recompute(line);
            var d = new Contract.Doc { Number = "CON-2026-555", Date = "22 / 11 / 2026", Start = "01 / 12 / 2026", End = "30 / 11 / 2027",
                                       Payment = "", Items = new System.Collections.Generic.List<PriceQuote.Item> { line } };
            d.First = new Contract.Party { Name = "شركة سنبلة للحلول الرقمية" };
            d.Second = new Contract.Party { Name = "مؤسسة دون عرض" };
            d.Total = PriceQuote.Money(PriceQuote.Sum(d.Items));
            Assert.IsNull(Contract.Validate(d), "a contract needs no quote, no register, no tax number and no payment text");

            if (RepoTools.FindPython() == null) Assert.Inconclusive("Python is not on this PC");
            string script = RepoTools.Script(Path.Combine("price-quote", "build-contract.py"));
            if (script == null || !File.Exists(script)) Assert.Inconclusive(@"price-quote\build-contract.py not found");
            string dir = TempDir();
            try
            {
                var o = Contract.BuildAsync(d, dir).GetAwaiter().GetResult();
                Assert.IsTrue(o.Ok, o.Message);
                string xml, footer;
                using (var zip = ZipFile.OpenRead(o.Docx))
                {
                    using (var r = new StreamReader(zip.GetEntry("word/document.xml").Open(), Encoding.UTF8)) xml = r.ReadToEnd();
                    using (var r = new StreamReader(zip.GetEntry("word/footer1.xml").Open(), Encoding.UTF8)) footer = r.ReadToEnd();
                }
                string text = Regex.Replace(xml, "<[^>]+>", "");
                foreach (var s in new[] { "مؤسسة دون عرض", "تدريب الموظفين في الموقع", "150 $", "سداد قيمة العقد." })
                    StringAssert.Contains(text, s, "the contract lacks " + s);
                foreach (var s in new[] { "رقم السجل التجاري", "الرقم الضريبي", "طريقة السداد", "عرض السعر رقم", "يمثّلها", "الهاتف" })
                    Assert.IsFalse(text.Contains(s), "an empty field still shows: " + s);
                StringAssert.Contains(footer, "<w:bidi w:val=\"0\"/>", "the footer must stay left to right (the mail icon beside the address)");

                // a numbered section of the quote: «01» first in the paragraph, so it shows at the title's right (owner: «رقم العنوان بعده وليس قبله»)
                var q = new PriceQuote.Quote { Client = "مؤسسة دون عرض", Number = "SON-2026-555", Date = "22 / 11 / 2026", ValidUntil = "22 / 12 / 2026", Items = PriceQuote.DefaultItems(2) };
                q.Total = q.Renew = PriceQuote.Money(PriceQuote.Sum(q.Items));
                var qo = PriceQuote.BuildAsync(q, dir).GetAwaiter().GetResult();
                Assert.IsTrue(qo.Ok, qo.Message);
                string qxml;
                using (var zip = ZipFile.OpenRead(qo.Docx))
                using (var r = new StreamReader(zip.GetEntry("word/document.xml").Open(), Encoding.UTF8)) qxml = r.ReadToEnd();
                var heading = Regex.Match(qxml, "<w:p>(?:(?!</w:p>).)*?>01</w:t>(?:(?!</w:p>).)*?</w:p>").Value;
                Assert.AreNotEqual("", heading, "the quote has no section 01");
                int num = heading.IndexOf(">01</w:t>", StringComparison.Ordinal);
                var arabic = Regex.Match(heading, "<w:t[^>]*>[؀-ۿ]");
                Assert.IsTrue(arabic.Success && num < arabic.Index, "a section's number comes before its title");
            }
            finally { try { Directory.Delete(dir, true); } catch { } }
        }

        /// <summary>«بدون مقابل» keeps the price (unticking gives it back) and a quote saved before units and kinds opens the same.</summary>
        [TestMethod]
        public void Quote_free_line_keeps_its_price_and_an_old_quote_opens()
        {
            var vps = PriceQuote.DefaultItems(2).Find(i => i.Key == "vps");
            Assert.AreEqual("1 خادم", vps.Quantity);
            vps.Included = true; PriceQuote.Recompute(vps);
            Assert.AreEqual("", vps.Total); Assert.AreEqual("230", vps.UnitPrice);
            Assert.AreEqual(0m, PriceQuote.Sum(new[] { vps }));
            vps.Included = false; PriceQuote.Recompute(vps);
            Assert.AreEqual("230", vps.Total);

            string dir = TempDir();
            try
            {
                string old = Path.Combine(dir, "old.json");
                File.WriteAllText(old, "{\"client\":\"ع\",\"number\":\"SON-2026-101\",\"items\":[" +
                    "{\"name\":\"ترخيص سنبلة ديسكتوب — الإصدار الشامل\",\"quantity\":\"3 نسخة\",\"count\":3,\"unit_price\":\"220\",\"total\":\"660\",\"included\":false}," +
                    "{\"name\":\"الدعم الفني والمتابعة\",\"quantity\":\"12 شهراً\",\"count\":1,\"unit_price\":\"\",\"total\":\"\",\"included\":true}," +
                    "{\"name\":\"إعداد وربط التقارير الخاصة\",\"quantity\":\"حسب الحاجة\",\"count\":1,\"included\":true}," +
                    "{\"name\":\"تجهيز واستضافة خادم افتراضي خاص (VPS)\",\"quantity\":\"خادم واحد\",\"count\":1,\"unit_price\":\"230\",\"total\":\"230\",\"included\":false}]}", new UTF8Encoding(false));
                var q = PriceQuote.Load(old);
                Assert.IsTrue(q.Items.All(i => i.Selected), "an old quote's lines are all in the offer");
                CollectionAssert.AreEqual(new[] { "desktop", "support", "reports", "vps" }, q.Items.Select(i => i.Key).ToArray());
                CollectionAssert.AreEqual(new[] { "3 نسخة", "12 شهراً", "حسب الحاجة", "1 خادم" }, q.Items.Select(i => i.Quantity).ToArray());
                Assert.AreEqual(890m, PriceQuote.Sum(q.Items));
                Assert.IsNotNull(PriceQuote.Validate(new PriceQuote.Quote { Client = "ع", Number = "1", Items = q.Items.Select(i => { i.Selected = false; return i; }).ToList() }), "nothing ticked is refused");
            }
            finally { try { Directory.Delete(dir, true); } catch { } }
        }
    }
}
