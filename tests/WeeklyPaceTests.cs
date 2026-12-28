// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System;
using System.IO;

namespace Pacer
{
    internal static class WeeklyPaceTests
    {
        static void Check(bool ok, string step)
        {
            if (!ok) throw new Exception("Weekly pace test failed - " + step);
        }

        static void Reject(Plan plan, DateTimeOffset now)
        {
            try { new WeeklyPace(plan, now); }
            catch (ArgumentOutOfRangeException) { return; }
            throw new Exception("Accepted an expired or future weekly observation.");
        }

        static void CheckRing(Func<decimal, Plan> midweek, DateTimeOffset now)
        {
            string dir = Path.Combine(Path.GetTempPath(), "PacerRing-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var range = new WeeklyRingRange(dir);
                Check(range.Points == 10, "default weekly range");
                range.Select(20);
                range.Select(0);
                range.Select(101);
                Check(range.Points == 20 && new WeeklyRingRange(dir).Points == 20, "bounded saved range");
                foreach (var invalid in new[] { "0", "-1", "1.5", "101", "bad" })
                {
                    File.WriteAllText(Path.Combine(dir, "weekly-ring-range.txt"), invalid);
                    range = new WeeklyRingRange(dir);
                    Check(range.Points == 10 && range.Warning != null, "invalid range fallback");
                    range.Select(10);
                    Check(new WeeklyRingRange(dir).Warning == null, "repair range");
                }
                var mode = new ModeChoice(dir);
                mode.Set(true);
                foreach (bool compact in new[] { false, true })
                {
                    foreach (decimal points in new[] { 0m, 2.5m, 5m, 9.99m, 10m, 10.01m, 25m })
                    foreach (int sign in new[] { -1, 1 })
                    {
                        var plan = midweek(50 + sign * points);
                        var display = new PacingDisplay(plan, now, false, null, null, mode, compact);
                        double expected = sign * (points >= 10 ? 1 : (double)(points / 10));
                        Check(Math.Abs(display.Fraction - expected) < 1e-12, "ring at " + sign * points);
                        foreach (int limit in new[] { 1, 5, 20, 100 })
                        {
                            var scaled = new PacingDisplay(plan, now, false, null, null, mode, compact,
                                weeklyRingRange: limit);
                            Check(Math.Abs(scaled.Fraction - sign * Math.Min(1, (double)points / limit)) < 1e-12,
                                "symmetric signed range " + limit);
                            Check(scaled.TrayLabel == display.TrayLabel && scaled.Tip.Text == display.Tip.Text &&
                                scaled.Target == display.Target && scaled.Remaining == display.Remaining,
                                "range leaves tray and balances unchanged");
                            foreach (var text in display.Texts)
                                Check(scaled.Texts[text.Key] == text.Value, "unchanged weekly " + text.Key);
                        }
                        string score = new WeeklyPace(plan, now).Signed;
                        Check(display.Texts["Left"] == score && display.TrayLabel == score &&
                            display.Remaining == (double)plan.Remaining && display.Target == 50, "unscaled score and bar");
                    }
                    var daily = new PacingDisplay(midweek(70), now, false, null, null, null, compact);
                    Check(daily.Fraction == .5 && daily.Target == 60 && daily.Remaining == 70, "daily gauges");
                    // An opening of 80 across four days leaves a stop target of 60 and a share of 20.
                    foreach (decimal balance in new[] { 0m, .001m, -.001m, -5m, -20m, -35m, 30m })
                    {
                        var plan = midweek(60 + balance);
                        var display = new PacingDisplay(plan, now, false, null, null, null, compact, weeklyRingRange: 1);
                        Check(display.Fraction == (double)Math.Max(-1m, Math.Min(1m, balance / 20m)) &&
                            plan.Left == Math.Max(0m, balance) && display.Target == 60 &&
                            display.Remaining == (double)plan.Remaining, "signed daily ring at " + balance);
                        if (balance <= 0)
                            Check(display.Texts["Left"] == "0" && display.TrayLabel == "0" &&
                                display.Texts["Advice"] == "Stop for today", "daily stop unchanged");
                    }
                    var empty = new Plan(new Reading(0, midweek(0).Reset), now, TimeZoneInfo.Utc, 0);
                    Check(new PacingDisplay(empty, now, false, null, null, null, compact).Fraction == 0,
                        "no daily arc without a share");
                }
            }
            finally { Directory.Delete(dir, true); }
        }

