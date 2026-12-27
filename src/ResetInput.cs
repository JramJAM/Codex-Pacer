// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Pacer
{
    // Both reset fields accept either component or a date followed by a time.
    // A missing component means "leave the current selection alone".
    internal sealed class ResetInput
    {
        static readonly CultureInfo English = CultureInfo.InvariantCulture;
        static readonly string[] Dates = {
            "yyyy-M-d", "yyyy/M/d", "MMM d yyyy", "MMMM d yyyy", "MMM d, yyyy", "MMMM d, yyyy",
            "d MMM yyyy", "d MMMM yyyy", "d-MMM-yyyy"
        };
        static readonly string[] ShortDates = { "MMM d", "MMMM d", "d MMM", "d MMMM" };
        const string Clock = @"([0-9]{1,2})(?::?([0-9]{2}))? *(am|pm)?";
        internal DateTime? Day { get; private set; }
        internal int? Minutes { get; private set; }
        internal string Error { get; private set; }

        internal ResetInput(string text, DateTime today, bool dateField = false)
        {
            today = today.Date;
            if (text == null || text.Length > 100) { Error = Invalid; return; }
            text = Regex.Replace(text.Trim().ToLowerInvariant(), @"\s+", " ");
            // A year left unfinished in the date box must not silently set 20:27.
            if (dateField && Regex.IsMatch(text, @"^(19|2[0-3])[0-9]{2}$"))
            {
                Error = "Finish the date or use a colon for the time, such as 20:27.";
                return;
            }
            var clock = Regex.Match(text, "^" + Clock + "$");
            if (clock.Success)
            {
                ReadClock(clock);
                return;
            }
            // Require a time marker after a date so a year or an unfinished
            // numeric date cannot be silently interpreted as a clock reading.
            var suffix = Regex.Match(text, @" (?:at )?" + Clock + "$");
            if (suffix.Success && (suffix.Value.Contains(":") || suffix.Groups[3].Success ||
                suffix.Value.StartsWith(" at ", StringComparison.Ordinal)))
            {
                ReadClock(suffix);
                if (Error != null) return;
                text = text.Substring(0, suffix.Index);
            }
            Day = ReadDay(text, today);
            if (!Day.HasValue && Error == null) Error = Invalid;
            if (Day < today) Error = "Choose today or a later date.";
        }

        const string Invalid = "Try YYYY-MM-DD, tomorrow, next Friday, 4pm or 09:15.";

        internal static int? ParseTime(string text)
        {
            if (text == null || text.Length > 100) return null;
            var match = Regex.Match(text.Trim().ToLowerInvariant(), "^" + Clock + "$");
            return match.Success ? ClockMinutes(match) : null;
        }

        void ReadClock(Match match)
        {
            Minutes = ClockMinutes(match);
            if (!Minutes.HasValue) Error = "Enter a valid time, such as 9:15am or 21:15.";
        }

        static int? ClockMinutes(Match match)
        {
            int hour = int.Parse(match.Groups[1].Value, English);
            int minute = match.Groups[2].Success ? int.Parse(match.Groups[2].Value, English) : 0;
            string period = match.Groups[3].Value;
            if (minute > 59 || (period == "" ? hour > 23 : hour < 1 || hour > 12))
                return null;
            if (period != "") hour = hour % 12 + (period == "pm" ? 12 : 0);
            return hour * 60 + minute;
        }

        DateTime? ReadDay(string text, DateTime today)
        {
            if (text == "today") return today;
            if (text == "tomorrow") return today.AddDays(1);
            if (text.StartsWith("next ", StringComparison.Ordinal))
            {
                string name = text.Substring(5);
                for (int i = 1; i <= 7; i++)
                {
                    var day = today.AddDays(i);
                    if (day.ToString("dddd", English).ToLowerInvariant() == name ||
                        day.ToString("ddd", English).ToLowerInvariant() == name) return day;
                }
                return null;
            }
            DateTime value;
            if (DateTime.TryParseExact(text, Dates, English, DateTimeStyles.None, out value)) return value;
            // Supply the year explicitly so a missing year never jumps forward.
            foreach (var pattern in ShortDates)
                if (DateTime.TryParseExact(text + " " + today.Year.ToString("0000", English),
                    pattern + " yyyy", English, DateTimeStyles.None, out value)) return value;

            DateTime monthFirst, dayFirst;
            bool md = DateTime.TryParseExact(text, "M/d/yyyy", English, DateTimeStyles.None, out monthFirst);
            bool dm = DateTime.TryParseExact(text, "d/M/yyyy", English, DateTimeStyles.None, out dayFirst);
            if (md && dm && monthFirst != dayFirst)
            {
                Error = "That date could mean two different days. Use YYYY-MM-DD or spell out the month.";
                return null;
            }
            if (md) return monthFirst;
            if (dm) return dayFirst;
            return null;
        }
    }
}
