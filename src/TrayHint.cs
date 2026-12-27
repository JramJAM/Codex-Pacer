// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System;
using System.Globalization;

namespace Pacer
{
    // The panel supplies the app title. Keep the other lines independent of
    // the selected dashboard mode and the choice of a clock or points icon.
    internal sealed class TrayHint
    {
        internal readonly string Text;
        readonly string concise, small, clockOnly, gapOnly;

        internal TrayHint(Plan plan, WeeklyPace pace, bool dailyCurrent, bool checking)
        {
            string status = checking ? "Checking…" : "No current reading";
            string missing = " · " + status;
            const string day = "Daily Allowance", week = "Weekly Pace";
            if (pace == null)
            {
                Text = concise = day + missing + "\n" + week + missing + "\nForecast unavailable";
                small = "Day ?\nPace ?\n" + (checking ? status : "Forecast unavailable");
                return;
            }

            string left = dailyCurrent ? PacingDisplay.Points(plan.Left) : "?";
            string balance = PacingDisplay.Points(plan.Remaining) + "%";
            string daily = !dailyCurrent ? missing : plan.Left == 0 ? " 0 pts · Stop for today" :
                " " + left + " pts left · " + balance + " weekly";
            string weekly = " · " + (pace.Warning ? "Pause" : "Ahead") + " · " + balance;
            string summary = "Day " + left + "\nPace " + pace.Signed + "\n";
            string forecast, brief;
            if (plan.Remaining == 0) forecast = brief = "Weekly allowance depleted";
            else if (plan.Remaining == 100) forecast = brief = "No usage this week";
            else if (pace.JustStarted) forecast = brief = "Too early to forecast";
            else if (!pace.RunOut.HasValue) forecast = brief = "Should last until reset";
            else
            {
                var local = pace.LocalRunOut(plan.Reset);
                string clock = local.ToShortTimeString();
                string when = local.ToString("ddd", CultureInfo.InvariantCulture) + " " + clock;
                string early = EarlyBy(plan.Reset - pace.RunOut.Value);
                forecast = "Expected depletion " + when + ", " + early + " before reset";
                brief = when + ", " + early + " early";
                // A long regional clock can exceed the legacy Windows tooltip.
                // Drop the weekday before sacrificing the complete clock or gap.
                clockOnly = summary + clock + ", " + early + " early";
                gapOnly = summary + early + " early";
            }
            Text = day + daily + "\n" + week + " " + pace.Signed + " pts" + weekly + " left\n" + forecast;

            // Shorten whole phrases, keeping the time and gap together on the last line.
            string dailyBrief = !dailyCurrent ? (checking ? " · Checking…" : " · Unavailable") :
                plan.Left == 0 ? " 0 pts · Stop" : " " + left + " pts left";
            concise = day + dailyBrief + "\n" + week + " " + pace.Signed + weekly + "\n" + forecast;
            small = summary + brief;
        }

        static string EarlyBy(TimeSpan span)
        {
            if (span.TotalMinutes < 1) return "<1m";
            long minutes = (long)Math.Round(span.TotalMinutes, MidpointRounding.AwayFromZero);
            return (minutes < 60 ? "" : minutes / 60 + "h ") + minutes % 60 + "m";
        }

        internal string Fit(int available)
        {
            if (Text.Length <= available) return Text;
            if (concise.Length <= available) return concise;
            string abbreviated = concise.Replace("Expected depletion", "Est. depletion");
            if (abbreviated.Length <= available) return abbreviated;
            string shorter = concise.Replace("Expected depletion", "Depletion").Replace(" · Pause · ", " Pause ");
            if (shorter.Length <= available) return shorter;
            if (small.Length <= available || clockOnly == null) return small;
            return clockOnly.Length <= available ? clockOnly : gapOnly;
        }
    }
}