        internal static void Run()
        {
            var start = new DateTimeOffset(2026, 12, 12, 4, 0, 0, TimeSpan.Zero);
            var reset = start.AddHours(168);
            var half = start.AddHours(84);
            var full = new Plan(new Reading(100m, reset), start.AddMinutes(-5), TimeZoneInfo.Utc, 100m);
            Check(new WeeklyPace(full, full.Checked).Target == 100m, "clock skew capped");
            Check(new WeeklyPace(full, start).Points == 0m, "week begins at 100%");
            Reject(full, full.Checked.AddTicks(-1));
            Reject(full, reset);
            Reject(full, reset.AddMinutes(1));

            Func<decimal, Plan> midweek = value =>
                new Plan(new Reading(value, reset), half, TimeZoneInfo.Utc, 80m);
            var ahead = new WeeklyPace(midweek(60m), half);
            CheckRing(midweek, half);
            var even = new WeeklyPace(midweek(50m), half);
            var behind = new WeeklyPace(midweek(45m), half);
            Check(ahead.Target == 50m && ahead.Points == 10m && !ahead.Warning &&
                ahead.Signed == "+" + 10m.ToString("0.0") && ahead.UntilEven == TimeSpan.Zero, "ahead");
            Check(even.Points == 0m && even.Warning && even.Signed == 0m.ToString("0.0") &&
                even.UntilEven == TimeSpan.Zero, "warning at exact zero");
            Check(behind.Points == -5m && behind.Warning && behind.Signed == "\u2212" + 5m.ToString("0.0") &&
                behind.UntilEven == TimeSpan.FromMinutes(504), "negative pace and time to even");

            var paused = midweek(47m);
            var atZero = half.Add(new WeeklyPace(paused, half).UntilEven);
            var before = new WeeklyPace(paused, atZero.AddTicks(-1));
            var after = new WeeklyPace(paused, atZero.AddTicks(1));
            Check(before.Warning && before.Signed == "\u2212<" + .1m.ToString("0.0") &&
                before.UntilEven.Ticks == 1 && new WeeklyPace(paused, atZero).Points == 0m &&
                !after.Warning && after.Signed == "+<" + .1m.ToString("0.0"), "one tick either side of zero");
            Check(new WeeklyPace(paused, half.AddHours(6)).Signed == "+" + .6m.ToString("0.0"),
                "six hours of recovery from minus three");
            var night = reset.AddHours(-102);
            var overnight = new Plan(new Reading(55m, reset), night, TimeZoneInfo.Utc, 66m);
            var pace = new WeeklyPace(overnight, night);
            Check(pace.Target == 10200m / 168 && pace.UntilEven == TimeSpan.FromMinutes(576) &&
                pace.RunOut == night.AddHours(80).AddMinutes(40) &&
                new WeeklyPace(overnight, night.AddHours(8)).Target == 9400m / 168,
                "overnight hours count toward recovery and forecast");
            var nextDay = new Plan(new Reading(47m, reset), paused.NextDay, TimeZoneInfo.Utc, 47m);
            Check(new WeeklyPace(paused, paused.NextDay).Points == new WeeklyPace(nextDay, paused.NextDay).Points,
                "new daily opening has no effect");
            var exhausted = new WeeklyPace(midweek(0m), half);
            Check(exhausted.UntilEven == reset - half, "empty balance cannot recover before reset");
            var replacement = new Plan(new Reading(98m, reset.AddDays(7)), reset, TimeZoneInfo.Utc, 98m);
            Check(new WeeklyPace(replacement, reset).Points == -2m, "new reset uses full reference");

            var east = TimeZoneInfo.FindSystemTimeZoneById(Environment.OSVersion.Platform == PlatformID.Unix ?
                "America/New_York" : "Eastern Standard Time");
            foreach (var end in new[] {
                new DateTimeOffset(2026, 3, 11, 12, 0, 0, TimeSpan.FromHours(-4)),
                new DateTimeOffset(2026, 11, 4, 12, 0, 0, TimeSpan.FromHours(-5)) })
            {
                var now = TimeZoneInfo.ConvertTime(end.AddHours(-84), east);
                var plan = new Plan(new Reading(50m, end), now, east, 50m);
                Check(now.Offset != end.Offset && new WeeklyPace(plan, now).Points == 0m, "DST midpoint");
            }
            Console.WriteLine("Weekly pace checks passed.");
        }
    }
}
