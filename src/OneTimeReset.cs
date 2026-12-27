// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System;
using System.Globalization;
using System.IO;

namespace Pacer
{
    // Keep the regular budget file usable on its own. The temporary opening
    // belongs only to the observation saved alongside it, never a later week.
    internal sealed class OneTimeReset
    {
        internal readonly DateTimeOffset End, Changed;
        internal readonly bool AwaitReading;
        readonly DateTimeOffset observed;
        readonly decimal opening;

        internal OneTimeReset(DateTimeOffset end, DateTimeOffset changed, Plan plan)
        {
            End = end;
            Changed = changed;
            if (plan != null)
            {
                observed = plan.Checked;
                opening = plan.Opening;
                AwaitReading = changed >= plan.NextDay;
            }
        }

        internal decimal Opening(Plan normal)
        {
            return normal.Checked == observed ? opening : normal.Opening;
        }

        internal OneTimeReset(string text)
        {
            var fields = text.Split('|');
            if (fields.Length != 5) throw new FormatException();
            var culture = CultureInfo.InvariantCulture;
            End = DateTimeOffset.ParseExact(fields[0], "o", culture);
            Changed = DateTimeOffset.ParseExact(fields[1], "o", culture);
            observed = DateTimeOffset.ParseExact(fields[2], "o", culture);
            if (!decimal.TryParse(fields[3], NumberStyles.AllowDecimalPoint, culture, out opening) ||
                !bool.TryParse(fields[4], out AwaitReading) || End <= Changed || opening > 100)
                throw new FormatException();
        }

        public override string ToString()
        {
            return string.Format(CultureInfo.InvariantCulture, "{0:o}|{1:o}|{2:o}|{3}|{4}",
                End, Changed, observed, opening, AwaitReading);
        }
    }

    internal sealed class ResetChoice : SavedPreference<OneTimeReset>
    {
        internal OneTimeReset Active { get { return Value; } }
        internal ResetChoice(string directory)
            : base(Path.Combine(directory, "one-time-reset.txt"), null, "one-time reset",
                "Invalid one-time reset. Using the regular schedule.",
                text => text == "off" ? null : new OneTimeReset(text),
                value => value == null ? "off" : value.ToString(), 192) { }

        internal string Edit(string input, DateTimeOffset now, TimeZoneInfo zone, Plan current)
        {
            OneTimeReset next = null;
            if (input != "clear")
            {
                DateTime wall;
                if (!DateTime.TryParseExact(input, "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out wall) || zone.IsInvalidTime(wall))
                    return "Enter a valid local date and time.";
                // Use the later occurrence of a repeated local minute, as for daily cutoffs.
                var end = AllowanceClock.Local(wall, zone);
                if (end.DateTime != wall) return "Choose a local date and time within the supported range.";
                if (end <= now) return "Choose a date and time in the future.";
                next = new OneTimeReset(end, now, current);
            }
            return TrySave(next) ? null : "Could not save the one-time reset. Check folder permissions and retry.";
        }
    }
}
