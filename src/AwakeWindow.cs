using System;
using System.Collections.Generic;

namespace Pacer
{
    // Store the gaps between nights as half-open intervals of real UTC ticks.
    internal sealed class AwakeWindow
    {
        struct Span
        {
            internal long Start, End;
        }

        readonly List<Span> awake = new List<Span>();
        readonly TimeZoneInfo zone;
        readonly long start, end;
        internal long TotalTicks { get; private set; }

        internal AwakeWindow(DateTimeOffset reset, TimeSpan bedtime, TimeSpan duration, TimeZoneInfo zone)
        {
            if (zone == null) throw new ArgumentNullException("zone");
            if (bedtime < TimeSpan.Zero || bedtime >= TimeSpan.FromDays(1))
                throw new ArgumentOutOfRangeException("bedtime");
            if (duration < TimeSpan.FromMinutes(1) || duration >= TimeSpan.FromDays(1))
                throw new ArgumentOutOfRangeException("duration");
            this.zone = zone;
            end = reset.UtcTicks;
            start = end - 168 * TimeSpan.TicksPerHour;

            // Include nights starting before the window, even on a short DST day.
            DateTime first = TimeZoneInfo.ConvertTime(reset.AddHours(-168), zone).Date.AddDays(-2);
            DateTime last = TimeZoneInfo.ConvertTime(reset, zone).Date;
            long cursor = start;
            for (DateTime date = first; date <= last && cursor < end; date = date.AddDays(1))
            {
                long night = Bedtime(date + bedtime);
                if (night >= end) break;
                if (night > cursor) AddAwake(cursor, night);
                // Actual hours of sleep, even if the clock changes overnight.
                // Overlapping nights must never subtract the same time twice.
                cursor = Math.Max(cursor, night + duration.Ticks);
            }
            if (cursor < end) AddAwake(cursor, end);
        }

        long Bedtime(DateTime local)
        {
            // Skip to the next valid minute. The larger offset is the first
            // occurrence of a local bedtime that occurs twice in the fall.
            while (zone.IsInvalidTime(local)) local = local.AddMinutes(1);
            if (!zone.IsAmbiguousTime(local)) return TimeZoneInfo.ConvertTimeToUtc(local, zone).Ticks;
            var offsets = zone.GetAmbiguousTimeOffsets(local);
            return local.Ticks - Math.Max(offsets[0].Ticks, offsets[1].Ticks);
        }

        void AddAwake(long from, long to)
        {
            awake.Add(new Span { Start = from, End = to });
            TotalTicks += to - from;
        }

        internal bool IsSleeping(DateTimeOffset now)
        {
            long ticks = now.UtcTicks;
            if (ticks < start || ticks >= end) return false;
            foreach (var span in awake)
                if (ticks >= span.Start && ticks < span.End) return false;
            return true;
        }

        internal long RemainingTicks(DateTimeOffset now)
        {
            long remaining = 0;
            foreach (var span in awake)
                if (span.End > now.UtcTicks) remaining += span.End - Math.Max(span.Start, now.UtcTicks);
            return remaining;
        }

        internal DateTimeOffset? Advance(DateTimeOffset now, long awakeTicks)
        {
            if (awakeTicks < 0) throw new ArgumentOutOfRangeException("awakeTicks");
            if (awakeTicks == 0) return now;
            foreach (var span in awake)
            {
                long from = Math.Max(span.Start, now.UtcTicks);
                if (from >= span.End) continue;
                if (awakeTicks <= span.End - from)
                    return TimeZoneInfo.ConvertTime(new DateTimeOffset(from + awakeTicks, TimeSpan.Zero), zone);
                awakeTicks -= span.End - from;
            }
            return null;
        }
    }
}
