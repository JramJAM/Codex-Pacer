// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System;
using System.Drawing;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Pacer
{
    internal sealed class PointsIcon
    {
        readonly NotifyIcon tray;
        string label;
        int size;
        Color paper, ink;

        internal PointsIcon(NotifyIcon tray) { this.tray = tray; }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr FindWindow(string className, string windowName);
        [DllImport("user32.dll")]
        static extern uint GetDpiForWindow(IntPtr window);
        [DllImport("user32.dll")]
        static extern int GetSystemMetricsForDpi(int index, uint dpi);
        [DllImport("user32.dll")]
        static extern bool DestroyIcon(IntPtr handle);

        internal static int TraySize()
        {
            // The notification area can be on a different monitor from the dashboard.
            uint dpi = GetDpiForWindow(FindWindow("Shell_TrayWnd", null));
            const int smallIconWidth = 49;
            return Math.Max(16, GetSystemMetricsForDpi(smallIconWidth, dpi == 0 ? 96 : dpi));
        }

        void Replace(Icon next)
        {
            var old = tray.Icon;
            tray.Icon = next;
            if (old != null) old.Dispose();
        }

        internal void ShowClock()
        {
            if (label == null && tray.Icon != null) return;
            Replace(Icon.ExtractAssociatedIcon(System.Reflection.Assembly.GetExecutingAssembly().Location));
            // A return to the same number must still replace the clock.
            label = null;
        }

        internal void Update(string text, int pixels, Color background, Color foreground)
        {
            text = (text ?? "?").Replace(CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator, ".");
            if (label == text && size == pixels && paper == background && ink == foreground) return;
            using (var image = Render(text, pixels, background, foreground))
            {
                // GetHicon transfers ownership, FromHandle only borrows it. Keep an
                // independent managed copy until the next replacement or shutdown.
                var handle = image.GetHicon();
                Icon next;
                try
                {
                    using (var borrowed = Icon.FromHandle(handle)) next = (Icon)borrowed.Clone();
                }
                finally { DestroyIcon(handle); }
                Replace(next);
            }
            label = text;
            size = pixels;
            paper = background;
            ink = foreground;
        }

        // Snap every stroke to whole pixels. At 16 px four glyphs fit in
        // fifteen columns, with the decimal tucked just below the baseline.
        internal static Bitmap Render(string text, int pixels, Color background, Color foreground)
        {
            // Only the extrema need five glyphs. Keep their sign and all
            // significant digits even on the smallest taskbar.
            if (pixels < 21 && text.EndsWith("100.0", StringComparison.Ordinal))
                text = text.Substring(0, text.Length - 2);
            int count = text.Replace(".", "").Length;
            int gap = Math.Max(1, pixels / 15);
            bool fraction = text.Contains(".");
            int dot = pixels / 8;
            bool inline = fraction && (pixels - 2 - gap * count - dot) >= count * 5;
            int reserved = inline ? gap + dot : 0;
            int width = Math.Min(pixels / 2, (pixels - 2 - gap * (count - 1) - reserved) / count);
            width = Math.Max(3, width);
            int stroke = Math.Max(1, Math.Min((width - 1) / 2, (pixels + 7) / 10));
            int spare = pixels - count * width - (count - 1) * gap;
            int extra = inline ? reserved : fraction ? Math.Min(Math.Max(0, spare - 2), dot + 1) : 0;
            int x = (spare - extra) / 2;
            int tail = fraction && !inline ? dot + 1 : 0;
            int height = Math.Min(pixels - tail - 2 * gap, width * 2 + pixels / 5);
            int y = (pixels - height - tail) / 2;
            var image = new Bitmap(pixels, pixels);
            using (var g = Graphics.FromImage(image))
            using (var brush = new SolidBrush(foreground))
            {
                g.Clear(background);
                foreach (char c in text)
                {
                    if (c == '.')
                    {
                        int top = inline ? y + height - dot : y + height + 1;
                        g.FillRectangle(brush, x - (gap + dot - extra) / 2, top, dot, dot);
                        x += extra;
                        continue;
                    }
                    Glyph(g, brush, c, x, y, width, height, stroke);
                    x += width + gap;
                }
            }
            return image;
        }

        static void Glyph(Graphics g, Brush brush, char c, int x, int y, int w, int h, int t)
        {
            int mid = (h - t) / 2, center = (w - t) / 2;
            Action<int,int,int,int> rect = (dx, dy, width, height) =>
                g.FillRectangle(brush, x + dx, y + dy, width, height);
            if (c == '+' || c == '-' || c == '\u2212')
            {
                rect(0, mid, w, t);
                int arm = Math.Max(2, center);
                if (c == '+') rect(center, mid - arm, t, 2 * arm + t);
                return;
            }
            if (c == '<')
            {
                for (int i = 0; i <= w - t; i++)
                {
                    rect(i, mid - i, t, t);
                    rect(i, mid + i, t, t);
                }
                return;
            }
            if (c == '?')
            {
                rect(0, 0, w, t);
                rect(0, 0, t, t * 2);
                rect(w - t, 0, t, mid);
                rect(center, mid, w - center, t);
                rect(center, mid, t, mid - t);
                rect(center, h - t, t, t);
                return;
            }
            if (c == '1')
            {
                rect(center, 0, t, h);
                rect(0, t, center, t);
                rect(0, h - t, w, t);
                return;
            }
            // Horizontal strokes, then the upper and lower pairs of verticals.
            if ("02356789".IndexOf(c) >= 0) rect(0, 0, w, t);
            if ("2345689".IndexOf(c) >= 0) rect(0, mid, w, t);
            if ("0235689".IndexOf(c) >= 0) rect(0, h - t, w, t);
            if ("045689".IndexOf(c) >= 0) rect(0, 0, t, mid + t);
            if ("0234789".IndexOf(c) >= 0) rect(w - t, 0, t, mid + t);
            if ("0268".IndexOf(c) >= 0) rect(0, mid, t, h - mid);
            if ("03456789".IndexOf(c) >= 0) rect(w - t, mid, t, h - mid);
        }
    }
}
