// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System;
using System.Collections.Generic;
using System.Globalization;

namespace Pacer
{
    // One snapshot for the dashboard, compact widget and tray on both desktops.
    internal sealed class PacingDisplay
    {
        internal const string ResetLead = "At this week’s average, your allowance should ";
        internal const string ResetResult = "last until reset.";
        internal static readonly TimeSpan MaxAge = TimeSpan.FromMinutes(3);
        internal readonly Dictionary<string, string> Texts = new Dictionary<string, string>();
        internal double Fraction { get; private set; }
        internal double Remaining { get; private set; }
        internal double Target { get; private set; }
        internal string StandardAdvice { get; private set; }
        internal string DailyHint { get; private set; }
        internal bool CanRollover { get; private set; }
        internal string TrayLabel { get; private set; }
        internal TrayHint Tip { get; private set; }
        readonly bool compact;

        internal PacingDisplay(Plan last, DateTimeOffset now, bool checking, string error,
            string warning, ModeChoice mode, bool compact, int? allowanceTime = null, DateTimeOffset? oneTimeReset = null,
            int weeklyRingRange = WeeklyRingRange.Default)
        {
            this.compact = compact;
            bool weekly = mode != null && mode.Weekly;
            string modeWarning = mode == null ? null : mode.Warning;
            Text("Heading", Heading(weekly));
            Text("NextLabel", NextLabel(weekly));
            bool expired = last == null || now < last.Checked || now >= last.Reset || now >= last.ReportedReset;
            bool stale = error != null || (last != null && now - last.Checked >= MaxAge);
            var pace = expired || stale ? null : new WeeklyPace(last, now);
            var daily = expired || now >= last.NextDay ? null : last;
            DailyHint = DailyBreakdown(stale ? null : daily);
            CanRollover = !weekly && !stale && daily != null && daily.CanRollover;
            var p = weekly ? (pace == null ? null : last) : daily;
            Tip = new TrayHint(last, pace, daily != null, checking);
            Remaining = p == null ? 0 : (double)p.Remaining;
            if (!weekly || p == null) SetForecast("", "");
            // The existing status line covers an in-flight check. A temporary
            // notice would increase the minimum height of a restored dashboard.
            string notice = "";
            if (!checking && p == null && last != null)
                notice = weekly ? "Waiting for a fresh weekly reading. " : "Waiting for a new daily reading. ";
            notice = (notice + error + " " + warning + " " + modeWarning).Trim();
            Text("Notice", notice);
            Text("Status", checking ? "Checking Codex…" : p == null ? "No current reading" :
                (stale ? "Last read " : "Updated ") + p.Checked.LocalDateTime.ToShortTimeString());

            int days = p == null ? 0 : weekly ? (int)Math.Ceiling((p.Reset - now).TotalDays) : p.Days;
            if (weekly && p != null && p.Reset == p.ReportedReset) days = Math.Min(7, days);
            Text("Days", days == 0 ? "Weekly plan" : days == 1 ? "Final day" : days + " days left");
            Text("Weekly", p == null ? "—" : Points(p.Remaining) + "%");
            Text("Reset", oneTimeReset > now ? When(oneTimeReset.Value, oneTimeReset.Value.LocalDateTime.Year != now.LocalDateTime.Year)
                : p == null ? "—" : When(p.Reset));
            if (!weekly)
            {
                // A weekly reset always takes precedence over a later custom time.
                if (allowanceTime.HasValue && (p == null || p.NextDay == p.Reset))
                {
                    var chosen = DateTime.Today.AddMinutes(allowanceTime.Value).ToShortTimeString();
                    if (p == null) Text("Next", "Daily at " + chosen);
                    else if (p.Reset.LocalDateTime.ToShortTimeString() == chosen) Text("Next", When(p.Reset));
                    else Text("Next", chosen + " (reset first)");
                }
                else Text("Next", p == null ? "\u2014" : When(p.NextDay));
            }
            if (weekly) DrawPace(p, pace, now, checking, weeklyRingRange);
            else DrawDaily(p, checking, stale);
        }

        internal static string Heading(bool weekly)
        {
            return weekly ? "This week" : "Today’s allowance";
        }

        internal static string NextLabel(bool weekly)
        {
            return weekly ? "Time to reset" : "Next allowance";
        }

        void Text(string name, string value) { Texts[name] = value; }

        void ShowPoints(string label, bool current)
        {
            Text("Left", label);
            TrayLabel = current ? label : "?";
        }
        internal static string Points(decimal value)
        {
            return value > 0 && value < .05m ? "<0.1" : value.ToString("0.#");
        }

        static string DailyBreakdown(Plan plan)
        {
            if (plan == null) return "Waiting for a current reading.";
            // Explain the day's allocation. Spending changes points left, not its components.
            decimal extra = plan.RolloverPoints;
            return (extra > 0 ? "Base pace" : "Equal share") + "   " + Points(plan.Allowance - extra) + " pts\n" +
                "Rollover   " + Points(extra) + " pts\n" +
                "Stop at   " + Points(plan.Target) + "%";
        }

        static string When(DateTimeOffset time, bool showYear = false)
        {
            var local = time.LocalDateTime;
            return local.ToString(showYear ? "MMM d, yyyy" : "ddd, MMM d", CultureInfo.CurrentCulture) + "  ·  " + local.ToShortTimeString();
        }

        static string Duration(TimeSpan span)
        {
            long minutes = (long)Math.Ceiling(span.TotalMinutes);
            return minutes < 60 ? minutes + " min" : minutes / 60 + "h " + minutes % 60 + "m";
        }

