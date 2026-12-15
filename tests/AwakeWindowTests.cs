using System;

namespace Pacer
{
    internal static class AwakeWindowTests
    {
        const long Hour = TimeSpan.TicksPerHour;

        static void Check(bool ok, string step)
        {
            if (!ok) throw new Exception("Awake window failed at " + step);
        }

        internal static void Run()
        {
            var start = new DateTimeOffset(2026, 12, 12, 4, 0, 0, TimeSpan.Zero);
            var reset = start.AddHours(168);
            var window = new AwakeWindow(reset, TimeSpan.FromHours(23), TimeSpan.FromHours(8), TimeZoneInfo.Utc);
            Check(window.TotalTicks == 112 * Hour && window.RemainingTicks(start.AddMinutes(-5)) == 112 * Hour &&
                window.RemainingTicks(reset.AddMinutes(1)) == 0, "seven nights and clock skew");
            var wake = start.AddHours(3);
            var bed = start.AddHours(19);
            Check(window.IsSleeping(start) && !window.IsSleeping(wake) && !window.IsSleeping(bed.AddTicks(-1)) &&
                window.IsSleeping(bed) && window.IsSleeping(reset.AddTicks(-1)) && !window.IsSleeping(reset),
                "preceding night, overnight and reset boundaries");
            Check(window.RemainingTicks(wake) == 112 * Hour && window.RemainingTicks(bed) == 96 * Hour &&
                window.RemainingTicks(bed.AddHours(8)) == 96 * Hour && window.RemainingTicks(reset.AddHours(-5)) == 0,
                "target holds every night including partial nights");
            Check(window.Advance(start, 0) == start && window.Advance(start, 1) == wake.AddTicks(1) &&
                window.Advance(wake, 16 * Hour) == bed && window.Advance(bed, Hour) == bed.AddHours(9) &&
                window.Advance(bed.AddHours(-1), 18 * Hour) == bed.AddHours(33), "forward across nights");
            Check(window.Advance(start, window.TotalTicks) == reset.AddHours(-5) &&
                window.Advance(start, window.TotalTicks + 1) == null &&
                window.Advance(reset.AddHours(-1), 1) == null, "no projection beyond last awake instant");

            foreach (int minutes in new[] { 1, 450, 480, 1439 })
            {
                var other = new AwakeWindow(reset, TimeSpan.FromMinutes(1365), TimeSpan.FromMinutes(minutes), TimeZoneInfo.Utc);
                Check(other.TotalTicks == 7L * (1440 - minutes) * TimeSpan.TicksPerMinute, "duration scaling");
                long amount = other.TotalTicks / 3;
                var projected = other.Advance(start, amount);
                Check(projected.HasValue && other.RemainingTicks(projected.Value) == other.TotalTicks - amount,
                    "advance and remaining are inverses");
            }

            CheckClockChanges();
            Console.WriteLine("Awake window checks passed.");
        }

        static void CheckClockChanges()
        {
            var east = TimeZoneInfo.FindSystemTimeZoneById(Environment.OSVersion.Platform == PlatformID.Unix ?
                "America/New_York" : "Eastern Standard Time");
            var spring = new DateTimeOffset(2026, 3, 12, 4, 0, 0, TimeSpan.FromHours(-4));
            var fall = new DateTimeOffset(2026, 11, 5, 4, 0, 0, TimeSpan.FromHours(-5));
            var eight = TimeSpan.FromHours(8);
            var normal = TimeSpan.FromHours(23);
            Check(new AwakeWindow(spring, normal, eight, east).TotalTicks == 111 * Hour &&
                new AwakeWindow(fall, normal, eight, east).TotalTicks == 113 * Hour,
                "partial nights reflect local dates inside a fixed 168 hours");

            var skipped = new AwakeWindow(spring, TimeSpan.FromMinutes(150), eight, east);
            var three = new DateTimeOffset(2026, 3, 8, 7, 0, 0, TimeSpan.Zero);
            Check(!skipped.IsSleeping(three.AddTicks(-1)) && skipped.IsSleeping(three) &&
                skipped.Advance(three, Hour) == three.AddHours(9), "nonexistent 2:30 starts at 3:00");

            var repeated = new AwakeWindow(fall, TimeSpan.FromMinutes(90), eight, east);
            var first = new DateTimeOffset(2026, 11, 1, 5, 30, 0, TimeSpan.Zero);
            var after = repeated.Advance(first, Hour);
            Check(!repeated.IsSleeping(first.AddTicks(-1)) && repeated.IsSleeping(first) &&
                after == first.AddHours(9) && after.Value.Offset == TimeSpan.FromHours(-5),
                "first 1:30 followed by eight real hours of sleep");

            var overlap = new AwakeWindow(spring, normal, TimeSpan.FromMinutes(1410), east);
            var before = new DateTimeOffset(2026, 3, 7, 23, 0, 0, TimeSpan.FromHours(-5));
            Check(overlap.Advance(before, 1) == before.AddMinutes(2790).AddTicks(1),
                "overlapping nights on a 23-hour day form one interval");
        }
    }
}
