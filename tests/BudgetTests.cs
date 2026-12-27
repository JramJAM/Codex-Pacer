// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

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
                TestCustomTime(Path.Combine(directory, "time"));
                TestRollover(Path.Combine(directory, "rollover"));
                TestRolloverEligibility(Path.Combine(directory, "eligibility"));
                TestRolloverClock(Path.Combine(directory, "rollover-time"));
                TestDailyHint(Path.Combine(directory, "daily-hint"));
                TestOneTimeReset(Path.Combine(directory, "reset"));
                TestResetInput();
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        static void TestResetInput()
        {
            var today = new DateTime(2030, 1, 4); // Friday
            Action<string, DateTime?, int?> parse = (text, day, minutes) => {
                var input = new ResetInput(text, today);
                Check(input.Error == null && input.Day == day && input.Minutes == minutes, "recognize " + text);
            };
            parse("4pm", null, 960);
            parse(" 915AM ", null, 555);
            parse("09:17 pm", null, 1277);
            parse("12am", null, 0);
            parse("12 PM", null, 720);
            parse("0000", null, 0);
            parse("915", null, 555);
            parse("23:59", null, 1439);
            parse("2027", null, 1227);
            Check(new ResetInput("2027", today, true).Error != null, "unfinished year in date field");
            parse("7", null, 420);
            parse("today", today, null);
            parse("tomorrow 4pm", today.AddDays(1), 960);
            parse("next Friday", today.AddDays(7), null);
            parse("NEXT   Sat at 915am", today.AddDays(1), 555);
            parse("2030-01-05 08:15", today.AddDays(1), 495);
            parse("2030/1/5", today.AddDays(1), null);
            parse("1/15/2030", today.AddDays(11), null);
            parse("15/1/2030", today.AddDays(11), null);
            parse("February 29, 2032 4 PM", new DateTime(2032, 2, 29), 960);
            parse("5 Jan 2030", today.AddDays(1), null);
            parse("Jan 5", today.AddDays(1), null);
            foreach (var text in new[] { null, "", "9:", ":15", "9:5", "24:00", "4p", "00pm", "1315am",
                "12:66pm", "next 5", "next F", "1/5/2030", "2030-02-29", "2030-01-03", "2030-01-05 25:00",
                "tomorrow 4pm junk", "tomorrow 4pm 8pm", "2030-01-", "20300105", "clear" })
                Check(new ResetInput(text, today).Error != null, "reject incomplete or ambiguous input " + text);
        }

        static void TestOneTimeReset(string directory)
        {
            var utc = TimeZoneInfo.Utc;
            var now = new DateTimeOffset(2030, 1, 1, 9, 0, 0, TimeSpan.Zero);
            var reported = now.AddDays(4);
            var end = now.AddDays(12);
            Func<DateTimeOffset, Budget> restart = at => new Budget(directory, utc, now: at);
            var budget = restart(now);
            Check(budget.SetReset("2030-01-13 09:00", now) == null && budget.Last == null,
                "set without an observation");
            var empty = new PacingDisplay(null, now, false, null, null, null, false, null, budget.CustomEnd);
            Check(empty.Texts["Reset"] != "—" && empty.TrayLabel == "?", "deadline alone cannot supply a balance");
            budget = restart(now);
            var p = budget.Update(new Reading(60, reported), now);
            Check(p.Reset == end && p.ReportedReset == reported && p.Days == 12 && p.Allowance == 5 &&
                p.NextDay == now.AddDays(1), "twelve daily shares");
            var pace = new WeeklyPace(p, now);
            Check(pace.Target == 80 && pace.Points == -20 && pace.UntilEven == TimeSpan.FromDays(3) &&
                pace.RunOut == now.AddDays(4.5), "real week start through extended deadline");
            var mode = new ModeChoice(directory);
            mode.Set(true);
            var display = new PacingDisplay(p, now, false, null, null, mode, false);
            Check(display.Texts["Days"] == "12 days left" && display.Texts["Next"] == "288h 0m",
                "extended countdown is not capped");
            var later = now.AddMinutes(1);
            p = budget.Update(new Reading(57, reported), later);
            Check(p.Left == 2 && p.Reset == end && p.Checked == later, "ordinary refresh keeps spending");
            string path = Path.Combine(directory, "budget.txt");
            string saved = File.ReadAllText(path);
            foreach (string bad in new[] { "2030-02-30 00:00", "2030-01-02 24:00", "2030-01-01 09:01",
                "2029-12-31 23:59", "", "clear " })
                Check(budget.SetReset(bad, later) != null && budget.Last == p, "bad edit keeps active reset");
            Check(budget.SetReset("2030-01-03 09:00", later) == null && budget.Last.Allowance == 30 &&
                budget.Last.Left == 27 && budget.Last.Checked == later && File.ReadAllText(path) == saved,
                "shorten without changing real balance or granting spent points");
            budget = restart(later);
            Check(budget.Last.Reset == now.AddDays(2) && budget.Last.Left == 27 &&
                new WeeklyPace(budget.Last, later).Target < 40, "restart restores shorter plan");
            Check(budget.SetReset("clear", later) == null && budget.Last.Reset == reported &&
                budget.Last.Left == 12 && restart(later).CustomEnd == null, "clear restores normal opening");

            var early = now.AddHours(2);
            Check(budget.SetReset("2030-01-01 11:00", later) == null &&
                RefreshPolicy.Next(budget.Last, early.AddSeconds(-1), true) == early, "wake for early expiry");
            budget.ExpireReset(early);
            Check(budget.Last.Reset == reported && budget.Last.Left == 12 && budget.Last.Checked == later &&
                restart(early).CustomEnd == null, "open expiry uses original schedule and cached observation");
            budget.SetReset("2030-01-01 11:00", later);
            budget = restart(early.AddMinutes(1));
            Check(budget.CustomEnd == null && budget.Last.Reset == reported && budget.Last.Remaining == 57,
                "expire while closed");

            budget.SetReset("2030-01-13 12:00", early);
            p = budget.Update(new Reading(54, reported), now.AddHours(3));
            Check(p.Opening == 54 && p.NextDay == now.AddHours(27), "temporary day opens on its own clock");
            p = budget.Update(new Reading(52, reported), now.AddDays(1));
            budget = restart(p.Checked);
            Check(budget.Last.Opening == 54 && budget.Last.Remaining == 52, "two different openings survive restart");
            budget.SetReset("clear", p.Checked);
            Check(budget.Last.Opening == 52 && budget.Last.NextDay == now.AddDays(2), "normal day advanced in background");
            budget.SetReset("2030-01-13 12:00", p.Checked);
            var before = budget.Update(new Reading(2, reported), reported.AddSeconds(-10));
            Check(RefreshPolicy.Next(before, before.Checked, false) == reported &&
                new PacingDisplay(before, reported, true, null, null, mode, false, null, budget.CustomEnd).TrayLabel == "?",
                "never extend the validity of a real observation");
            p = budget.Update(new Reading(99, reported.AddDays(7)), reported);
            Check(p.Reset == end.AddHours(3) && p.Opening == 99 && p.Remaining == 99 &&
                RefreshPolicy.Alert(before, p, true) == null, "real renewal keeps chosen end and takes new balance");
            budget.ExpireReset(p.Reset);
            Check(budget.Last.Reset == reported.AddDays(7), "return to most recent reported schedule");

            budget = restart(now);
            budget.Update(new Reading(60, reported), now);
            budget.SetAllowanceTime(21 * 60, now);
            budget.SetReset("2030-01-13 09:00", now);
            Check(budget.Last.NextDay == now.AddHours(12) && budget.Last.Allowance == 4.8m,
                "custom clock keeps a full current share and a final half share");
            budget.SetReset("9999-12-30 12:30", now);
            Check(budget.Last.Days > 2000000 && budget.Last.Allowance > 0 &&
                new WeeklyPace(budget.Last, now).UntilEven.TotalDays > 1000000, "distant dates remain usable");
            var east = TimeZoneInfo.FindSystemTimeZoneById(Environment.OSVersion.Platform == PlatformID.Unix ?
                "America/New_York" : "Eastern Standard Time");
            var local = new Budget(Path.Combine(directory, "local"), east, now: now);
            Check(local.SetReset("2030-03-10 02:30", now) != null &&
                local.SetReset("2030-11-03 01:30", now) == null &&
                local.CustomEnd.Value.Offset == TimeSpan.FromHours(-5), "reject DST gap and choose later repeated minute");
            var missed = new Budget(Path.Combine(directory, "missed"), utc, now: now);
            missed.Update(new Reading(70, reported), now);
            var next = now.AddDays(1);
            missed.SetReset("2030-01-04 11:00", next);
            Check(missed.Last.NextDay <= next && missed.Update(new Reading(40, reported), next).Opening == 40,
                "editing after a missed cutoff waits for a new opening balance");
            var blocked = Path.Combine(directory, "blocked");
            File.WriteAllText(blocked, "fixture");
            Check(new Budget(blocked, utc, now: now).SetReset("2030-01-02 09:00", now) != null,
                "failed write reports an error");
            File.WriteAllText(Path.Combine(directory, "one-time-reset.txt"), "invalid");
            var restored = restart(now);
            Check(restored.ResetWarning != null && restored.CustomEnd == null && restored.Last.Reset == reported,
                "bad reset state leaves the regular budget readable");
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

        static void TestRollover(string directory)
        {
            var utc = TimeZoneInfo.Utc;
            var config = Path.Combine(directory, "config");
            var file = Path.Combine(config, "rollover.txt");
            var budget = new Budget(directory, utc, config);
            var day4 = new DateTimeOffset(2026, 12, 14, 8, 0, 0, TimeSpan.Zero);
            var reset = day4.AddDays(4);
            var ordinary = budget.Update(new Reading(100, reset), day4);
            Check(!budget.Rollover && ordinary.CanRollover && budget.RolloverWarning == null && ordinary.Left == 25 &&
                ordinary.Target == 75 && !File.Exists(file), "rollover defaults off");
            budget.SetRollover(true);
            var p = budget.Last;
            const decimal stop = 300m / 7;
            Check(p.Target == stop && p.Left == 400m / 7 && p.Allowance == p.Left &&
                p.NextDay == ordinary.NextDay, "all three unused shares available on day four");
            Check(new WeeklyPace(p, day4).Points == new WeeklyPace(ordinary, day4).Points,
                "weekly pace ignores rollover");

            var spent = day4.AddHours(4);
            p = budget.Update(new Reading(400m / 7, reset), spent);
            Check(p.Target == stop && p.Left == 100m / 7, "normal share remains after using the surplus");
            string saved = File.ReadAllText(Path.Combine(directory, "budget.txt"));
            budget.SetRollover(false);
            Check(budget.Last.Target == 75 && budget.Last.Left == 0 && budget.Last.Opening == 100,
                "switching off retains spending");
            var standard = new PacingDisplay(budget.Last, spent, false, null, null, null, true);
            var rolled = new PacingDisplay(p, spent, false, null, null, null, true);
            Check(standard.Texts["CompactSummary"] == rolled.Texts["CompactSummary"] &&
                standard.Texts["Advice"] == rolled.StandardAdvice && rolled.Texts["Left"] == PacingDisplay.Points(100m / 7),
                "compact retains the next allowance line and shows the extra points");
            budget.SetRollover(true);
            budget = new Budget(directory, utc, config);
            p = budget.Last;
            Check(budget.Rollover && p.Opening == 100 && p.Checked == spent && p.Left == 100m / 7 &&
                saved == File.ReadAllText(Path.Combine(directory, "budget.txt")), "toggle and restart without a grant");
            Check(new PacingDisplay(p, p.NextDay, false, null, null, null, false).TrayLabel == "?",
                "rollover waits for a reading after the cutoff");
            var atStop = budget.Update(new Reading(stop, reset), spent.AddMinutes(1));
            Check(atStop.Left == 0 && atStop.DailyBalance == 0 && RefreshPolicy.Alert(p, atStop, false) != null,
                "exact rollover stop alerts once");
            p = budget.Update(new Reading(stop - 2, reset), spent.AddMinutes(2));
            Check(p.CanRollover && p.Left == 0 && p.DailyBalance == -2 && RefreshPolicy.Alert(atStop, p, false) == null,
                "overage keeps the same stop");
            p = budget.Update(new Reading(stop - 2, reset), day4.AddDays(1));
            Check(!p.CanRollover && p.Allowance == (stop - 2) / 3, "behind pace rebalances over remaining days");
            p = budget.Update(new Reading(0, reset), day4.AddDays(2));
            Check(p.Allowance == 0 && p.Left == 0 && p.Target == 0, "nothing left to roll over");
            p = budget.Update(new Reading(100, reset.AddDays(7)), reset);
            Check(!p.CanRollover && p.Opening == 100 && p.Allowance == 100m / 7 && p.Target == 100 - 100m / 7,
                "new week starts exactly on pace");
            for (int days = 6; days > 0; days--)
            {
                decimal opening = 100m * days / 7;
                p = budget.Update(new Reading(opening, p.Reset), p.NextDay);
                Check(!p.CanRollover && p.Allowance == opening / days && p.Target == opening - opening / days,
                    "exact pace keeps the ordinary calculation with " + days + " days left");
            }

            File.WriteAllText(file, "bad");
            budget = new Budget(directory, utc, config);
            Check(!budget.Rollover && budget.RolloverWarning != null && budget.Last != null,
                "damaged setting falls back without losing plan");
            budget.SetRollover(true);
            Check(budget.RolloverWarning == null && Directory.GetFiles(config, "*.damaged").Length == 1,
                "repair keeps damaged setting");
        }

        static void TestRolloverEligibility(string directory)
        {
            var utc = TimeZoneInfo.Utc;
            var start = new DateTimeOffset(2026, 12, 14, 8, 0, 0, TimeSpan.Zero);
            var reset = start.AddDays(4);
            var budget = new Budget(directory, utc);
            budget.SetRollover(true);
            var p = budget.Update(new Reading(36, reset), start);
            Check(!p.CanRollover && p.Left == 9 && p.Target == 27 &&
                !new PacingDisplay(p, start, false, null, null, null, false).CanRollover,
                "nine daily points cannot offer rollover");
            budget = new Budget(directory, utc);
            Check(budget.Rollover && !budget.Last.CanRollover && budget.Last.Left == 9,
                "restart preserves the dormant choice");
            p = budget.Update(new Reading(36, reset), p.NextDay);
            Check(!p.CanRollover && p.Left == 12, "saved choice stays dormant while below pace");
            p = budget.Update(new Reading(36, reset), p.NextDay);
            Check(p.CanRollover && p.Target == 100m / 7 && p.Left > 18, "saved choice resumes on the first eligible day");
            p = budget.Update(new Reading(10, reset), p.Checked.AddMinutes(1));
            var now = p.Checked;
            Check(p.CanRollover && p.Left == 0 && new PacingDisplay(p, now, false, null, null, null, false).CanRollover,
                "spending below pace cannot change today's eligibility");
            var mode = new ModeChoice(directory);
            mode.Set(true);
            Check(!new PacingDisplay(p, now, false, null, null, mode, false).CanRollover,
                "no rollover on Weekly Pace");
            Check(!new PacingDisplay(null, now, true, null, null, null, false).CanRollover &&
                !new PacingDisplay(p, now, false, "Offline", null, null, false).CanRollover &&
                !new PacingDisplay(p, now + PacingDisplay.MaxAge, false, null, null, null, false).CanRollover,
                "no rollover without a current reading");
            p = budget.Update(new Reading(10, reset), p.NextDay.AddSeconds(-1));
            Check(new PacingDisplay(p, p.Checked, false, null, null, null, false).CanRollover &&
                !new PacingDisplay(p, p.NextDay, true, null, null, null, false).CanRollover,
                "refresh restores the offer until the cutoff");

            const decimal even = 300m / 7;
            var exact = new Plan(new Reading(even, reset), start.AddDays(1), utc, even);
            var above = new Plan(new Reading(even + .001m, reset), start.AddDays(1), utc, even + .001m);
            Check(!exact.CanRollover && above.CanRollover &&
                PacingDisplay.Points(exact.Allowance) == PacingDisplay.Points(above.Allowance),
                "unrounded opening balance decides eligibility even when both allowances display the same");
        }

        static void TestRolloverClock(string directory)
        {
            var start = new DateTimeOffset(2026, 12, 12, 4, 0, 0, TimeSpan.Zero);
            var reset = start.AddDays(7);
            var budget = new Budget(directory, TimeZoneInfo.Utc);
            budget.SetRollover(true);
            Check(budget.Last == null && budget.SetAllowanceTime(960, start), "toggle before any reading");
            var p = budget.Update(new Reading(100, reset), start);
            Check(!p.CanRollover && p.Allowance == 50m / 7 && p.NextDay == start.AddHours(12),
                "first half day is on pace");
            p = budget.Update(new Reading(100, reset), p.NextDay);
            Check(p.CanRollover && p.Target == 550m / 7 && p.NextDay == start.AddHours(36),
                "unused half day rolls forward");
            p = budget.Update(new Reading(550m / 7, reset), p.NextDay);
            Check(!p.CanRollover && p.Target == p.StandardTarget, "weighted equality has no surplus");
            p = budget.Update(new Reading(80, reset), reset.AddDays(-1));
            Check(p.Target == 50m / 7 && p.NextDay == reset.AddHours(-12), "reserve final half day");
            Check(budget.SetAllowanceTime(900, p.Checked.AddMinutes(1)), "edit clock with rollover");
            budget = new Budget(directory, TimeZoneInfo.Utc);
            Check(budget.Last.NextDay == reset.AddHours(-13) && budget.Last.Opening == 80 &&
                Math.Round(budget.Last.Target, 12) == Math.Round(100m * 13 / 168, 12), "edited fractional reserve");
            p = budget.Update(new Reading(5, reset), budget.Last.NextDay);
            Check(p.Target == 0 && p.Left == 5 && p.NextDay == reset, "no reserve beyond weekly reset");
            Check(budget.SetAllowanceTime(244, reset), "set allowance four minutes after reset time");
            p = budget.Update(new Reading(3.75m, reset.AddDays(7)), reset.AddDays(7).AddMinutes(-1));
            Check(!p.CanRollover && p.Target == p.StandardTarget, "ineligible final fraction keeps ordinary target");
        }

        static void TestDailyHint(string directory)
        {
            var now = new DateTimeOffset(2026, 12, 14, 8, 0, 0, TimeSpan.Zero);
            var reset = now.AddDays(4);
            var budget = new Budget(directory, TimeZoneInfo.Utc);
            var mode = new ModeChoice(directory);
            Func<DateTimeOffset, string, string> hint = (at, error) =>
                new PacingDisplay(budget.Last, at, false, error, null, mode, false).DailyHint;
            const string waiting = "Waiting for a current reading.";
            Check(hint(now, null) == waiting, "no daily hint amounts before a reading");
            budget.Update(new Reading(100, reset), now);
            Check(hint(now, null) == "Equal share   25 pts\nRollover   0 pts\nStop at   75%", "standard daily hint");
            budget.SetRollover(true);
            string rolled = "Base pace   " + PacingDisplay.Points(100m / 7) + " pts\nRollover   " +
                PacingDisplay.Points(300m / 7) + " pts\nStop at   " + PacingDisplay.Points(300m / 7) + "%";
            Check(hint(now, null) == rolled, "daily hint counts each rolled point once");
            mode.Set(true);
            budget.Update(new Reading(40, reset), now);
            Check(hint(now, null) == rolled, "daily allocation remains available in Weekly Pace after spending");
            Check(hint(now, "Offline") == waiting && hint(now + PacingDisplay.MaxAge, null) == waiting &&
                hint(now.AddDays(1), null) == waiting && hint(reset, null) == waiting, "no stale daily hint amounts");
            budget.Update(new Reading(27, reset), now.AddDays(1));
            Check(hint(now.AddDays(1), null) == "Equal share   9 pts\nRollover   0 pts\nStop at   18%",
                "dormant rollover shows the new ordinary share");
            Check(budget.SetAllowanceTime(1200, now.AddDays(1)), "partial period time");
            var final = reset.AddHours(-6);
            budget.Update(new Reading(10, reset), final);
            Check(hint(final, null) == "Base pace   " + PacingDisplay.Points(50m / 7) + " pts\nRollover   " +
                PacingDisplay.Points(20m / 7) + " pts\nStop at   0%", "prorated final half day");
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

        static void TestCustomTime(string directory)
        {
            var utc = TimeZoneInfo.Utc;
            var start = new DateTimeOffset(2026, 12, 12, 4, 0, 0, TimeSpan.Zero);
            var reset = start.AddDays(7);
            var boundary = start.AddHours(12);
            var budget = new Budget(directory, utc);
            Check(!budget.SetAllowanceTime(-1, start) && !budget.SetAllowanceTime(1440, start) &&
                budget.SetAllowanceTime(960, start), "validate time before first reading");
            budget = new Budget(directory, utc);
            Check(budget.AllowanceTime == 960 && budget.Last == null, "remember time without a plan");
            var p = budget.Update(new Reading(70, reset), start);
            Check(p.Allowance == 5 && p.NextDay == boundary && p.Reset == reset, "first half day");
            Check(RefreshPolicy.Next(p, boundary.AddSeconds(-15), true) == boundary, "check at cutoff");
            var before = boundary.AddSeconds(-1);
            p = budget.Update(new Reading(66, reset), before);
            Check(p.Left == 1 && p.Opening == 70, "before cutoff");
            var display = new PacingDisplay(p, boundary, true, null, null, null, false, 960);
            Check(display.TrayLabel == "?", "no automatic grant on stale data");
            Check(display.Tip.Text.StartsWith("Daily Allowance · Checking…\nWeekly Pace −") &&
                display.Tip.Text.EndsWith("before reset"), "daily cutoff retains a fresh weekly forecast");
            budget = new Budget(directory, utc);
            p = budget.Update(new Reading(65, reset), boundary);
            Check(p.Allowance == 10 && p.NextDay == boundary.AddDays(1), "first full day");
            p = budget.Update(new Reading(62, reset), boundary.AddMinutes(1));
            Check(p.Left == 7 && p.Opening == 65, "no repeat grant");
            var edited = boundary.AddMinutes(3);
            Check(budget.SetAllowanceTime(962, edited), "move to just before now");
            budget = new Budget(directory, utc);
            p = budget.Last;
            Check(p.NextDay == boundary.AddDays(1).AddMinutes(2) && p.Opening == 65 &&
                p.Checked == boundary.AddMinutes(1) && p.Allowance - p.Left == 3, "retain spending on edit and restart");
            p = budget.Update(new Reading(61, reset), edited.AddSeconds(1));
            Check(p.Opening == 65 && p.Allowance - p.Left == 4, "edit cannot reset usage");
            Check(budget.SetAllowanceTime(null, edited.AddMinutes(1)), "restore automatic");
            budget = new Budget(directory, utc);
            Check(budget.AllowanceTime == null && budget.Last.NextDay == start.AddDays(1) &&
                budget.Last.Allowance == 65m / 7 && budget.Last.Remaining == 61, "original schedule after restart");
            Check(budget.SetAllowanceTime(960, start.AddDays(1).AddMinutes(1)), "edit after missed cutoff");
            budget = new Budget(directory, utc);
            p = budget.Update(new Reading(55, reset), start.AddDays(1).AddMinutes(2));
            Check(p.Opening == 55 && p.NextDay == boundary.AddDays(1), "missed cutoff uses fresh balance");
            p = budget.Update(new Reading(15, reset), boundary.AddDays(5));
            Check(p.Allowance == 10 && p.NextDay == boundary.AddDays(6), "reserve final half day");
            p = budget.Update(new Reading(5, reset), boundary.AddDays(6));
            Check(p.Allowance == 5 && p.NextDay == reset && p.Target == 0, "last half ends at reset");
            Check(RefreshPolicy.Next(p, reset.AddSeconds(-5), false) == reset, "refresh at reset");
            p = budget.Update(new Reading(98, reset.AddDays(7)), reset);
            Check(p.Allowance == 7 && p.NextDay == reset.AddHours(12), "new week still uses custom time");

            var file = Path.Combine(directory, "allowance-time.txt");
            File.WriteAllText(file, "1|1440|invalid|keep");
            budget = new Budget(directory, utc);
            Check(budget.AllowanceTime == null && budget.TimeWarning != null && budget.Last.Opening == 98,
                "invalid clock falls back without losing plan");
            Check(budget.SetAllowanceTime(0, reset.AddSeconds(1)) && budget.TimeWarning == null &&
                Directory.GetFiles(directory, "*.damaged").Length == 1 && new Budget(directory, utc).AllowanceTime == 0,
                "repair time preserves damaged file");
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
            plan = new Plan(new Reading(100, spring), spring.AddDays(-1), east, 100, rollover: true);
            Check(plan.Target == 100m / 7 && plan.NextDay == spring.AddDays(-1).AddMinutes(30),
                "rollover reserves one full share across spring-forward");
            plan = new Plan(new Reading(100, fall), fall.AddHours(-25), east, 100, rollover: true);
            Check(plan.Target == 100m / 7 && plan.NextDay == fall.AddDays(-1),
                "rollover reserves one full share across fall-back");
            decimal first, total;
            var next = AllowanceClock.PeriodWeights(spring.AddHours(-25), spring.AddHours(6), east, 150, out first, out total);
            Check(next == spring.AddDays(-1).AddMinutes(30), "custom time skips to 03:00");
            next = AllowanceClock.PeriodWeights(fall.AddHours(-25), fall.AddHours(6), east, 90, out first, out total);
            Check(next == fall.AddDays(-1), "custom time uses later 01:30");
            next = AllowanceClock.PeriodWeights(next, fall.AddHours(6), east, 90, out first, out total);
            Check(next == fall, "no second rollover on fall-back day");
        }
    }
}
