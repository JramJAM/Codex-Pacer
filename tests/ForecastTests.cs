// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System;
using System.IO;

namespace Pacer
{
    internal static class ForecastTests
    {
        static void Check(bool ok, string step)
        {
            if (!ok) throw new Exception("Weekly forecast failed at " + step);
        }

        internal static void Run()
        {
            var start = new DateTimeOffset(2026, 12, 12, 4, 0, 0, TimeSpan.Zero);
            var reset = start.AddHours(168);
            Func<DateTimeOffset,decimal,WeeklyPace> forecast = (now, remaining) =>
                new WeeklyPace(new Plan(new Reading(remaining, reset), now, TimeZoneInfo.Utc, 90m), now);

            // 37 points used over 58.296 hours. At that rate the full balance
            // lasts 567204.324324... seconds from the start of the week.
            var example = forecast(start.AddHours(58.296), 63m);
            Check(example.Target == 65.3m && example.RunOut.HasValue, "example balance and target");
            var end = example.RunOut.Value;
            Check(Math.Abs((end - start).Ticks - 5672043243243L) <= 1, "whole-week average");
            Check(Math.Round((reset - end).TotalMinutes) == 627 &&
                Math.Round(example.UntilEven.TotalMinutes) == 232, "early exhaustion versus recovery");

            var half = start.AddHours(84);
            CheckInterval(half);
            CheckHints(start, reset, half);
            Check(!forecast(half, 50m).RunOut.HasValue && !forecast(half, 60m).RunOut.HasValue,
                "on pace or ahead");
            Check(!forecast(half, 100m).RunOut.HasValue && !forecast(half, 0m).RunOut.HasValue,
                "unused or empty balance");
            Check(!forecast(start, 99m).RunOut.HasValue && !forecast(start.AddMinutes(-1), 99m).RunOut.HasValue,
                "no elapsed time or clock skew");
            Check(forecast(start.AddSeconds(1), 50m).RunOut == start.AddSeconds(2), "first second");
            var close = new Plan(new Reading(50m, reset), half.AddSeconds(-1), TimeZoneInfo.Utc, 90m);
            Check(new WeeklyPace(close, close.Checked).RunOut == reset.AddSeconds(-2) &&
                !new WeeklyPace(close, half).RunOut.HasValue &&
                !new WeeklyPace(close, half.AddSeconds(1)).RunOut.HasValue, "live recovery near zero pace");
            var lastSecond = forecast(reset.AddSeconds(-1), .0001m);
            Check(lastSecond.RunOut > reset.AddSeconds(-1) && lastSecond.RunOut < reset,
                "positive balance rounded to zero near reset");
            var next = new Plan(new Reading(99m, reset.AddHours(168)), reset, TimeZoneInfo.Utc, 99m);
            Check(!new WeeklyPace(next, reset).RunOut.HasValue &&
                new WeeklyPace(next, reset.AddSeconds(1)).RunOut == reset.AddSeconds(100), "new weekly window");

            var east = TimeZoneInfo.FindSystemTimeZoneById(Environment.OSVersion.Platform == PlatformID.Unix ?
                "America/New_York" : "Eastern Standard Time");
            foreach (var boundary in new[] {
                new DateTimeOffset(2026, 3, 10, 12, 0, 0, TimeSpan.FromHours(-4)),
                new DateTimeOffset(2026, 11, 3, 12, 0, 0, TimeSpan.FromHours(-5)) })
            {
                var now = TimeZoneInfo.ConvertTime(boundary.AddHours(-84), east);
                var plan = new Plan(new Reading(25m, boundary), now, east, 80m);
                var expected = TimeZoneInfo.ConvertTime(now.AddHours(28), east);
                Check(now.Offset != expected.Offset && new WeeklyPace(plan, now).RunOut == expected,
                    "28 elapsed hours across a daylight saving change");
            }
            Console.WriteLine("Weekly forecast checks passed.");
        }

