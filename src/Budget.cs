// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System;
using System.Globalization;
using System.IO;

namespace Pacer
{
    internal sealed class Plan
    {
        public decimal Remaining { get; private set; }
        public decimal Target { get; private set; }
        internal decimal StandardTarget { get; private set; }
        internal bool CanRollover { get; private set; }
        internal decimal RolloverPoints { get; private set; }
        public decimal Allowance { get; private set; }
        internal decimal DailyBalance { get { return Remaining - Target; } }
        public decimal Left { get { return Math.Max(0m, DailyBalance); } }
        public int Days { get; private set; }
        public DateTimeOffset Reset { get; private set; }
        internal DateTimeOffset ReportedReset { get; private set; }
        internal TimeSpan WindowLength { get; private set; }
        public DateTimeOffset NextDay { get; private set; }
        public DateTimeOffset Checked { get; private set; }
        internal decimal Opening { get; private set; }

        internal Plan(Reading reading, DateTimeOffset now, TimeZoneInfo zone, decimal opening,
            AllowanceTimeChoice choice = null, bool rollover = false, OneTimeReset custom = null)
        {
            if (reading == null || !ValidBalance(reading.Remaining) || !ValidBalance(opening) ||
                reading.Reset <= now || reading.Reset - now > TimeSpan.FromMinutes(10085))
                throw new ArgumentException("Invalid or expired weekly reading.");

            Remaining = reading.Remaining;
            ReportedReset = reading.Reset;
            Reset = TimeZoneInfo.ConvertTime(custom == null ? reading.Reset : custom.End, zone);
            Checked = TimeZoneInfo.ConvertTime(now, zone);
            // Keep the real start of this usage window even when moving its end.
            var start = reading.Reset.AddDays(-7);
            if (custom != null && start > now) start = now;
            WindowLength = Reset - start;

            // Editing the clock must not turn an earlier cutoff into a new
            // grant, even on restart before the next successful reading.
            bool edited = choice != null && choice.Changed > now && choice.Changed < Reset;
            var at = edited ? choice.Changed : now;
            if (custom != null && custom.Changed > at) at = custom.Changed;

            // A short or long DST day is still one share.
            NextDay = Reset;
            // Skip whole intervening dates in one step, even for a distant reset.
            Days = Math.Max(1, (Reset.Date - TimeZoneInfo.ConvertTime(at, zone).Date).Days);
            if (custom == null) Days = Math.Min(7, Days);
            if (Days > 1) NextDay = AllowanceClock.Local(Reset.DateTime.AddDays(1 - Days), zone);
            if (custom != null || Days < 7)
            {
                DateTime wallTime = Reset.DateTime.AddDays(-Days);
                var boundary = AllowanceClock.Local(wallTime, zone);
                if (boundary > at)
                {
                    NextDay = boundary;
                    Days++;
                }
            }

            Opening = opening;
            decimal first = 1, total = Days;
            if (choice != null && choice.Minutes.HasValue)
                NextDay = AllowanceClock.PeriodWeights(at, Reset, zone, choice.Minutes.Value, out first, out total, start);
            if (edited && choice.AwaitReading) NextDay = at;
            if (custom != null && custom.AwaitReading && custom.Changed > now) NextDay = custom.Changed;

            Allowance = Opening * first / total;
            StandardTarget = Target = Opening - Allowance;
            // Compare the opening balance with the full-rate reserve. Neither
            // today's spending nor rounding the displayed daily rate changes it.
            decimal windowDays = (decimal)WindowLength.Ticks / TimeSpan.TicksPerDay;
            decimal normalReserve = 100m * total / windowDays;
            CanRollover = Opening > normalReserve;
            if (rollover && CanRollover)
            {
                RolloverPoints = Opening - normalReserve;
                Target = 100m * (total - first) / windowDays;
                Allowance = Opening - Target;
            }
        }

        private static bool ValidBalance(decimal value)
        {
            return value >= 0m && value <= 100m;
        }
    }

    internal sealed class Budget
    {
        private readonly string file;
        private readonly TimeZoneInfo zone;
        readonly AllowanceTimeChoice time;
        readonly RolloverChoice rollover;
        readonly ResetChoice reset;
        Plan normal;
        TimeZoneInfo Zone { get { return zone ?? TimeZoneInfo.Local; } }
        internal DateTimeOffset? CustomEnd { get { return reset.Active == null ? (DateTimeOffset?)null : reset.Active.End; } }
        internal string ResetWarning { get { return reset.Warning; } }
        internal bool Rollover { get { return rollover.Enabled; } }
        internal string RolloverWarning { get { return rollover.Warning; } }
        internal int? AllowanceTime { get { return time.Minutes; } }
        internal string TimeWarning { get { return time.Warning; } }
        private bool damaged;
        private bool unreadable;
        public Plan Last { get; private set; }
        public string Warning { get; private set; }

