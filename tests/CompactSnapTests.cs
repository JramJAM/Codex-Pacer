// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Rectangle = System.Drawing.Rectangle;
using Screen = System.Windows.Forms.Screen;
using Size = System.Drawing.Size;

namespace Pacer
{
    internal static class CompactSnapTests
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Bounds { internal int Left, Top, Right, Bottom; }

        [DllImport("user32.dll")]
        static extern bool GetWindowRect(IntPtr hwnd, out Bounds bounds);

        static Rectangle Pixels(Window window)
        {
            Bounds bounds;
            if (!GetWindowRect(new WindowInteropHelper(window).Handle, out bounds))
                throw new Exception("Cannot measure the compact window.");
            return Rectangle.FromLTRB(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom);
        }

        static void Check(bool ok, string step)
        {
            if (!ok) throw new Exception("Compact snap failed at " + step);
        }

        internal static void Run()
        {
            var work = new Rectangle(-1870, -980, 1830, 940);
            var size = new Size(300, 134);
            Check(WindowPlacement.CornerBounds(work, CompactCorner.TopLeft, size, 1.5) ==
                new Rectangle(-1870, -980, 450, 201), "top left");
            Check(WindowPlacement.CornerBounds(work, CompactCorner.TopRight, size, 1.5) ==
                new Rectangle(-490, -980, 450, 201), "top right");
            Check(WindowPlacement.CornerBounds(work, CompactCorner.BottomLeft, size, 1.5) ==
                new Rectangle(-1870, -241, 450, 201), "bottom left");
            Check(WindowPlacement.CornerBounds(work, CompactCorner.BottomRight, size, 1.5) ==
                new Rectangle(-490, -241, 450, 201), "bottom right");
            var small = new Rectangle(20, 48, 280, 170);
            Check(WindowPlacement.CornerBounds(small, CompactCorner.BottomRight, size, 2) == small,
                "oversized card fits the work area");
            Check(WindowPlacement.CornerBounds(new Rectangle(0, 40, 1600, 860), CompactCorner.BottomRight,
                new Size(375, 168), 1.25) == new Rectangle(1131, 690, 469, 210), "larger text and fractional DPI");
            Check(WidgetDisplays.Label(1, null) == "Monitor 1" && WidgetDisplays.Label(2, " ") == "Monitor 2" &&
                WidgetDisplays.Label(1, "Panel") == "Monitor 1 \u2014 Panel" &&
                WidgetDisplays.Label(1, "Panel") != WidgetDisplays.Label(2, "Panel"), "fallback and duplicate names");
            CheckNativePlacement();
            Console.WriteLine("Compact corner, work area and saved position checks passed.");
        }

        // Real HWNDs remain hidden throughout. Exercise every available monitor
        // and verify that saving before Loaded also works on tray-only startup.
        static void CheckNativePlacement()
        {
            var directory = Path.Combine(Path.GetTempPath(), "Pacer snap " + Guid.NewGuid().ToString("N"));
            var main = new Window { Width = 400, Height = 360, ShowInTaskbar = false };
            var card = new Window { ShowInTaskbar = false };
            try
            {
                var primary = new WindowPlacement(main, directory);
                var placement = new WindowPlacement(card, primary, 1.25);
                var file = Path.Combine(directory, "widget.txt");
                var work = Screen.PrimaryScreen.WorkingArea;
                bool compact;
                primary.Snap(work, CompactCorner.TopLeft);
                Check(!File.Exists(file), "dashboard ignores snap");
                foreach (var screen in Screen.AllScreens)
                {
                    var area = screen.WorkingArea;
                    placement.PositionWidget(null, screen.DeviceName);
                    var middle = Pixels(card);
                    Check(Math.Abs(middle.Left * 2 + middle.Width - area.Left - area.Right) <= 1 &&
                        Math.Abs(middle.Top * 2 + middle.Height - area.Top - area.Bottom) <= 1, "center on selected monitor");
                    placement.PositionWidget(CompactCorner.BottomRight, null);
                    var actual = Pixels(card);
                    var saved = WindowPlacement.Decode(File.ReadAllText(file), out compact);
                    Check(area.Contains(actual) && actual.Right == area.Right && actual.Bottom == area.Bottom,
                        "native bottom right within work area");
                    Check(!compact && actual.Location == saved.Location, "independent card position and startup");
                }
                placement.Center(work);
                var centered = Pixels(card);
                Check(Math.Abs(centered.Left * 2 + centered.Width - work.Left - work.Right) <= 1 &&
                    Math.Abs(centered.Top * 2 + centered.Height - work.Top - work.Bottom) <= 1 &&
                    WindowPlacement.Decode(File.ReadAllText(file), out compact).Location == centered.Location &&
                    !compact, "save recovered position without changing startup mode");
                new WindowInteropHelper(main).EnsureHandle();
                var before = Pixels(main);
                primary.SetCompact(true, 1.25);
                Check(Pixels(main).Location == Pixels(card).Location, "reuse independent card position");
                primary.Snap(work, CompactCorner.TopLeft);
                Check(WindowPlacement.Decode(File.ReadAllText(file), out compact).Location == work.Location &&
                    compact && Pixels(main).Location == work.Location, "ordinary compact position and startup");
                primary.PositionWidget(null, Screen.AllScreens.Length == 1 ? "removed screen" : Screen.PrimaryScreen.DeviceName);
                Check(Pixels(main) == centered, "center ordinary compact again after snapping");
                primary.SetCompact(false, 1.25);
                Check(Pixels(main).Location == before.Location && !File.Exists(Path.Combine(directory, "window.txt")),
                    "dashboard position remains separate");
                Check(!main.IsVisible && !card.IsVisible, "placement never shows a window");
            }
            finally
            {
                card.Close();
                main.Close();
                if (Directory.Exists(directory)) Directory.Delete(directory, true);
            }
        }
    }
}
