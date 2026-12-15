using System;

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
    }
}