        static void CheckInterval(DateTimeOffset now)
        {
            string dir = Path.Combine(Path.GetTempPath(), "PacerInterval-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var setting = new ForecastInterval(dir);
                var due = RefreshPolicy.Next(null, now, false);
                Check(setting.Seconds == 60 && setting.Warning == null && due == now.AddMinutes(1) &&
                    RefreshPolicy.Next(null, now, true) == now.AddMinutes(2), "default and usage schedule");
                foreach (int value in new[] { 5, 15, 30, 60 })
                {
                    setting.Select(value);
                    setting.Select(0);
                    setting.Select(120);
                    Check(setting.Seconds == value && new ForecastInterval(dir).Seconds == value &&
                        setting.Delay(now, due) == value * 1000 && setting.Delay(now, now.AddSeconds(2)) == 2000 &&
                        setting.Delay(now, now) == 1, "live interval, reload and earlier deadline");
                }
                var file = Path.Combine(dir, "forecast-interval.txt");
                File.WriteAllText(file, "17");
                setting = new ForecastInterval(dir);
                Check(setting.Seconds == 60 && setting.Warning != null && File.ReadAllText(file) == "17",
                    "invalid interval fallback");
                setting.Select(15);
                Check(new ForecastInterval(dir).Seconds == 15 && setting.Warning == null &&
                    File.ReadAllText(Directory.GetFiles(dir, "*.damaged")[0]) == "17", "repair with recovery");
            }
            finally { Directory.Delete(dir, true); }
        }

        static void CheckHints(DateTimeOffset start, DateTimeOffset reset, DateTimeOffset half)
        {
            Func<DateTimeOffset, decimal, TrayHint> hint = (now, remaining) =>
                new PacingDisplay(new Plan(new Reading(remaining, reset), now, TimeZoneInfo.Utc, 40m),
                    now, false, null, null, null, false).Tip;
            var mid = hint(half, 45m);
            string local = reset.AddMinutes(-916).LocalDateTime.ToString("ddd HH:mm",
                System.Globalization.CultureInfo.InvariantCulture);
            string expected = "Expected depletion " + local + ", 15h 16m before reset";
            Check(mid.Text == "Daily Allowance 15 pts left · 45% weekly\nWeekly Pace −" +
                5m.ToString("0.0") + " pts · Pause · 45% left\n" + expected, "daily mode with weekly projection");
            Check(hint(half, 50).Text.EndsWith("Should last until reset") &&
                hint(half, 60).Text.EndsWith("Should last until reset") &&
                hint(half, 0).Text.EndsWith("Weekly allowance depleted") &&
                hint(half, 100).Text.EndsWith("No usage this week") &&
                hint(start.AddSeconds(59), 50).Text.EndsWith("Too early to forecast") &&
                hint(start.AddMinutes(1), 50).Text.EndsWith("167h 58m before reset") &&
                hint(half.AddSeconds(-1), 50).Text.EndsWith("<1m before reset"), "forecast states");
            var plan = new Plan(new Reading(45, reset), half, TimeZoneInfo.Utc, 40m);
            foreach (var time in new[] { half.AddSeconds(-1), half.AddMinutes(3), reset })
                Check(new PacingDisplay(plan, time, false, null, null, null, true).Tip.Text ==
                    "Daily Allowance · No current reading\nWeekly Pace · No current reading\nForecast unavailable",
                    "invalid reading withheld");
            Check(new PacingDisplay(plan, half, false, "Offline", null, null, false).Tip.Text
                .EndsWith("Forecast unavailable"), "failure clears forecast");
            foreach (var now in new[] { start.AddMinutes(1), half, reset.AddSeconds(-1) })
            foreach (var balance in new[] { 0m, .01m, 12.3m, 45m, 49.99m, 99.9m, 100m })
            {
                var tip = hint(now, balance);
                foreach (int room in new[] { 47, 111 })
                {
                    string body = tip.Fit(room);
                    var lines = body.Split('\n');
                    Check(body.Length <= room && lines.Length == 3 &&
                        lines[0].StartsWith(room == 47 ? "Day " : "Daily Allowance ") &&
                        lines[1].StartsWith(room == 47 ? "Pace " : "Weekly Pace ") &&
                        (!tip.Text.EndsWith("before reset") || lines[2].EndsWith(room == 47 ? "early" : "before reset")),
                        "complete bounded tooltip");
                }
            }
        }
    }
}