        public Budget(string directory, TimeZoneInfo zone = null, string config = null, DateTimeOffset? now = null)
        {
            this.zone = zone;
            reset = new ResetChoice(directory);
            ExpireReset(now ?? DateTimeOffset.Now);
            time = new AllowanceTimeChoice(config ?? directory);
            rollover = new RolloverChoice(config ?? directory);
            file = Path.Combine(directory, "budget.txt");
            try
            {
                if (new FileInfo(file).Length > 512) throw new FormatException();
                string[] data = File.ReadAllText(file).Split('|');
                if (data.Length != 5 || data[0] != "1") throw new FormatException();
                CultureInfo culture = CultureInfo.InvariantCulture;
                var reading = new Reading(decimal.Parse(data[1], NumberStyles.AllowDecimalPoint, culture),
                    DateTimeOffset.ParseExact(data[2], "o", culture));
                normal = new Plan(reading, DateTimeOffset.ParseExact(data[3], "o", culture),
                    Zone, decimal.Parse(data[4], NumberStyles.AllowDecimalPoint, culture), time, Rollover);
                ApplyReset();
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
            catch (Exception error)
            {
                if (error is ArgumentException || error is FormatException || error is OverflowException)
                {
                    damaged = true;
                    Warning = "Saved plan is damaged. The next reading will start a new plan.";
                }
                else if (error is IOException || error is UnauthorizedAccessException)
                {
                    unreadable = true;
                    Warning = "Cannot open the saved plan. Check file access and restart.";
                }
                else throw;
            }
        }

        internal string ResetDefault(DateTimeOffset now)
        {
            var initial = CustomEnd ?? (normal != null && normal.Reset > now ? normal.Reset : now.AddDays(1));
            return TimeZoneInfo.ConvertTime(initial, Zone).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
        }

        internal string SetReset(string input, DateTimeOffset now)
        {
            ExpireReset(now);
            var error = reset.Edit(input, now, Zone, Last);
            if (error == null) ApplyReset();
            return error;
        }

        internal void ExpireReset(DateTimeOffset now)
        {
            if (CustomEnd <= now)
            {
                reset.Set(null);
                Last = normal;
            }
        }

        void ApplyReset()
        {
            Last = normal;
            if (normal == null || reset.Active == null || CustomEnd <= normal.Checked) return;
            Last = new Plan(new Reading(normal.Remaining, normal.Reset), normal.Checked, Zone,
                reset.Active.Opening(normal), time, Rollover, reset.Active);
        }

        internal bool SetAllowanceTime(int? minutes, DateTimeOffset now)
        {
            if (time.Minutes == minutes && time.Warning == null) return true;
            if (!time.Save(minutes, now, Last != null && now >= Last.NextDay)) return false;
            Recalculate();
            return true;
        }

        internal void SetRollover(bool enabled)
        {
            rollover.Set(enabled);
            Recalculate();
        }

        private void Recalculate()
        {
            if (normal == null) return;
            normal = new Plan(new Reading(normal.Remaining, normal.Reset), normal.Checked,
                Zone, normal.Opening, time, Rollover);
            ApplyReset();
        }

        public Plan Update(Reading reading, DateTimeOffset now)
        {
            if (reading == null) throw new ArgumentNullException("reading");
            ExpireReset(now);
            // Only a successful first reading after the cutoff establishes a new baseline.
            bool sameWeek = normal != null && reading.Reset == normal.Reset;
            normal = new Plan(reading, now, Zone,
                sameWeek && now < normal.NextDay ? normal.Opening : reading.Remaining, time, Rollover);
            if (reset.Active == null) Last = normal;
            else
            {
                Last = new Plan(reading, now, Zone,
                    sameWeek && now < Last.NextDay ? Last.Opening : reading.Remaining, time, Rollover, reset.Active);
                reset.Set(new OneTimeReset(reset.Active.End, reset.Active.Changed, Last));
            }
            if (!unreadable)
            {
                try
                {
                    Save();
                    Warning = damaged ? "Started a new plan. The damaged file was kept." : null;
                    damaged = false;
                }
                catch (Exception error)
                {
                    if (!(error is IOException || error is UnauthorizedAccessException)) throw;
                    Warning = "Could not save the plan. Check file access and refresh.";
                }
            }
            return Last;
        }

        private void Save()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            string temporary = file + "." + Guid.NewGuid().ToString("N");
            try
            {
                File.WriteAllText(temporary, string.Format(CultureInfo.InvariantCulture,
                    "1|{0}|{1:o}|{2:o}|{3}", normal.Remaining, normal.Reset, normal.Checked, normal.Opening));
                if (File.Exists(file))
                    File.Replace(temporary, file, damaged ? temporary + ".damaged" : null);
                else
                    File.Move(temporary, file);
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }
    }
}
