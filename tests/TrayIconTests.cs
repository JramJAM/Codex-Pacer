// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Reflection;
using System.Windows.Controls;
using Forms = System.Windows.Forms;

namespace Pacer
{
    internal static class TrayIconTests
    {
        static readonly int[] Sizes = { 16, 20, 24, 32 };
        static readonly string[] Samples = {
            "10.2", "+3.0", "\u221212.4", "0.0", "+<0.1", "\u2212<0.1", "+100.0", "?"
        };

        internal static void Run()
        {
            CheckReplacements();
            foreach (int size in Sizes)
            {
                CheckIcons(size, Color.Black, Color.White);
                CheckIcons(size, Color.White, Color.Black);
                CheckIcons(size, Color.Black, Color.Yellow);
            }
            string output = Environment.GetEnvironmentVariable("PACER_TEST_IMAGES");
            if (!string.IsNullOrEmpty(output)) Preview(Path.Combine(output, "tray-preview.png"));
            Console.WriteLine("Tray icon sizes, contrast, signs, tenths and missing readings passed.");
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern int GetGuiResources(IntPtr process, int flags);

        static void CheckReplacements()
        {
            using (var process = System.Diagnostics.Process.GetCurrentProcess())
            using (var tray = new Forms.NotifyIcon())
            {
                var icon = new PointsIcon(tray);
                try
                {
                    // Warm up GDI and the managed icon wrapper before counting handles.
                    icon.ShowClock();
                    foreach (var size in Sizes) icon.Update("?", size, Color.Black, Color.White);
                    int gdi = GetGuiResources(process.Handle, 0), user = GetGuiResources(process.Handle, 1);
                    for (int i = 0; i < 512; ++i)
                    {
                        int pixels = Sizes[i % Sizes.Length];
                        if (i % 4 == 0) icon.ShowClock();
                        icon.Update(Samples[i % Samples.Length], pixels, Color.Black, Color.White);
                        if (tray.Icon.Width != pixels || tray.Icon.Height != pixels)
                            throw new Exception("Unexpected native icon scale.");
                    }
                    int dg = GetGuiResources(process.Handle, 0) - gdi, du = GetGuiResources(process.Handle, 1) - user;
                    Console.WriteLine("512 numeric and 128 clock replacements: GDI change {0}, USER change {1}.", dg, du);
                    if (dg > 4 || du > 4) throw new Exception("Tray icon handle growth.");
                }
                finally { if (tray.Icon != null) tray.Icon.Dispose(); }
            }
        }

        internal static Icon CheckTray(Controller pacer, string label, string hint)
        {
            var field = typeof(Controller).GetField("tray", BindingFlags.Instance | BindingFlags.NonPublic);
            var tray = (Forms.NotifyIcon)field.GetValue(pacer);
            string[] lines = tray.Text.Split('\n');
            if (!tray.Visible || !tray.Text.Contains(hint) || lines.Length != 4 || lines[0] != Program.Title ||
                !lines[1].StartsWith("Daily Allowance") || !lines[2].StartsWith("Weekly Pace") ||
                lines[3].Length == 0 || (label != "?" && !tray.Text.Contains(label)) || tray.Text.Length > 127)
                throw new Exception("Missing or incorrect tray status for " + hint);
            int size = PointsIcon.TraySize();
            string digits = label.Replace(System.Globalization.CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator, ".");
            using (var actual = tray.Icon.ToBitmap())
            using (var expected = PointsIcon.Render(digits, size, TrayMenu.Token(pacer.Window, "Card"),
                TrayMenu.Token(pacer.Window, "Ink")))
            {
                if (actual.Size != expected.Size) throw new Exception("Native tray icon size mismatch");
                for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    if (actual.GetPixel(x, y).ToArgb() != expected.GetPixel(x, y).ToArgb())
                        throw new Exception("Native tray pixels differ from " + label + " at " + x + "," + y);
            }
            return tray.Icon;
        }

        internal static void HiddenPace(Controller pacer, Budget budget)
        {
            var window = pacer.Window;
            window.Hide();
            var now = DateTimeOffset.Now;
            var reset = now.AddHours(84).AddSeconds(2);
            budget.Update(new Reading(50, reset), now);
            ((RadioButton)window.FindName("WeeklyMode")).IsChecked = true;
            CheckTray(pacer, "\u2212<0.1", "Weekly Pace");
            // Advance one display interval without reading or waiting a real minute.
            var left = (TextBlock)window.FindName("Left");
            pacer.DrawAt(now.AddMinutes(1));
            CheckTray(pacer, "+<0.1", "Should last until reset");
            pacer.DrawAt(now.AddSeconds(2));
            CheckTray(pacer, 0m.ToString("0.0"), "Pause");
            pacer.DrawAt(now.AddSeconds(10));
            CheckTray(pacer, "+<0.1", "Ahead");
            pacer.DrawAt(now.AddMinutes(3));
            CheckTray(pacer, "?", "No current reading");
            pacer.DrawAt(reset);
            CheckTray(pacer, "?", "Weekly Pace");
            ((RadioButton)window.FindName("DailyMode")).IsChecked = true;
            pacer.DrawAt(now);
            CheckTray(pacer, left.Text, "<1m before reset");
            pacer.DrawAt(now.AddMinutes(1));
            CheckTray(pacer, left.Text, "Should last until reset");
            pacer.DrawAt(budget.Last.NextDay);
            CheckTray(pacer, "?", "No current reading");
            if (window.IsVisible) throw new Exception("Updating tray icon reopened dashboard.");
            Console.WriteLine("Hidden mode, timed recovery, zero crossing and stale tray updates passed.");
        }

        static void CheckIcons(int size, Color paper, Color ink)
        {
            var images = new HashSet<string>();
            var labels = new List<string>(Samples) {
                "0", "<0.1", "0.1", "10.1", "10.3", "+0.1", "\u22120.1", "\u22123.0",
                "+12.4", "\u221212.5", "+99.9", "\u221299.9", "\u2212100.0",
                "1", "2", "3", "4", "5", "6", "7", "8", "9", "100", "99.9"
            };
            foreach (string label in labels)
            using (var icon = PointsIcon.Render(label, size, paper, ink))
            {
                if (icon.Width != size || icon.Height != size) throw new Exception("Incorrect tray icon size.");
                // Compare visible glyphs, ignoring background and transparent corner pixels.
                var mask = new char[size * size];
                int strokes = 0, backing = 0;
                for (int y = 0; y < size; ++y)
                for (int x = 0; x < size; ++x)
                {
                    int pixel = icon.GetPixel(x, y).ToArgb();
                    if (pixel == paper.ToArgb()) ++backing;
                    if (pixel != ink.ToArgb()) continue;
                    mask[y * size + x] = '#';
                    ++strokes;
                }
                if (strokes < 5 || backing < size || !images.Add(new string(mask)))
                    throw new Exception("Missing contrast or duplicate tray glyph at " + size + " px for " + label);
            }
        }

        static void Preview(string file)
        {
            const int rowHeight = 80, top = 156;
            using (var sheet = new Bitmap(800, top + Samples.Length * rowHeight + 28))
            using (var g = Graphics.FromImage(sheet))
            using (var title = new Font("Segoe UI", 28, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var key = new Font("Segoe UI", 15, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var body = new Font("Segoe UI", 16, GraphicsUnit.Pixel))
            using (var value = new Font("Segoe UI", 20, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var dark = new SolidBrush(Color.FromArgb(30, 39, 51)))
            using (var accent = new SolidBrush(Color.FromArgb(0, 106, 111)))
            using (var pale = new SolidBrush(Color.FromArgb(238, 243, 247)))
            using (var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                g.Clear(Color.White);
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.DrawString("JAM CODEX PACER", key, accent, 28, 18);
                g.DrawString("Tray icon preview", title, dark, 26, 40);
                g.DrawString("Rendered icons with fictional readings. View at 100% for actual pixel sizes.", body, dark, 28, 83);
                g.DrawString("Mode", key, accent, 28, 124);
                g.DrawString("Points", key, accent, 222, 134, center);
                for (int i = 0; i < Sizes.Length; ++i)
                    g.DrawString(Sizes[i] + " px", key, accent, 336 + 92 * i, 134, center);
                g.DrawString("16 px at 4\u00d7", key, accent, 716, 134, center);
                g.FillRectangle(dark, 474, top, 184, Samples.Length * rowHeight);
                g.FillRectangle(pale, 290, top, 184, Samples.Length * rowHeight);
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                for (int row = 0; row < Samples.Length; ++row)
                {
                    string label = Samples[row];
                    int y = top + rowHeight * row + rowHeight / 2;
                    string mode = row == 0 ? "Daily Allowance" : label == "?" ? "Unavailable" : "Weekly Pace";
                    g.DrawString(mode, body, dark, 28, y - 12);
                    g.DrawString(label, value, dark, 222, y, center);
                    for (int i = 0; i < Sizes.Length; ++i)
                    {
                        int size = Sizes[i];
                        bool reverse = i >= 2;
                        using (var icon = PointsIcon.Render(label, size, reverse ? Color.White : Color.Black,
                            reverse ? Color.Black : Color.White))
                        {
                            g.DrawImageUnscaled(icon, 336 + 92 * i - size / 2, y - size / 2);
                            if (size == 16)
                                g.DrawImage(icon, new Rectangle(684, y - 32, 64, 64), 0, 0, size, size, GraphicsUnit.Pixel);
                        }
                    }
                }
                sheet.Save(file, ImageFormat.Png);
            }
        }
    }
}
