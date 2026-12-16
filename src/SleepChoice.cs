using System;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace Pacer
{
    internal sealed class SleepChoice
    {
        readonly string file;
        internal bool Enabled { get; private set; }
        internal TimeSpan Duration { get; private set; }
        internal TimeSpan Bedtime { get; private set; }
        internal string Warning { get; private set; }
        internal string HoursText { get { return Duration.TotalHours.ToString("0.##", CultureInfo.CurrentCulture); } }
        internal string BedtimeText { get { return Bedtime.ToString(@"hh\:mm", CultureInfo.InvariantCulture); } }

        internal SleepChoice(string directory)
        {
            file = Path.Combine(directory, "sleep.txt");
            Duration = TimeSpan.FromHours(8);
            Bedtime = TimeSpan.FromHours(23);
            try
            {
                TimeSpan duration, bedtime;
                Enabled = Read(out duration, out bedtime);
                Duration = duration;
                Bedtime = bedtime;
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
            catch (FormatException)
            {
                Warning = "Invalid sleep settings. Sleep Modifier is off. Change the schedule to repair it.";
            }
            catch (Exception error)
            {
                if (!(error is IOException || error is UnauthorizedAccessException)) throw;
                Warning = "Cannot read sleep settings. Check folder permissions and try again.";
            }
        }

        internal static bool TryDuration(string value, out TimeSpan duration)
        {
            duration = TimeSpan.Zero;
            if (string.IsNullOrWhiteSpace(value)) return false;
            value = value.Trim();
            decimal hours;
            const NumberStyles style = NumberStyles.AllowDecimalPoint;
            if (!decimal.TryParse(value, style, CultureInfo.CurrentCulture, out hours) &&
                !decimal.TryParse(value, style, CultureInfo.InvariantCulture, out hours)) return false;
            if (hours >= 24 || hours * 60 < 1) return false;
            int minutes = (int)Math.Round(hours * 60, MidpointRounding.AwayFromZero);
            if (minutes >= 1440) return false;
            duration = TimeSpan.FromMinutes(minutes);
            return true;
        }

        internal static bool TryBedtime(string value, out TimeSpan bedtime)
        {
            bedtime = TimeSpan.Zero;
            if (string.IsNullOrWhiteSpace(value)) return false;
            var match = Regex.Match(value.Trim(), @"\A([0-9]{1,2})(?::([0-5][0-9]))?\s*([AP]M)?\z",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (!match.Success) return false;
            int hour = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
            if (match.Groups[3].Success)
            {
                if (hour < 1 || hour > 12) return false;
                hour = hour % 12 + (match.Groups[3].Value.Equals("PM", StringComparison.OrdinalIgnoreCase) ? 12 : 0);
            }
            else if (hour >= 24 || !match.Groups[2].Success) return false;
            int minute = match.Groups[2].Success ? int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture) : 0;
            bedtime = new TimeSpan(hour, minute, 0);
            return true;
        }

        // Persist whole minutes so a later change to regional settings cannot alter the schedule.
        bool Read(out TimeSpan duration, out TimeSpan bedtime)
        {
            if (new FileInfo(file).Length > 64) throw new FormatException();
            var fields = File.ReadAllText(file).Trim().Split('|');
            int length, start;
            if (fields.Length != 4 || fields[0] != "1" || (fields[1] != "on" && fields[1] != "off") ||
                !int.TryParse(fields[2], NumberStyles.None, CultureInfo.InvariantCulture, out length) ||
                !int.TryParse(fields[3], NumberStyles.None, CultureInfo.InvariantCulture, out start) ||
                length < 1 || length >= 1440 || start < 0 || start >= 1440) throw new FormatException();
            duration = TimeSpan.FromMinutes(length);
            bedtime = TimeSpan.FromMinutes(start);
            return fields[1] == "on";
        }

        internal void Set(bool enabled, TimeSpan duration, TimeSpan bedtime)
        {
            if (duration <= TimeSpan.Zero || duration >= TimeSpan.FromDays(1) || duration.Ticks % TimeSpan.TicksPerMinute != 0)
                throw new ArgumentOutOfRangeException("duration");
            if (bedtime < TimeSpan.Zero || bedtime >= TimeSpan.FromDays(1) || bedtime.Ticks % TimeSpan.TicksPerMinute != 0)
                throw new ArgumentOutOfRangeException("bedtime");
            Enabled = enabled;
            Duration = duration;
            Bedtime = bedtime;
            try
            {
                Save();
                Warning = null;
            }
            catch (Exception error)
            {
                if (!(error is IOException || error is UnauthorizedAccessException)) throw;
                Warning = "Sleep settings changed for this session only. Check folder permissions and retry.";
            }
        }

        void Save()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            string temporary = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temporary, string.Format(CultureInfo.InvariantCulture, "1|{0}|{1}|{2}",
                    Enabled ? "on" : "off", Duration.Ticks / TimeSpan.TicksPerMinute, Bedtime.Ticks / TimeSpan.TicksPerMinute));
                if (File.Exists(file))
                {
                    string backup = null;
                    TimeSpan duration, bedtime;
                    try { Read(out duration, out bedtime); }
                    catch (FormatException) { backup = temporary + ".damaged"; }
                    File.Replace(temporary, file, backup);
                }
                else File.Move(temporary, file);
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }
    }
}
