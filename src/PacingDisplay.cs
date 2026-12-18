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
        internal string TrayLabel { get; private set; }
        internal string Hint { get; private set; }
        readonly bool compact;

        internal PacingDisplay(Plan last, DateTimeOffset now, bool checking, string error,
            string warning, ModeChoice mode, bool compact, int? allowanceTime = null)
        {
            this.compact = compact;
            bool weekly = mode != null && mode.Weekly;
            string modeWarning = mode == null ? null : mode.Warning;
            Text("Heading", Heading(weekly));
            Text("NextLabel", NextLabel(weekly));
            bool expired = last != null && (now >= (weekly ? last.Reset : last.NextDay) || now < last.Checked);
            bool stale = error != null || (last != null && now - last.Checked >= MaxAge);
            var p = expired || (weekly && stale) ? null : last;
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

            int days = p == null ? 0 : weekly ? Math.Min(7, (int)Math.Ceiling((p.Reset - now).TotalDays)) : p.Days;
            Text("Days", days == 0 ? "Weekly plan" : days == 1 ? "Final day" : days + " days left");
            Text("Weekly", p == null ? "—" : Points(p.Remaining) + "%");
            Text("Reset", p == null ? "—" : When(p.Reset));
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
            Hint = weekly ? DrawPace(p, now, checking) : DrawDaily(p, checking, stale);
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
        static string Points(decimal value)
        {
            return value > 0 && value < .05m ? "<0.1" : value.ToString("0.#");
        }

        static string When(DateTimeOffset time)
        {
            return time.LocalDateTime.ToString("ddd, MMM d", CultureInfo.CurrentCulture) + "  ·  " + time.LocalDateTime.ToShortTimeString();
        }

        static string Duration(TimeSpan span)
        {
            int minutes = (int)Math.Ceiling(span.TotalMinutes);
            return minutes < 60 ? minutes + " min" : minutes / 60 + "h " + minutes % 60 + "m";
        }

        static string Amount(int count, string unit)
        {
            return count + " " + unit + (count == 1 ? "" : "s");
        }

        static string EarlyBy(TimeSpan span)
        {
            if (span < TimeSpan.FromMinutes(1)) return "less than a minute";
            int minutes = (int)Math.Round(span.TotalMinutes, MidpointRounding.AwayFromZero);
            if (minutes >= 24 * 60)
            {
                int roundedHours = (minutes + 30) / 60;
                int rest = roundedHours % 24;
                return "about " + Amount(roundedHours / 24, "day") + (rest == 0 ? "" : " and " + Amount(rest, "hour"));
            }
            int hours = minutes / 60;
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
                // Round the instant before converting to local time, including
                // when a daylight-saving change falls between now and run-out.
                var estimate = pace.RunOut.Value;
                long remainder = estimate.UtcTicks % TimeSpan.TicksPerMinute;
                var nearest = estimate.AddTicks((remainder >= TimeSpan.TicksPerMinute / 2 ?
                    TimeSpan.TicksPerMinute : 0) - remainder);
                var local = (nearest < plan.Reset ? nearest : estimate).LocalDateTime;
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

        string DrawPace(Plan p, DateTimeOffset now, bool checking)
        {
            var pace = p == null ? null : new WeeklyPace(p, now);
            Target = pace == null ? 0 : (double)pace.Target;
            Text("Unit", "pace points");
            ShowPoints(pace == null ? "—" : pace.Signed, pace != null);
            const double fullRingPoints = 10;
            Fraction = pace == null ? 0 : Math.Max(-1, Math.Min(1, (double)pace.Points / fullRingPoints));
            Text("Next", p == null ? "—" : Duration(p.Reset - now));
            Text("CompactSummary", pace == null ? "" : p.Remaining == 0 ? "Reset " + When(p.Reset) :
                "Pace target " + Points(pace.Target) + "% \u00b7 " + Points(p.Remaining) + "% left");
            if (pace == null)
            {
                Text("Advice", checking ? "Checking…" : "Unavailable");
                Text("Goal", "Waiting for Codex");
                Text("Spent", "");
                return checking ? "Weekly Pace · Checking…" : "Weekly Pace · No current reading";
            }

            ShowForecast(p, pace);
            Text("Advice", pace.Points > 0 ? "Ahead of pace" : pace.Points < 0 ? "Below pace" : "At zero");
            Text("Goal", Guidance(p, pace));
            Text("Spent", "Pace target  " + Points(pace.Target) + "%");
            return "Weekly Pace " + pace.Signed + " pts · " + (pace.Warning ? "Pause" : "Ahead") +
                " · " + Points(p.Remaining) + "% left";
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

        string DrawDaily(Plan p, bool checking, bool stale)
        {
            Target = p == null ? 0 : (double)p.Target;
            bool stop = p != null && p.Left == 0;
            ShowPoints(p == null ? "—" : Points(p.Left), p != null && !stale);
            Text("Unit", p != null && p.Left == 1 ? "point left" : "points left");
            Fraction = p == null || p.Allowance == 0 ? 0 : (double)(p.Left / p.Allowance);
            Text("Advice", p == null ? (checking ? "Checking…" : "Unavailable") :
                stop ? "Stop for today" : "Stop at " + Points(p.Target) + "%");
            Text("Goal", p == null ? "Waiting for Codex" : stop ?
                "Daily target  " + Points(p.Target) + "%" : "on the weekly meter");
            Text("Spent", p == null ? "" : p.Left > p.Allowance ? "Balance increased" :
                p.Remaining < p.Target ? Points(p.Target - p.Remaining) + " points over" :
                Points(p.Allowance - p.Left) +
                " of " + Points(p.Allowance) + " points used");
            Text("CompactSummary", p == null ? "" : p.Remaining == 0 ? "Reset " + When(p.Reset) :
                stop ? "Next allowance " + When(p.NextDay) : Points(p.Remaining) + "% left this week");
            if (p == null || stale) return checking ? "Daily Allowance · Checking…" : "Daily Allowance · No current reading";
            if (stop) return "Daily Allowance 0 pts · Stop for today";
            return "Daily Allowance " + TrayLabel + " pts left · " + Points(p.Remaining) + "% weekly";
        }
    }
}
