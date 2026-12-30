// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System;
using System.Globalization;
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
        readonly TrayIconChoice tray;
        readonly AlwaysOnTopChoice stacking;
        readonly CompactLockChoice compactLock;
        readonly ForecastInterval forecast;
        readonly WeeklyRingRange ringRange;
        readonly AppearanceChoice appearance;
        readonly ThemeCatalog catalog;
        readonly CancellationTokenSource stop = new CancellationTokenSource();
        DateTimeOffset due;
        Task<Reading> reading;
        string error;

        Engine(string config, string state)
        {
            budget = new Budget(state, null, config);
            mode = new ModeChoice(config);
            tray = new TrayIconChoice(config);
            stacking = new AlwaysOnTopChoice(config);
            compactLock = new CompactLockChoice(config);
            forecast = new ForecastInterval(config);
            ringRange = new WeeklyRingRange(config);
            appearance = new AppearanceChoice(config);
            catalog = ThemeCatalog.Load(config);
            appearance.Resolve(catalog);
        }

        object Handle(string[] command)
        {
            // Editing a draft must not refresh usage, change the plan or reset a timer.
            if (command.Length == 5 && command[1] == "parse-reset")
            {
                var input = new ResetInput(command[3], DateTime.Today, command[4] == "date");
                return new {
                    Token = command[2], input.Error,
                    Date = input.Day.HasValue ? input.Day.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : null,
                    Time = input.Minutes.HasValue ? DateTime.Today.AddMinutes(input.Minutes.Value)
                        .ToString("HH:mm", CultureInfo.InvariantCulture) : null
                };
            }
            string alert = null;
            string themeError = null;
            string resetError = null;
            object themes = null;
            bool compact = command[0] == "compact";
            budget.ExpireReset(DateTimeOffset.Now);
            switch (command[1])
            {
                case "weekly": case "daily": mode.Set(command[1] == "weekly"); break;
                case "points": case "clock": tray.Set(command[1] == "points"); break;
                case "topmost": case "normal": stacking.Set(command[1] == "topmost"); break;
                case "lock": case "unlock": compactLock.Set(command[1] == "lock"); break;
                case "rollover": case "standard":
                    if (!compact && !mode.Weekly && budget.Last != null && budget.Last.CanRollover)
                        budget.SetRollover(command[1] == "rollover");
                    break;
                case "weekly-range":
                    int points;
                    if (command.Length == 3 && WeeklyRingRange.TryParse(command[2], out points))
                        ringRange.Select(points);
                    break;
                case "interval":
                    int seconds;
                    if (command.Length == 3 && int.TryParse(command[2], NumberStyles.None,
                        CultureInfo.InvariantCulture, out seconds)) forecast.Select(seconds);
                    break;
                case "reset":
                    if (command.Length != 3) break;
                    TimeZoneInfo.ClearCachedData();
                    var edited = DateTimeOffset.Now;
                    resetError = budget.SetReset(command[2], edited);
                    if (resetError == null)
                    {
                        var cutoff = RefreshPolicy.Next(budget.Last, edited, error != null);
                        if (cutoff < due) due = cutoff;
                    }
                    break;
                case "allowance":
                    if (command.Length != 3) break;
                    int? minutes = null;
                    if (command[2] != "automatic")
                    {
                        int value;
                        if (!int.TryParse(command[2], NumberStyles.None, CultureInfo.InvariantCulture, out value)
                            || value >= 1440) break;
                        minutes = value;
                    }
                    TimeZoneInfo.ClearCachedData();
                    var now = DateTimeOffset.Now;
                    if (budget.SetAllowanceTime(minutes, now))
                    {
                        var next = RefreshPolicy.Next(budget.Last, now, error != null);
                        if (next < due) due = next;
                    }
                    break;
                case "theme":
                    var key = command[2];
                    bool? manual = key == "dark" ? true : key == "light" ? false : (bool?)null;
                    appearance.Set(manual, catalog.FromKey(key));
                    break;
                case "reload-themes":
                    catalog.Reload();
                    appearance.Resolve(catalog);
                    themes = ThemeList();
                    break;
                case "export-themes":
                    var selected = command[2] == "" ? null : catalog.FromKey(command[2]);
                    themeError = selected == null && command[2] != "" ? "Theme unavailable." :
                        catalog.Export(command[3], selected, command[4] == "separate", command[4] == "single");
                    break;
                case "import-themes": case "remove-theme":
                    bool removing = command[1] == "remove-theme";
                    if (!removing) appearance.Resolve(catalog, true);
                    bool reset = removing && catalog.Find(command[2]) == catalog.FromKey(appearance.ThemeId);
                    themeError = removing ? catalog.Remove(command[2]) : catalog.Import(command[2]);
                    if (themeError == null)
                    {
                        if (reset) appearance.Set(null);
                        themes = ThemeList();
                    }
                    break;
            }
            if (reading != null && reading.IsCompleted)
            {
                try
                {
                    var previous = budget.Last;
                    var plan = budget.Update(reading.GetAwaiter().GetResult(), DateTimeOffset.Now);
                    error = null;
                    alert = RefreshPolicy.Alert(previous, plan, mode.Weekly);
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
            var theme = catalog.FromKey(appearance.ThemeId);
            var displayTime = DateTimeOffset.Now;
            budget.ExpireReset(displayTime);
            string notices = string.Join(" ", budget.Warning, budget.ResetWarning, mode.Weekly ? null : budget.TimeWarning,
                mode.Weekly ? null : budget.RolloverWarning,
                tray.Warning, stacking.Warning, compactLock.Warning, forecast.Warning, ringRange.Warning, appearance.Warning,
                catalog.Warning).Trim();
            var view = new PacingDisplay(budget.Last, displayTime, reading != null, error,
                notices, mode, compact, budget.AllowanceTime, budget.CustomEnd, ringRange.Points);
            // Weekly guidance uses different line breaks in the narrow card.
            if (command[0] == "both" && mode.Weekly)
                view.Texts["CompactGoal"] = new PacingDisplay(budget.Last, displayTime, reading != null,
                    error, notices, mode, true, budget.AllowanceTime, budget.CustomEnd, ringRange.Points).Texts["Goal"];
            var initial = budget.ResetDefault(displayTime);
            var tick = reading != null ? displayTime.AddMilliseconds(200) : due;
            if (budget.CustomEnd < tick) tick = budget.CustomEnd.Value;
            return new {
                ForecastSample = PacingDisplay.ResetLead + PacingDisplay.ResetResult,
                view.Texts, view.Fraction, view.Remaining, view.Target, view.TrayLabel, Hint = view.Tip.Text,
                budget.Rollover, view.CanRollover, view.StandardAdvice, view.DailyHint,
                mode.Weekly, tray.ShowPoints, stacking.AlwaysOnTop, compactLock.Locked, budget.AllowanceTime, budget.TimeWarning,
                ResetError = resetError, ResetDefault = initial, OneTimeReset = budget.CustomEnd.HasValue ? initial : null,
                ResetMinute = budget.Last == null ? (int?)null : (int)budget.Last.Reset.LocalDateTime.TimeOfDay.TotalMinutes,
                // Check pending work promptly, then return to the normal display cadence.
                ForecastSeconds = forecast.Seconds, WeeklyRingRange = ringRange.Points,
                TickDelay = forecast.Delay(displayTime, tick),
                Checking = reading != null, Alert = alert,
                ThemeError = themeError, Themes = themes, ThemeWarning = catalog.Warning ?? appearance.Warning,
                ImportStatus = command[1] == "import-themes" ? catalog.ImportStatus : null,
                Theme = theme != null ? theme.Key : appearance.Dark == null ? "system" : appearance.Dark.Value ? "dark" : "light"
            };
        }

        object ThemeList()
        {
            var themes = new System.Collections.Generic.List<object>();
            foreach (var theme in catalog.Themes)
            {
                var roles = new System.Collections.Generic.Dictionary<string, string>();
                foreach (var pair in theme.Roles)
                    roles.Add(pair.Key, "#" + (pair.Value.ToArgb() & 0xffffff).ToString("X6"));
                var swatches = Array.ConvertAll(theme.Swatches, c => "#" + (c.ToArgb() & 0xffffff).ToString("X6"));
                var partner = catalog.Partner(theme);
                themes.Add(new { theme.Id, theme.Key, theme.Name, theme.Dark, theme.Mode, theme.Description,
                    theme.ScrimOpacity, Personal = catalog.IsPersonal(theme),
                    FileName = ThemeCatalog.DefaultFileName(theme),
                    SingleFileName = ThemeCatalog.DefaultFileName(theme, true),
                    Partner = partner == null ? null : partner.Key, Swatches = swatches, Roles = roles });
            }
            return themes;
        }

        static void Main(string[] args)
        {
            var engine = new Engine(args[0], args[1]);
            // Resolved role colors can be longer than the swatch IDs stored on disk.
            var json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            try
            {
                Console.WriteLine(json.Serialize(engine.ThemeList()));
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
