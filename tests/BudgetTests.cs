using System;
using System.IO;

namespace Pacer
{
    internal static class BudgetTests
    {
        private static void Check(bool ok, string message)
        {
            if (!ok) throw new Exception("Budget test failed - " + message);
        }

        public static void Run()
        {
            string directory = Path.Combine(Path.GetTempPath(), "Pacer test \u03A9 " + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                TestPacing(directory);
                TestStorage(directory);
                TestClock();
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        private static void TestPacing(string directory)
        {
            var budget = new Budget(directory, TimeZoneInfo.Utc);
            Check(budget.Last == null && budget.Warning == null, "first run");
            var monday = new DateTimeOffset(2026, 12, 14, 13, 0, 0, TimeSpan.Zero);
            var saturday = monday.Date.AddDays(5).AddHours(4).AddMinutes(23);
            var reset = new DateTimeOffset(saturday, TimeSpan.Zero);
            var plan = budget.Update(new Reading(66m, reset), monday);
            Check(plan.Days == 5 && plan.Allowance == 13.2m && plan.Left == 13.2m &&
                plan.Target == 52.8m && plan.NextDay == reset.AddDays(-4), "first reading at midday");
            plan = budget.Update(new Reading(62m, reset), monday.AddHours(7));
            Check(plan.Left == 9.2m && plan.Target == 52.8m, "usage on another device");
            budget = new Budget(directory, TimeZoneInfo.Utc);
            Check(budget.Last.Left == 9.2m && budget.Last.Checked == monday.AddHours(7), "restore");
            plan = budget.Update(new Reading(60m, reset), reset.AddDays(-4).AddSeconds(-1));
            Check(plan.Days == 5 && plan.Left == 7.2m, "after midnight before cutoff");
            plan = budget.Update(new Reading(60m, reset), reset.AddDays(-4));
            Check(plan.Days == 4 && plan.Left == 15m, "carry savings");
            var tuesday = monday.AddDays(1);
            plan = budget.Update(new Reading(45m, reset), tuesday);
            Check(plan.Left == 0m && plan.Target == 45m, "stop target reached");
            plan = budget.Update(new Reading(41m, reset), tuesday.AddHours(1));
            Check(plan.Left == 0m && plan.Target == 45m, "past target");
            plan = budget.Update(new Reading(41m, reset), tuesday.AddDays(1));
            Check(plan.Days == 3 && plan.Allowance == 41m / 3m, "rebalance after overspend");
            plan = budget.Update(new Reading(8m, reset), reset.AddSeconds(-1));
            Check(plan.Days == 1 && plan.Target == 0m && plan.Left == 8m && plan.NextDay == reset,
                "last day after missing readings");
            foreach (var reading in new[] { null, new Reading(50m, reset), new Reading(101m, reset.AddDays(7)),
                new Reading(-1m, reset.AddDays(7)), new Reading(100m, reset.AddDays(8)) })
            {
                try
                {
                    budget.Update(reading, reset);
                    throw new Exception("Invalid reading accepted");
                }
                catch (ArgumentException) { }
                Check(budget.Last == plan, "preserve last good reading");
            }

            plan = budget.Update(new Reading(100m, reset.AddDays(7)), reset);
            Check(plan.Days == 7 && plan.Allowance == 100m / 7m, "new week includes weekend");
            plan = budget.Update(new Reading(50m, reset.AddDays(5)), reset.AddHours(1));
            Check(plan.Days == 5 && plan.Left == 10m, "changed weekly reset");
        }

        private static void TestStorage(string directory)
        {
            string file = Path.Combine(directory, "budget.txt");
            var now = DateTimeOffset.UtcNow;
            var reading = new Reading(63.5m, now.AddDays(5));
            File.WriteAllText(file, "damaged");
            var budget = new Budget(directory);
            Check(budget.Last == null && budget.Warning != null, "damaged data");
            budget.Update(reading, now);
            string[] saved = Directory.GetFiles(directory, "*.damaged");
            Check(saved.Length == 1 && File.ReadAllText(saved[0]) == "damaged", "keep original");
            Check(new Budget(directory).Last.Remaining == 63.5m, "repair saved plan");

            // Unix permits an atomic rename over an open file.
            if (Environment.OSVersion.Platform != PlatformID.Unix)
            {
                using (File.Open(file, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    budget.Update(new Reading(61m, reading.Reset), now.AddMinutes(1));
                    Check(budget.Warning != null && budget.Last.Remaining == 61m, "write lock");
                    Check(new Budget(directory).Last.Remaining == 63.5m, "previous file intact");
                }
            }
            budget.Update(new Reading(58m, reading.Reset), now.AddMinutes(2));
            Check(budget.Warning == null && new Budget(directory).Last.Remaining == 58m, "retry");
            Check(Directory.GetFiles(directory).Length == 2, "temporary files cleaned up");
        }

        private static void TestClock()
        {
            var east = TimeZoneInfo.FindSystemTimeZoneById(Environment.OSVersion.Platform == PlatformID.Unix ?
                "America/New_York" : "Eastern Standard Time");
            var spring = new DateTimeOffset(2026, 3, 9, 2, 30, 0, TimeSpan.FromHours(-4));
            var plan = new Plan(new Reading(70m, spring), spring.AddDays(-1), east, 70m);
            Check(plan.Days == 2 && plan.NextDay == spring.AddDays(-1).AddMinutes(30),
                "nonexistent 02:30 becomes 03:00");
            var fall = new DateTimeOffset(2026, 11, 2, 1, 30, 0, TimeSpan.FromHours(-5));
            plan = new Plan(new Reading(70m, fall), fall.AddHours(-25), east, 70m);
            Check(plan.Days == 2 && plan.NextDay == fall.AddDays(-1), "repeated 01:30 occurs once");
            plan = new Plan(new Reading(70m, spring), spring.AddDays(-7), east, 70m);
            Check(plan.Days == 7, "no eighth share across DST");
        }
    }
}
