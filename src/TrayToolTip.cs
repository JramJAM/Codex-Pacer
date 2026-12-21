// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System;
using System.Reflection;
using System.Windows.Forms;

namespace Pacer
{
    internal static class TrayToolTip
    {
        // Framework 4.8 limits the Text setter to 63 characters even though
        // NotifyIcon marshals a 128-character Unicode buffer. Update its backing
        // text so icon replacements and Explorer restarts resend the same tip.
        const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic;
        static readonly FieldInfo Text = typeof(NotifyIcon).GetField("text", Instance);
        static readonly MethodInfo Update = typeof(NotifyIcon).GetMethod("UpdateIcon", Instance,
            null, new[] { typeof(bool) }, null);
        const string Prefix = Program.Title + "\n";

        internal static void Set(NotifyIcon tray, TrayHint hint)
        {
            string tip = Prefix + hint.Fit(127 - Prefix.Length);
            if (tray.Text == tip) return;
            if (tip.Length <= 63)
            {
                tray.Text = tip;
                return;
            }
            if (Text != null && Text.FieldType == typeof(string) && Update != null && tip.Length <= 127)
            {
                try
                {
                    Text.SetValue(tray, tip);
                    if (tray.Visible) Update.Invoke(tray, new object[] { true });
                    return;
                }
                catch (MemberAccessException) { }
                catch (System.Security.SecurityException) { }
            }
            // Preserve all four lines if private Framework members are unavailable.
            tray.Text = Prefix + hint.Fit(63 - Prefix.Length);
        }
    }
}
