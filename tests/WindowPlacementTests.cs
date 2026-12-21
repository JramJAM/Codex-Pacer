// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System;
using System.Windows;
using Rectangle = System.Drawing.Rectangle;

namespace Pacer
{
    internal static class WindowPlacementTests
    {
        static void Check(bool ok, string step)
        {
            if (!ok) throw new Exception("Window placement failed at " + step);
        }

        internal static void Run()
        {
            var work = new Rectangle(-1920, -90, 1920, 1040);
            var minimum = new Size(340, 305);
            var normal = new Rectangle(-1420, 80, 560, 580);
            Check(WindowPlacement.Fit(normal, work, 1, minimum, false) == normal,
                "unchanged position on secondary monitor");
            Check(WindowPlacement.Fit(normal, work, 1.5, minimum, false) ==
                new Rectangle(-1420, 80, 840, 870), "scaled window with negative origin");
            var small = new Rectangle(0, 40, 1366, 728);
            Check(WindowPlacement.Fit(normal, small, 1, minimum, true) ==
                new Rectangle(403, 114, 560, 580), "disconnected monitor and top taskbar");
            Check(WindowPlacement.Fit(new Rectangle(900, 400, 480, 780), small, 1, minimum, false) ==
                new Rectangle(886, 40, 480, 728), "short work area");
            Check(WindowPlacement.Fit(new Rectangle(-20, -30, 1, 1), small, 2, minimum, false) ==
                new Rectangle(0, 40, 680, 610), "minimum size and scale");
            Check(WindowPlacement.Fit(new Rectangle(0, 0, 3000, 2000), small, 1.25, minimum, true) ==
                small, "oversized window");

            bool maximized;
            foreach (bool state in new[] { true, false })
                Check(WindowPlacement.Decode(WindowPlacement.Encode(normal, state), out maximized) == normal &&
                    maximized == state, "normal bounds and maximized state round trip");
            foreach (string invalid in new[] {
                "", "1|10|20|40|50", "1|0|0|0|305|0", "1|1|1|1|-1|0", "1|x|0|640|480|0",
                "1|0|0|640|480|2", "1|2147483647|0|640|480|1", "2|0|0|640|480|1" })
            {
                try { WindowPlacement.Decode(invalid, out maximized); }
                catch (FormatException) { continue; }
                throw new Exception("Accepted invalid window settings.");
            }
            Console.WriteLine("Window placement and display geometry checks passed.");
        }
    }
}
