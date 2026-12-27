// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System;

namespace Pacer
{
    internal static class RefreshPolicy
    {
        // Only a new reading can move pace down through zero. Never alert on a
        // redraw, a mode switch, a new week or repeated readings below zero.
        internal static string Alert(Plan previous, Plan plan, bool weekly)
        {
            if (previous == null || plan.Reset != previous.Reset || plan.ReportedReset != previous.ReportedReset ||
                plan.Checked < previous.Checked)
                return null;
            if (weekly)
            {
                // Count recovery between fresh reads, but don't assume unused
                // time during an outage. Both observations share the same reset.
                bool fresh = plan.Checked - previous.Checked < PacingDisplay.MaxAge;
                var before = new WeeklyPace(previous, fresh ? plan.Checked : previous.Checked);
                if (!before.Warning && new WeeklyPace(plan, plan.Checked).Warning)
                    return plan.Remaining == 0 ? "Weekly limit reached. Wait for the weekly reset." :
                        "Weekly Pace is at or below zero. Pause to get back above zero.";
            }
            else if (plan.Left == 0 && previous.Left > 0 && plan.Checked < previous.NextDay)
                return "You’ve reached today’s stop point.";
            return null;
        }

        internal static DateTimeOffset Next(Plan last, DateTimeOffset now, bool failed)
        {
            var due = now.AddMinutes(failed ? 2 : 1);
            if (last == null) return due;
            var boundary = last.NextDay > now ? last.NextDay : last.Reset;
            if (last.ReportedReset > now && last.ReportedReset < boundary) boundary = last.ReportedReset;
            return boundary > now && boundary < due ? boundary : due;
        }
    }
}
