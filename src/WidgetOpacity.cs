// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Pacer
{
    internal sealed class WidgetOpacity : SavedPreference<int>
    {
        readonly Window window;
        readonly Slider slider;
        readonly DispatcherTimer save = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        bool compact, addedLayer;
        string error;
        internal string Notice { get { return error ?? Warning; } }

        internal WidgetOpacity(Window window, string directory)
            : base(Path.Combine(directory, "opacity.txt"), 100, "compact opacity",
                "Invalid compact opacity. Adjust the slider in Compact Mode to repair it.",
                Parse, value => value.ToString(CultureInfo.InvariantCulture))
        {
            this.window = window;
            slider = (Slider)window.FindName("CompactOpacity");
            slider.Value = Value;
            UpdateTip();
            save.Tick += delegate { Flush(); };
            slider.ValueChanged += delegate {
                if (!compact) return;
                Apply((int)Math.Round(slider.Value));
                save.Stop();
                save.Start();
            };
        }

        static int Parse(string text)
        {
            int value;
            if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value) ||
                value < 50 || value > 100) throw new FormatException();
            return value;
        }

        internal void Flush()
        {
            if (!save.IsEnabled) return;
            save.Stop();
            Set((int)Math.Round(slider.Value));
            UpdateTip();
        }

        internal void SetCompact(bool enabled)
        {
            compact = enabled;
            if (!enabled) Flush();
            Apply(enabled ? (int)Math.Round(slider.Value) : 100);
        }

        void UpdateTip()
        {
            slider.ToolTip = Notice ?? "Compact window opacity " + slider.Value.ToString("0") + "%";
        }

        // WPF element opacity blends with the window background. Use native
        // constant alpha to show the desktop through the entire rounded card.
        const int ExtendedStyle = -20, Layered = 0x80000;
        const uint Alpha = 2;

        [DllImport("user32.dll")]
        static extern int GetWindowLong(IntPtr hwnd, int index);
        [DllImport("user32.dll", SetLastError = true)]
        static extern int SetWindowLong(IntPtr hwnd, int index, int value);
        [DllImport("user32.dll")]
        static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint key, byte alpha, uint flags);

        // WPF normally clears WS_EX_LAYERED on frame changes. Keep just
        // this flag while using constant alpha, including during moves.
        static IntPtr KeepLayer(IntPtr hwnd, int message, IntPtr index, IntPtr styles, ref bool handled)
        {
            const int StyleChanging = 0x007C;
            if (message == StyleChanging && index.ToInt32() == ExtendedStyle)
            {
                // STYLESTRUCT contains two DWORDs: styleOld and styleNew.
                int next = Marshal.ReadInt32(styles, 4);
                Marshal.WriteInt32(styles, 4, next | Layered);
                handled = true;
            }
            return IntPtr.Zero;
        }

        void Apply(int percent)
        {
            var hwnd = new WindowInteropHelper(window).Handle;
            var source = HwndSource.FromHwnd(hwnd);
            int style = GetWindowLong(hwnd, ExtendedStyle);
            if (percent < 100 && !addedLayer && (style & Layered) == 0)
            {
                source.AddHook(KeepLayer);
                addedLayer = true;
                SetWindowLong(hwnd, ExtendedStyle, style | Layered);
            }
            bool ok = (percent == 100 && !addedLayer) ||
                SetLayeredWindowAttributes(hwnd, 0, (byte)Math.Round(255.0 * percent / 100), Alpha);
            if (addedLayer && (percent == 100 || !ok))
            {
                source.RemoveHook(KeepLayer);
                addedLayer = false;
                SetWindowLong(hwnd, ExtendedStyle, GetWindowLong(hwnd, ExtendedStyle) & ~Layered);
            }
            error = ok ? null : "Windows could not change the compact window opacity. Adjust the slider to retry.";
            UpdateTip();
        }
    }
}