        static string Amount(long count, string unit)
        {
            return count + " " + unit + (count == 1 ? "" : "s");
        }

        static string EarlyBy(TimeSpan span)
        {
            if (span < TimeSpan.FromMinutes(1)) return "less than a minute";
            long minutes = (long)Math.Round(span.TotalMinutes, MidpointRounding.AwayFromZero);
            if (minutes >= 24 * 60)
            {
                long roundedHours = (minutes + 30) / 60;
                long rest = roundedHours % 24;
                return "about " + Amount(roundedHours / 24, "day") + (rest == 0 ? "" : " and " + Amount(rest, "hour"));
            }
            long hours = minutes / 60;
            minutes %= 60;
            if (hours == 0) return "about " + Amount(minutes, "minute");
            return "about " + Amount(hours, "hour") + (minutes == 0 ? "" : " and " + Amount(minutes, "minute"));
        }

        void SetForecast(string lead, string result)
        {
            Text("ForecastLead", lead);
            Text("ForecastResult", result);
        }

        void ShowForecast(Plan plan, WeeklyPace pace)
        {
            string lead, result;
            if (plan.Remaining == 0)
            {
                lead = "You’ve used your full weekly allowance. ";
                result = "It renews at reset.";
            }
            else if (plan.Remaining == 100)
            {
                lead = "No usage reported this week. ";
                result = "Your full allowance remains.";
            }
            else if (pace.JustStarted)
            {
                lead = "The week is just starting. ";
                result = "It’s too early to forecast usage.";
            }
            else if (pace.RunOut.HasValue)
            {
                var estimate = pace.RunOut.Value;
                var local = pace.LocalRunOut(plan.Reset);
                lead = "At this week’s average, you’d run out around " +
                    local.ToString("dddd", CultureInfo.CurrentCulture) + " at " + local.ToShortTimeString() + ", ";
                result = EarlyBy(plan.Reset - estimate) + " before reset.";
            }
            else
            {
                lead = ResetLead;
                result = ResetResult;
            }
            SetForecast(lead, result);
        }

        void DrawPace(Plan p, WeeklyPace pace, DateTimeOffset now, bool checking, int fullRingPoints)
        {
            Target = pace == null ? 0 : (double)pace.Target;
            Text("Unit", "pace points");
            ShowPoints(pace == null ? "—" : pace.Signed, pace != null);
            Fraction = pace == null ? 0 : Math.Max(-1, Math.Min(1, (double)pace.Points / fullRingPoints));
            Text("Next", p == null ? "—" : Duration(p.Reset - now));
            Text("CompactSummary", pace == null ? "" : p.Remaining == 0 ? "Reset " + When(p.Reset) :
                "Pace target " + Points(pace.Target) + "% \u00b7 " + Points(p.Remaining) + "% left");
            if (pace == null)
            {
                Text("Advice", checking ? "Checking…" : "Unavailable");
                Text("Goal", "Waiting for Codex");
                Text("Spent", "");
                return;
            }

            ShowForecast(p, pace);
            Text("Advice", pace.Points > 0 ? "Ahead of pace" : pace.Points < 0 ? "Below pace" : "At zero");
            Text("Goal", Guidance(p, pace));
            Text("Spent", "Pace target  " + Points(pace.Target) + "%");
        }

        string Guidance(Plan plan, WeeklyPace pace)
        {
            if (plan.Remaining == 0) return "Weekly limit reached. Wait for reset.";
            if (!pace.Warning) return "Keep this above zero.";
            if (pace.Points == 0) return "Pause to get above zero.";
            if (!pace.CanRecover) return "Too little time to recover before reset.";
            string ending = compact ? " to reach\u00a0zero." : " to reach zero.";
            return "Pause for about " + Duration(pace.UntilEven) + ending;
        }

        void DrawDaily(Plan p, bool checking, bool stale)
        {
            Target = p == null ? 0 : (double)p.Target;
            bool stop = p != null && p.Left == 0;
            ShowPoints(p == null ? "—" : Points(p.Left), p != null && !stale);
            Text("Unit", p != null && p.Left == 1 ? "point left" : "points left");
            // The ring can run backwards after today's stop point. Spendable points still stop at zero.
            Fraction = p == null || p.Allowance == 0 ? 0 :
                Math.Max(-1, Math.Min(1, (double)p.DailyBalance / (double)p.Allowance));
            Text("Advice", p == null ? (checking ? "Checking…" : "Unavailable") : DailyAdvice(stop, p.Target));
            if (p != null && p.StandardTarget != p.Target)
                StandardAdvice = DailyAdvice(p.Remaining <= p.StandardTarget, p.StandardTarget);
            Text("Goal", p == null ? "Waiting for Codex" : stop ?
                "Daily target  " + Points(p.Target) + "%" : "on the weekly meter");
            Text("Spent", p == null ? "" : p.Left > p.Allowance ? "Balance increased" :
                p.DailyBalance < 0 ? Points(-p.DailyBalance) + " points over" :
                Points(p.Allowance - p.Left) +
                " of " + Points(p.Allowance) + " points used");
            // Keep the existing next-allowance line at the ordinary cutoff. Switching
            // to a shorter summary here would move the compact status and controls.
            Text("CompactSummary", p == null ? "" : p.Remaining == 0 ? "Reset " + When(p.Reset) :
                stop || p.Remaining <= p.StandardTarget ? "Next allowance " + When(p.NextDay) :
                Points(p.Remaining) + "% left this week");
        }

        static string DailyAdvice(bool stop, decimal target)
        {
            return stop ? "Stop for today" : "Stop at " + Points(target) + "%";
        }
    }
}
