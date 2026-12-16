using System;

namespace Pacer
{
    internal sealed class WeeklyPace
    {
        const long WeekTicks = 168 * TimeSpan.TicksPerHour;

        internal decimal Target { get; private set; }
        internal decimal Points { get; private set; }
        internal bool Warning { get { return Points <= 0m; } }
        internal TimeSpan UntilEven { get; private set; }
        internal DateTimeOffset? RunOut { get; private set; }
        internal bool JustStarted { get; private set; }
        internal bool Adjusted { get; private set; }
        internal bool Sleeping { get; private set; }
        internal bool NoAwakeTimeLeft { get; private set; }
        internal TimeSpan AwakeBreak { get; private set; }
        internal bool CanRecover { get; private set; }

        internal static AwakeWindow Schedule(Plan plan, SleepChoice sleep)
        {
            return sleep == null || !sleep.Enabled ? null :
                new AwakeWindow(plan.Reset, sleep.Bedtime, sleep.Duration, TimeZoneInfo.Local);
        }

        internal WeeklyPace(Plan plan, DateTimeOffset now, AwakeWindow schedule = null)
        {
            if (plan == null) throw new ArgumentNullException("plan");
            if (now < plan.Checked || now >= plan.Reset) throw new ArgumentOutOfRangeException("now");

            // DateTimeOffset subtraction measures real time across clock changes.
            // Plan tolerates slight clock skew, but the reference never exceeds 100%.
            Adjusted = schedule != null;
            Sleeping = Adjusted && schedule.IsSleeping(now);
            long total = Adjusted ? schedule.TotalTicks : WeekTicks;
            long ticks = Adjusted ? schedule.RemainingTicks(now) : (plan.Reset - now).Ticks;
            long elapsed = total - ticks;
            NoAwakeTimeLeft = ticks == 0;
            JustStarted = elapsed < TimeSpan.TicksPerMinute;
            Target = total == 0 ? 0 : Math.Min(100m, 100m * ticks / total);
            Points = plan.Remaining - Target;
            if (Points < 0m)
            {
                decimal ticksToEven = ticks - plan.Remaining * total / 100m;
                AwakeBreak = TimeSpan.FromTicks((long)Math.Ceiling(ticksToEven));
                var even = Adjusted ? schedule.Advance(now, AwakeBreak.Ticks) : now.Add(AwakeBreak);
                CanRecover = plan.Remaining > 0 && even.HasValue && even.Value < plan.Reset;
                if (even.HasValue) UntilEven = even.Value - now;
            }

            // At exactly zero the last awake interval can end before reset.
            // During sleep the same awake-time projection stays fixed.
            decimal used = 100m - plan.Remaining;
            if (Warning && elapsed > 0 && plan.Remaining > 0 && used > 0)
            {
                long timeLeft = Points == 0m ? ticks : (long)Math.Floor(elapsed * plan.Remaining / used);
                RunOut = Adjusted ? schedule.Advance(now, Math.Max(1L, timeLeft)) : now.AddTicks(timeLeft);
                if (RunOut >= plan.Reset) RunOut = null;
            }
        }

        internal string Signed
        {
            get
            {
                string sign = Points < 0m ? "\u2212" : Points > 0m ? "+" : "";
                decimal magnitude = Math.Abs(Points);
                // Only exact equality should look like zero at the warning boundary.
                return sign + (magnitude > 0m && magnitude < .05m
                    ? "<" + .1m.ToString("0.0") : magnitude.ToString("0.0"));
            }
        }
    }
}
