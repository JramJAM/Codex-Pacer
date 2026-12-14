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

        internal WeeklyPace(Plan plan, DateTimeOffset now)
        {
            if (plan == null) throw new ArgumentNullException("plan");
            if (now < plan.Checked || now >= plan.Reset) throw new ArgumentOutOfRangeException("now");

            // DateTimeOffset subtraction measures real time across clock changes.
            // Plan tolerates slight clock skew, but the reference never exceeds 100%.
            long ticks = (plan.Reset - now).Ticks;
            JustStarted = WeekTicks - ticks < TimeSpan.TicksPerMinute;
            Target = Math.Min(100m, 100m * ticks / WeekTicks);
            Points = plan.Remaining - Target;
            if (Points < 0m)
            {
                decimal ticksToEven = ticks - plan.Remaining * WeekTicks / 100m;
                UntilEven = TimeSpan.FromTicks((long)Math.Ceiling(ticksToEven));

                // At the average rate since the weekly window opened, each used
                // point took elapsed / used ticks. Only forecast within this week.
                long elapsed = WeekTicks - ticks;
                decimal used = 100m - plan.Remaining;
                if (elapsed > 0 && plan.Remaining > 0 && used > 0)
                {
                    decimal timeLeft = elapsed * plan.Remaining / used;
                    RunOut = now.AddTicks((long)Math.Floor(timeLeft));
                }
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
