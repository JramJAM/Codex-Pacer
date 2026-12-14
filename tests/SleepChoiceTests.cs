using System;
using System.Globalization;
using System.IO;
using System.Threading;

namespace Pacer
{
    internal static class SleepChoiceTests
    {
        static void Check(bool ok, string step)
        {
            if (!ok) throw new Exception("Sleep settings failed at " + step);
        }

        static void ParseInputs()
        {
            TimeSpan time;
            Check(SleepChoice.TryDuration(" 7.5 ", out time) && time == TimeSpan.FromMinutes(450), "decimal hours");
            Check(SleepChoice.TryDuration("0.025", out time) && time == TimeSpan.FromMinutes(2), "half minute");
            foreach (string input in new[] { null, "", "0", "-1", "0.01", "24", "23.999", "1e1", "8:30", "word", decimal.MaxValue.ToString() })
                Check(!SleepChoice.TryDuration(input, out time), "reject invalid duration");
            foreach (string input in new[] { "23:00", "11 PM", "11pm", "11:00 pm" })
                Check(SleepChoice.TryBedtime(input, out time) && time == TimeSpan.FromHours(23), "bedtime formats");
            Check(SleepChoice.TryBedtime("7:09", out time) && time == new TimeSpan(7, 9, 0), "single digit hour");
            Check(SleepChoice.TryBedtime("12:00 AM", out time) && time == TimeSpan.Zero, "midnight");
            Check(SleepChoice.TryBedtime("12 pm", out time) && time == TimeSpan.FromHours(12), "noon");
            foreach (string input in new[] { null, "", "11", "24:00", "23:60", "9:3", "13 PM", "0 am", "12:34:56" })
                Check(!SleepChoice.TryBedtime(input, out time), "reject invalid bedtime");
        }

        static void Reject(SleepChoice choice, TimeSpan duration, TimeSpan bedtime)
        {
            try { choice.Set(false, duration, bedtime); }
            catch (ArgumentOutOfRangeException) { return; }
            throw new Exception("Accepted invalid sleep settings.");
        }

        internal static void Run()
        {
            ParseInputs();
            string directory = Path.Combine(Path.GetTempPath(), "Pacer sleep " + Guid.NewGuid().ToString("N"));
            string file = Path.Combine(directory, "sleep.txt");
            var culture = Thread.CurrentThread.CurrentCulture;
            try
            {
                var choice = new SleepChoice(directory);
                Check(!choice.Enabled && choice.Warning == null && choice.HoursText == "8" &&
                    choice.BedtimeText == "23:00" && !File.Exists(file), "default");
                Thread.CurrentThread.CurrentCulture = new CultureInfo("fr-FR", false);
                TimeSpan duration, bedtime;
                Check(SleepChoice.TryDuration("7,5", out duration) && duration == TimeSpan.FromMinutes(450) &&
                    SleepChoice.TryDuration("7.5", out duration) && duration == TimeSpan.FromMinutes(450), "local and dot");
                foreach (int minutes in new[] { 1, 451, 1439 })
                {
                    choice.Set(false, TimeSpan.FromMinutes(minutes), TimeSpan.Zero);
                    choice = new SleepChoice(directory);
                    Check(!choice.Enabled && choice.Duration == TimeSpan.FromMinutes(minutes) &&
                        SleepChoice.TryDuration(choice.HoursText, out duration) && duration == choice.Duration &&
                        SleepChoice.TryBedtime(choice.BedtimeText, out bedtime) && bedtime == TimeSpan.Zero, "minute round trip");
                }
                duration = TimeSpan.FromMinutes(450);
                bedtime = new TimeSpan(22, 45, 0);
                choice.Set(true, duration, bedtime);
                Check(choice.HoursText == "7,5", "localized hours");
                Thread.CurrentThread.CurrentCulture = culture;
                choice = new SleepChoice(directory);
                Check(choice.Enabled && choice.Duration == duration && choice.Bedtime == bedtime, "restart");
                var saved = File.ReadAllText(file);
                Reject(choice, TimeSpan.Zero, bedtime);
                Reject(choice, TimeSpan.FromDays(1), bedtime);
                Reject(choice, duration, TimeSpan.FromDays(1));
                Reject(choice, duration, TimeSpan.FromSeconds(30));
                Check(choice.Enabled && choice.Duration == duration && choice.Bedtime == bedtime &&
                    File.ReadAllText(file) == saved, "invalid input preserves previous settings");
                using (File.Open(file, FileMode.Open, FileAccess.Read, FileShare.None))
                {
                    var blocked = new SleepChoice(directory);
                    Check(!blocked.Enabled && blocked.Warning != null, "unreadable");
                }
                using (File.Open(file, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    choice.Set(false, duration, bedtime);
                    Check(!choice.Enabled && choice.Warning != null && File.ReadAllText(file) == saved, "failed save");
                }
                choice.Set(false, duration, bedtime);
                choice = new SleepChoice(directory);
                Check(!choice.Enabled && choice.Duration == duration && choice.Bedtime == bedtime &&
                    choice.Warning == null, "retry and disabled restart");

                foreach (string bad in new[] { "invalid", "1|on|0|30", "1|on|30|1440", "1|x|420|0", new string('a', 65) })
                {
                    File.WriteAllText(file, bad);
                    choice = new SleepChoice(directory);
                    Check(!choice.Enabled && choice.Warning != null && File.ReadAllText(file) == bad, "damaged fallback");
                }
                choice.Set(true, duration, bedtime);
                string[] backups = Directory.GetFiles(directory, "sleep.txt.*.damaged");
                Check(choice.Warning == null && new SleepChoice(directory).Enabled &&
                    backups.Length == 1 && File.ReadAllText(backups[0]) == new string('a', 65) &&
                    Directory.GetFiles(directory).Length == 2, "repair, preservation and temporary files");
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = culture;
                if (Directory.Exists(directory)) Directory.Delete(directory, true);
            }
        }
    }
}
