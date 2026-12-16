using System;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace Pacer
{
    // A private pipe to the GTK process. Only display values cross this boundary.
    internal sealed class Engine
    {
        readonly Budget budget;
        readonly ModeChoice mode;
        readonly SleepChoice sleep;
        readonly TrayIconChoice tray;
        readonly AppearanceChoice appearance;
        readonly ThemeCatalog catalog = ThemeCatalog.Load();
        readonly CancellationTokenSource stop = new CancellationTokenSource();
        DateTimeOffset due;
        Task<Reading> reading;
        string error, validation;

        Engine(string config, string state)
        {
            budget = new Budget(state);
            mode = new ModeChoice(config);
            sleep = new SleepChoice(config);
            tray = new TrayIconChoice(config);
            appearance = new AppearanceChoice(config);
        }

        object Handle(string[] command)
        {
            string alert = null;
            bool compact = command[0] == "compact";
            switch (command[1])
            {
                case "weekly": case "daily": mode.Set(command[1] == "weekly"); break;
                case "points": case "clock": tray.Set(command[1] == "points"); break;
                case "sleep":
                    TimeSpan length, start;
                    if (SleepChoice.TryDuration(command[3], out length) && SleepChoice.TryBedtime(command[4], out start))
                    {
                        sleep.Set(command[2] == "on", length, start);
                        validation = null;
                    }
                    else validation = "Enter sleep hours from 0.02 to 23.99 and a bedtime like 23:00.";
                    break;
                case "theme":
                    var key = command[2];
                    appearance.Set(key == "system" ? (bool?)null : key == "dark", catalog.Find(key));
                    break;
            }
            if (reading != null && reading.IsCompleted)
            {
                try
                {
                    var previous = budget.Last;
                    var plan = budget.Update(reading.GetAwaiter().GetResult(), DateTimeOffset.Now);
                    error = null;
                    alert = RefreshPolicy.Alert(previous, plan, mode.Weekly, sleep);
                }
                catch (ReadFailure ex) { error = ex.Message; }
                catch (Exception) { error = "Could not update usage. Refresh to try again."; }
                reading = null;
                due = RefreshPolicy.Next(budget.Last, DateTimeOffset.Now, error != null);
            }
            if (reading == null && (command[1] == "refresh" || DateTimeOffset.Now >= due ||
                due - DateTimeOffset.Now > TimeSpan.FromMinutes(2)))
            {
                TimeZoneInfo.ClearCachedData();
                reading = Task.Run(() => CodexReader.Read(stop.Token));
            }
            var theme = catalog.Find(appearance.ThemeId);
            string notices = string.Join(" ", mode.Weekly ? validation : null, budget.Warning, sleep.Warning, tray.Warning,
                appearance.Warning, catalog.Warning, appearance.ThemeId != null && theme == null ?
                "Saved theme unavailable. Using System Default." : null).Trim();
            var view = new PacingDisplay(budget.Last, DateTimeOffset.Now, reading != null, error,
                notices, mode, sleep, compact);
            return new {
                view.Texts, view.Fraction, view.Remaining, view.Target, view.TrayLabel, view.Hint,
                mode.Weekly, sleep.Enabled, sleep.HoursText, sleep.BedtimeText, tray.ShowPoints,
                Checking = reading != null, Alert = alert, Invalid = validation != null,
                Theme = theme != null ? theme.Id : appearance.Dark == null ? "system" : appearance.Dark.Value ? "dark" : "light"
            };
        }

        static void Main(string[] args)
        {
            var engine = new Engine(args[0], args[1]);
            var json = new JavaScriptSerializer();
            var themes = new System.Collections.Generic.List<object>();
            foreach (var theme in engine.catalog.Themes)
            {
                var roles = new System.Collections.Generic.Dictionary<string, string>();
                foreach (var pair in theme.Roles)
                    roles.Add(pair.Key, "#" + (pair.Value.ToArgb() & 0xffffff).ToString("X6"));
                var swatches = Array.ConvertAll(theme.Swatches, c => "#" + (c.ToArgb() & 0xffffff).ToString("X6"));
                themes.Add(new { theme.Id, theme.Name, theme.Dark, theme.Description, Swatches = swatches, Roles = roles });
            }
            try
            {
                Console.WriteLine(json.Serialize(themes));
                string line;
                while ((line = Console.ReadLine()) != null)
                    Console.WriteLine(json.Serialize(engine.Handle(json.Deserialize<string[]>(line))));
            }
            finally
            {
                engine.stop.Cancel();
                if (engine.reading != null)
                    try { engine.reading.Wait(1500); } catch (AggregateException) { }
            }
        }
    }
}
