using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace LicenceIssuer
{
    /// <summary>
    /// Licences.csv read once and kept while the file is unchanged (its size and time), newest first, each row with its state.
    /// The old register re-read the file from the disk on every key typed in the search box.
    /// </summary>
    public static class RegisterStore
    {
        public enum Status { Valid, Expiring, Expired, Permanent, Unknown }

        public sealed class Row
        {
            public LicenceCore.RegisterRow Data;
            public DateTime? Expires;
            public int DaysLeft;
            public Status Status;
            public string Search;   // every cell, lower case, for the filter
            public string StatusText
            {
                get
                {
                    switch (Status)
                    {
                        case Status.Permanent: return "دائم";
                        case Status.Expired: return "منتهٍ منذ " + (-DaysLeft) + " يوم";
                        case Status.Expiring: return DaysLeft == 0 ? "ينتهي اليوم" : "ينتهي خلال " + DaysLeft + " يوم";
                        case Status.Valid: return "سارٍ";
                        default: return "";
                    }
                }
            }
        }

        static string loadedPath; static long loadedSize; static DateTime loadedTime; static List<Row> rows = new List<Row>();
        public static string Error { get; private set; }

        public const int ExpiringDays = 30;

        public static List<Row> Rows(bool reload = false)
        {
            string path = Settings.RegisterPath;
            try
            {
                if (!File.Exists(path)) { rows = new List<Row>(); loadedPath = path; Error = null; return rows; }
                var fi = new FileInfo(path);
                if (!reload && path == loadedPath && fi.Length == loadedSize && fi.LastWriteTimeUtc == loadedTime) return rows;
                var list = LicenceCore.ReadRegister(path);
                var today = DateTime.Today;
                var result = new List<Row>(list.Count);
                for (int i = list.Count - 1; i >= 0; i--)
                {
                    var d = list[i];
                    var r = new Row { Data = d };
                    DateTime ex;
                    if (d.Expires == "دائم" || (d.Expires ?? "").StartsWith("9999")) r.Status = Status.Permanent;
                    else if (DateTime.TryParseExact(d.Expires, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out ex))
                    {
                        r.Expires = ex; r.DaysLeft = (int)(ex.Date - today).TotalDays;
                        r.Status = r.DaysLeft < 0 ? Status.Expired : r.DaysLeft <= ExpiringDays ? Status.Expiring : Status.Valid;
                    }
                    else r.Status = Status.Unknown;
                    r.Search = string.Join("\u0001", d.Cells()).ToLowerInvariant();
                    result.Add(r);
                }
                rows = result; loadedPath = path; loadedSize = fi.Length; loadedTime = fi.LastWriteTimeUtc; Error = null;
            }
            catch (Exception ex) { Error = ex.Message; }
            return rows;
        }

        /// <summary>
        /// The licences to act on: the newest row of each customer and fingerprint (a renewal is a newer row of the same licence),
        /// trial files left out, expiring within 30 days or expired within the last 60.
        /// </summary>
        public static List<Row> NeedingRenewal()
        {
            var seen = new HashSet<string>();
            var list = new List<Row>();
            foreach (var r in Rows())
            {
                string key = (r.Data.Customer ?? "") + "|" + (r.Data.Fingerprint ?? "");
                if (!seen.Add(key)) continue;
                if (r.Data.Kind == "تجريبي") continue;
                if (r.Status == Status.Expiring || (r.Status == Status.Expired && r.DaysLeft >= -60)) list.Add(r);
            }
            return list.OrderBy(r => r.DaysLeft).ToList();
        }
    }
}
