using System;
using System.Globalization;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Pacer
{
    internal sealed class Dashboard
    {
        internal static readonly TimeSpan MaxAge = TimeSpan.FromMinutes(3);
        public readonly Window Window;
        internal string TrayLabel { get; private set; }
        internal readonly SleepEditor Sleep;
        public Button SwitchPacing { get { return Get<Button>("SwitchPacing"); } }
        public Button CompactMode { get { return Get<Button>("CompactMode"); } }
        public Button Refresh { get { return Get<Button>("Refresh"); } }
        public CheckBox Startup { get { return Get<CheckBox>("Startup"); } }

        public RadioButton DailyMode { get { return Get<RadioButton>("DailyMode"); } }
        public RadioButton WeeklyMode { get { return Get<RadioButton>("WeeklyMode"); } }
        bool weekly;
        string modeWarning;

        public void SetMode(ModeChoice mode)
        {
            weekly = mode.Weekly;
            modeWarning = mode.Warning;
            Get<StackPanel>("SleepPanel").Visibility = weekly && Sleep != null ? Visibility.Visible : Visibility.Collapsed;
            (weekly ? WeeklyMode : DailyMode).IsChecked = true;
            Text("Heading", weekly ? "This week" : "Today’s allowance");
            string action = weekly ? "Switch to Daily Allowance" : "Switch to Weekly Pace";
            System.Windows.Automation.AutomationProperties.SetName(SwitchPacing, action);
            SwitchPacing.ToolTip = action;
            Text("NextLabel", weekly ? "Time to reset" : "Next allowance");
            Get<Border>("Marker").ToolTip = weekly ? "Balance for a pace of zero" : "Daily stop point";
        }

        public void ShowStartup(bool? enabled, string message)
        {
            Startup.IsChecked = enabled;
            Startup.IsEnabled = enabled.HasValue;
            Text("StartupNotice", message);
            Get<TextBlock>("StartupNotice").Visibility = message == null ? Visibility.Collapsed : Visibility.Visible;
        }

        public Button Hide { get { return Get<Button>("Hide"); } }

        public readonly Appearance Appearance;
        internal readonly DashboardLayout Layout;

        public Dashboard(AppearanceChoice choice, ThemeCatalog catalog = null, SleepChoice sleep = null)
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Dashboard.xaml"))
                Window = (Window)XamlReader.Load(stream);
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Controls.xaml"))
                Window.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Load(stream));
            Layout = new DashboardLayout(Window);
            Appearance = new Appearance(Window, Layout, choice, catalog);
            if (sleep != null) Sleep = new SleepEditor(Window, sleep);
            Window.SourceInitialized += delegate { Appearance.Apply(); };
            Get<Border>("Bar").Loaded += delegate { ResizeBar(); };
            Get<Canvas>("BalanceTrack").SizeChanged += delegate { ResizeBar(); };
        }

        T Get<T>(string name) { return (T)Window.FindName(name); }
        void Text(string name, string value) { Get<TextBlock>(name).Text = value; }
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

        static Geometry Ring(double fraction)
        {
            bool negative = fraction < 0;
            fraction = Math.Abs(fraction);
            if (fraction >= 1) return new EllipseGeometry(new Point(66, 66), 61, 61);
            if (fraction <= 0) return Geometry.Empty;
            double angle = 2 * Math.PI * fraction * (negative ? -1 : 1);
            var end = new Point(66 + 61 * Math.Sin(angle), 66 - 61 * Math.Cos(angle));
            var path = new StreamGeometry();
            using (var context = path.Open())
            {
                context.BeginFigure(new Point(66, 5), false, false);
                context.ArcTo(end, new Size(61, 61), 0, fraction > .5,
                    negative ? SweepDirection.Counterclockwise : SweepDirection.Clockwise, true, false);
            }
            return path;
        }

        Plan shown;
        decimal markerTarget;

        void ResizeBar()
        {
            var bar = Get<Border>("Bar");
            var marker = Get<Border>("Marker");
            double width = Get<Canvas>("BalanceTrack").ActualWidth;
            bar.Width = shown == null ? 0 : width * (double)shown.Remaining / 100;
            marker.Visibility = shown != null && markerTarget > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (shown != null)
                Canvas.SetLeft(marker, Math.Max(0, Math.Min(width - 4, width * (double)markerTarget / 100 - 2)));
        }

        public string Draw(Plan last, DateTimeOffset now, bool checking, string error, string warning)
        {
            bool expired = last != null && (now >= (weekly ? last.Reset : last.NextDay) || now < last.Checked);
            bool stale = error != null || (last != null && now - last.Checked >= MaxAge);
            shown = expired || (weekly && stale) ? null : last;
            var p = shown;
            if (!weekly || p == null) SetForecast("", "");
            string notice = weekly && (expired || (stale && last != null)) ? "Waiting for a fresh weekly reading. " :
                expired ? "Waiting for a new daily reading. " :
                stale && p != null ? "Last known values only. " : "";
            notice = (notice + error + " " + warning + " " + modeWarning).Trim();
            Text("Notice", notice);
            Get<TextBlock>("Notice").Visibility = notice.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            Text("Status", checking ? "Checking Codex…" : p == null ? "No current reading" :
                (stale ? "Last read " : "Updated ") + p.Checked.LocalDateTime.ToShortTimeString());
            Refresh.IsEnabled = !checking;

            int days = p == null ? 0 : weekly ? Math.Min(7, (int)Math.Ceiling((p.Reset - now).TotalDays)) : p.Days;
            Text("Days", days == 0 ? "Weekly plan" : days == 1 ? "Final day" : days + " days left");
            Text("Weekly", p == null ? "—" : Points(p.Remaining) + "%");
            Text("Reset", p == null ? "—" : When(p.Reset));
            string hint = weekly ? DrawPace(p, now, checking) : DrawDaily(p, checking, stale);
            ResizeBar();
            return hint;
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
            var label = Get<TextBlock>("Forecast");
            label.Visibility = Layout.IsCompact || lead.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            Get<Run>("ForecastLead").Text = lead;
            Get<Run>("ForecastResult").Text = result;
            System.Windows.Automation.AutomationProperties.SetName(label, lead + result);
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
            else if (pace.NoAwakeTimeLeft)
            {
                lead = "Your schedule has ";
                result = "no awake time left before reset.";
            }
            else if (pace.JustStarted)
            {
                lead = pace.Adjusted ? "Less than a minute of awake time has passed. " : "The week is just starting. ";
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
                lead = (pace.Adjusted ? "At this week’s average while awake, " : "At this week’s average, ") +
                    "you’d run out around " +
                    local.ToString("dddd", CultureInfo.CurrentCulture) + " at " + local.ToShortTimeString() + ", ";
                result = EarlyBy(plan.Reset - estimate) + " before reset.";
            }
            else
            {
                lead = pace.Adjusted ? "At this week’s average while awake, your allowance should " :
                    "At this week’s average, your allowance should ";
                result = "last until reset.";
            }
            SetForecast(lead, result);
        }

        string DrawPace(Plan p, DateTimeOffset now, bool checking)
        {
            var schedule = p == null || Sleep == null ? null : WeeklyPace.Schedule(p, Sleep.Choice);
            var pace = p == null ? null : new WeeklyPace(p, now, schedule);
            markerTarget = pace == null ? 0 : pace.Target;
            Text("Unit", "pace points");
            ShowPoints(pace == null ? "—" : pace.Signed, pace != null);
            Get<Path>("Meter").Data = Ring(pace == null ? 0 : (double)pace.Points / 100);
            Text("Next", p == null ? "—" : Duration(p.Reset - now));
            Text("CompactSummary", pace == null ? "" : p.Remaining == 0 ? "Reset " + When(p.Reset) :
                pace.NoAwakeTimeLeft ? Points(p.Remaining) + "% left" :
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
            if (pace.NoAwakeTimeLeft) return "No awake time left before reset.";
            if (!pace.Warning) return pace.Sleeping ? "Sleep hours · Target paused." : "Keep this above zero.";
            if (pace.Points == 0) return pace.Sleeping ? "Pace rises after sleep if you pause." : "Pause to get above zero.";
            if (!pace.CanRecover) return "Too little time to recover before reset.";
            string ending = Layout.IsCompact ? " to reach\u00a0zero." : " to reach zero.";
            return "Pause for about " + Duration(pace.AwakeBreak) + ending;
        }

        string DrawDaily(Plan p, bool checking, bool stale)
        {
            markerTarget = p == null ? 0 : p.Target;
            bool stop = p != null && p.Left == 0;
            ShowPoints(p == null ? "—" : Points(p.Left), p != null && !stale);
            Text("Unit", p != null && p.Left == 1 ? "point left" : "points left");
            Get<Path>("Meter").Data = Ring(p == null || p.Allowance == 0 ? 0 : (double)(p.Left / p.Allowance));
            Text("Advice", p == null ? (checking ? "Checking…" : "Unavailable") :
                stop ? "Stop for today" : "Stop at " + Points(p.Target) + "%");
            Text("Goal", p == null ? "Waiting for Codex" : stop ?
                "Daily target  " + Points(p.Target) + "%" : "on the weekly meter");
            Text("Spent", p == null ? "" : p.Left > p.Allowance ? "Balance increased" :
                p.Remaining < p.Target ? Points(p.Target - p.Remaining) + " points over" :
                Points(p.Allowance - p.Left) +
                " of " + Points(p.Allowance) + " points used");
            Text("Next", p == null ? "—" : When(p.NextDay));
            Text("CompactSummary", p == null ? "" : p.Remaining == 0 ? "Reset " + When(p.Reset) :
                stop ? "Next allowance " + When(p.NextDay) : Points(p.Remaining) + "% left this week");
            if (p == null || stale) return checking ? "Daily Allowance · Checking…" : "Daily Allowance · No current reading";
            if (stop) return "Daily Allowance 0 pts · Stop for today";
            return "Daily Allowance " + TrayLabel + " pts left · " + Points(p.Remaining) + "% weekly";
        }
    }
}
