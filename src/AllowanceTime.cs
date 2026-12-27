// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System;
using System.Globalization;
using System.IO;

namespace Pacer
{
    internal sealed class AllowanceTimeChoice
    {
        readonly string file;
        bool damaged;
        internal int? Minutes { get; private set; }
        internal DateTimeOffset Changed { get; private set; }
        internal bool AwaitReading { get; private set; }
        internal string Warning { get; private set; }

        internal AllowanceTimeChoice(string directory)
        {
            file = Path.Combine(directory, "allowance-time.txt");
            try
            {
                if (new FileInfo(file).Length > 128) throw new FormatException();
                var fields = File.ReadAllText(file).Trim().Split('|');
                if (fields.Length != 4 || fields[0] != "1" || (fields[3] != "keep" && fields[3] != "renew"))
                    throw new FormatException();
                int? minutes = null;
                if (fields[1] != "auto")
                {
                    int value = int.Parse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture);
                    if (value >= 1440) throw new FormatException();
                    minutes = value;
                }
                Changed = DateTimeOffset.ParseExact(fields[2], "o", CultureInfo.InvariantCulture);
                AwaitReading = fields[3] == "renew";
                Minutes = minutes;
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
            catch (Exception ex)
            {
                if (ex is FormatException || ex is OverflowException || ex is ArgumentException)
                {
                    damaged = true;
                    Warning = "Invalid allowance time. Using Automatic. Save a time to repair it.";
                }
                else if (ex is IOException || ex is UnauthorizedAccessException)
                    Warning = "Cannot read the allowance time. Check permissions and restart.";
                else throw;
            }
        }

        internal bool Save(int? minutes, DateTimeOffset now, bool awaitReading)
        {
            if (minutes < 0 || minutes >= 1440) return false;
            string temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                try
                {
                    File.WriteAllText(temp, string.Format(CultureInfo.InvariantCulture, "1|{0}|{1:o}|{2}",
                        minutes.HasValue ? minutes.Value.ToString(CultureInfo.InvariantCulture) : "auto",
                        now, awaitReading ? "renew" : "keep"));
                    if (File.Exists(file)) File.Replace(temp, file, damaged ? temp + ".damaged" : null);
                    else File.Move(temp, file);
                }
                finally { if (File.Exists(temp)) File.Delete(temp); }
            }
            catch (Exception ex)
            {
                if (!(ex is IOException || ex is UnauthorizedAccessException)) throw;
                Warning = "Cannot save the allowance time. Check folder permissions and try again.";
                return false;
            }
            Minutes = minutes;
            Changed = now;
            AwaitReading = awaitReading;
            damaged = false;
            Warning = null;
            return true;
        }
    }

    internal static class AllowanceClock
    {
        // Gaps advance to the first valid minute. A repeated minute occurs once,
        // at the later instant, regardless of which offset is standard time.
        internal static DateTimeOffset Local(DateTime wall, TimeZoneInfo zone)
        {
            wall = DateTime.SpecifyKind(wall, DateTimeKind.Unspecified);
            while (zone.IsInvalidTime(wall)) wall = wall.AddMinutes(1);
            if (zone.IsAmbiguousTime(wall))
            {
                var offsets = zone.GetAmbiguousTimeOffsets(wall);
                return new DateTimeOffset(wall, offsets[0] < offsets[1] ? offsets[0] : offsets[1]);
            }
            return TimeZoneInfo.ConvertTime(new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(wall, zone)), zone);
        }

        // Full local days have equal weight. Only the two edges need prorating.
        internal static DateTimeOffset PeriodWeights(DateTimeOffset at, DateTimeOffset reset, TimeZoneInfo zone,
            int minutes, out decimal first, out decimal total, DateTimeOffset? windowStart = null)
        {
            var weekStart = windowStart ?? reset.AddHours(-168);
            var wall = TimeZoneInfo.ConvertTime(at, zone).Date.AddMinutes(minutes);
            if (Local(wall, zone) > at) wall = wall.AddDays(-1);
            var start = Local(wall, zone);
            first = total = 0;
            var next = reset;
            while (start < reset)
            {
                if (total > 0)
                {
                    int whole = (reset.Date - wall.Date).Days - 1;
                    if (whole > 0)
                    {
                        total += whole;
                        wall = wall.AddDays(whole);
                        start = Local(wall, zone);
                    }
                }
                if (wall.Date == DateTime.MaxValue.Date)
                {
                    decimal final = (decimal)(reset - start).Ticks / TimeSpan.TicksPerDay;
                    if (total == 0) first = final;
                    total += final;
                    break;
                }
                wall = wall.AddDays(1);
                var end = Local(wall, zone);
                var from = start < weekStart ? weekStart : start;
                var to = end > reset ? reset : end;
                if (to > from)
                {
                    decimal weight = (decimal)(to - from).Ticks / (end - start).Ticks;
                    if (total == 0)
                    {
                        first = weight;
                        next = to;
                    }
                    total += weight;
                }
                start = end;
            }
            return next;
        }
    }
}
