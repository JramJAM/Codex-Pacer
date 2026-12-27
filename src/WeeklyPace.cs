// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System;

namespace Pacer
{
    internal sealed class WeeklyPace
    {
        internal decimal Target { get; private set; }
        internal decimal Points { get; private set; }
        internal bool Warning { get { return Points <= 0m; } }
        internal TimeSpan UntilEven { get; private set; }
        internal DateTimeOffset? RunOut { get; private set; }
        internal bool JustStarted { get; private set; }
        internal bool CanRecover { get; private set; }

        internal WeeklyPace(Plan plan, DateTimeOffset now)
        {
            if (plan == null) throw new ArgumentNullException("plan");
            if (now < plan.Checked || now >= plan.Reset) throw new ArgumentOutOfRangeException("now");

            // DateTimeOffset subtraction measures real time across clock changes.
            // Plan tolerates slight clock skew, but the reference never exceeds 100%.
            long ticks = (plan.Reset - now).Ticks;
            long windowTicks = plan.WindowLength.Ticks;
            long elapsed = windowTicks - ticks;
            JustStarted = elapsed < TimeSpan.TicksPerMinute;
            Target = Math.Min(100m, 100m * ticks / windowTicks);
            Points = plan.Remaining - Target;
            if (Points < 0m)
            {
                decimal ticksToEven = ticks - plan.Remaining * windowTicks / 100m;
                UntilEven = TimeSpan.FromTicks((long)Math.Ceiling(ticksToEven));
                CanRecover = UntilEven.Ticks < ticks;
            }

            // At exactly zero the projected balance lasts until reset.
            decimal used = 100m - plan.Remaining;
            if (Points < 0m && elapsed > 0 && plan.Remaining > 0 && used > 0)
            {
                long timeLeft = (long)Math.Floor(elapsed * plan.Remaining / used);
                if (timeLeft < ticks) RunOut = now.AddTicks(timeLeft);
            }
        }

        internal DateTime LocalRunOut(DateTimeOffset reset)
        {
            // Round the instant before converting across any daylight-saving change.
            // Never round an early depletion up to the reset itself.
            var estimate = RunOut.Value;
            long remainder = estimate.UtcTicks % TimeSpan.TicksPerMinute;
            var nearest = estimate.AddTicks((remainder >= TimeSpan.TicksPerMinute / 2 ?
                TimeSpan.TicksPerMinute : 0) - remainder);
            return (nearest < reset ? nearest : estimate).LocalDateTime;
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
