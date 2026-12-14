using System;
using System.Globalization;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Pacer
{
    internal sealed class Dashboard
    {
        public readonly Window Window;
        public Button Refresh { get { return Get<Button>("Refresh"); } }
        public CheckBox Startup { get { return Get<CheckBox>("Startup"); } }

        public void ShowStartup(bool? enabled, string message)
        {
            Startup.IsChecked = enabled;
            Startup.IsEnabled = enabled.HasValue;
            Text("StartupNotice", message);
            Get<TextBlock>("StartupNotice").Visibility = message == null ? Visibility.Collapsed : Visibility.Visible;
        }

        public Button Hide { get { return Get<Button>("Hide"); } }

        public readonly Appearance Appearance;

        public Dashboard(AppearanceChoice choice, ThemeCatalog catalog = null)
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Dashboard.xaml"))
                Window = (Window)XamlReader.Load(stream);
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Controls.xaml"))
                Window.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Load(stream));
            Appearance = new Appearance(Window, choice, catalog);
            Window.SourceInitialized += delegate { Appearance.Apply(); };
            Get<Border>("Bar").Loaded += delegate { ResizeBar(); };
            ((Grid)Get<Border>("Bar").Parent).SizeChanged += delegate { ResizeBar(); };
        }

        T Get<T>(string name) { return (T)Window.FindName(name); }
        void Text(string name, string value) { Get<TextBlock>(name).Text = value; }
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
            if (fraction >= 1) return new EllipseGeometry(new Point(66, 66), 61, 61);
            if (fraction <= 0) return Geometry.Empty;
            double angle = 2 * Math.PI * fraction;
            var end = new Point(66 + 61 * Math.Sin(angle), 66 - 61 * Math.Cos(angle));
            var path = new StreamGeometry();
            using (var context = path.Open())
            {
                context.BeginFigure(new Point(66, 5), false, false);
                context.ArcTo(end, new Size(61, 61), 0, fraction > .5, SweepDirection.Clockwise, true, false);
            }
            return path;
        }

        Plan shown;

        void ResizeBar()
        {
            var bar = Get<Border>("Bar");
            var marker = Get<Border>("Marker");
            double width = ((Grid)bar.Parent).ActualWidth;
            bar.Width = shown == null ? 0 : width * (double)shown.Remaining / 100;
            marker.Visibility = shown != null && shown.Target > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (shown != null)
                marker.Margin = new Thickness(Math.Max(0, width * (double)shown.Target / 100 - 2), 0, 0, 0);
        }

        public string Draw(Plan last, DateTimeOffset now, bool checking, string error, string warning)
        {
            bool expired = last != null && (now >= last.NextDay || now < last.Checked);
            bool stale = error != null || (last != null && now - last.Checked >= TimeSpan.FromMinutes(3));
            shown = expired ? null : last;
            var p = shown;
            bool stop = p != null && p.Left == 0;
            string notice = expired ? "Waiting for a new daily reading. " :
                stale && p != null ? "Last known values only. " : "";
            notice = (notice + error + " " + warning).Trim();
            Text("Notice", notice);
            Get<TextBlock>("Notice").Visibility = notice.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            Text("Status", checking ? "Checking Codex…" : p == null ? "No current reading" :
                (stale ? "Last read " : "Updated ") + p.Checked.LocalDateTime.ToShortTimeString());
            Refresh.IsEnabled = !checking;

            Text("Days", p == null ? "Weekly plan" : p.Days == 1 ? "Final day" : p.Days + " days left");
            Text("Left", p == null ? "—" : Points(p.Left));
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
            Text("Weekly", p == null ? "—" : Points(p.Remaining) + "%");
            Text("Next", p == null ? "—" : When(p.NextDay));
            Text("Reset", p == null ? "—" : When(p.Reset));
            ResizeBar();
            if (p == null) return checking ? "Checking Codex…" : "Weekly usage unavailable";
            if (stale) return "Reading out of date · Open to check";
            return (stop ? "Stop for today" : Points(p.Left) + " pts left today") +
                " · " + Points(p.Remaining) + "% weekly";
        }
    }
}
