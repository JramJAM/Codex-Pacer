// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Pacer
{
    internal sealed class WidgetOpacity : SavedPreference<int>
    {
        internal event Action Changed;
        readonly Slider slider;
        readonly TextBlock percentage;
        readonly DispatcherTimer save = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        int addedStyles;
        string error;
        internal string Notice { get { return error ?? Warning; } }

        internal WidgetOpacity(Window window, string directory)
            : base(Path.Combine(directory, "opacity.txt"), 100, "compact opacity",
                "Invalid compact opacity. Adjust Mini and Compact opacity in Settings to repair it.",
                Parse, value => value.ToString(CultureInfo.InvariantCulture))
        {
            slider = (Slider)window.FindName("CompactOpacity");
            percentage = (TextBlock)window.FindName("OpacityPercent");
            var item = (MenuItem)window.FindName("OpacitySetting");
            var menu = ((Button)window.FindName("Settings")).ContextMenu;
            // Keep vertical navigation in the menu and horizontal adjustments on the slider.
            item.GotKeyboardFocus += (sender, e) => {
                if (e.OriginalSource == item) slider.Focus();
            };
            slider.PreviewKeyDown += (sender, e) => {
                if (e.Key != Key.Up && e.Key != Key.Down) return;
                var startup = (MenuItem)window.FindName("Startup");
                var previous = startup.IsEnabled ? startup : (MenuItem)window.FindName("WidgetPosition");
                (e.Key == Key.Up ? previous : (MenuItem)window.FindName("WeeklyRingSetting")).Focus();
                e.Handled = true;
            };
            menu.Closed += delegate { Flush(); };
            slider.Value = Value;
            UpdateLabel();
            save.Tick += delegate { Flush(); };
            slider.ValueChanged += delegate {
                UpdateLabel();
                save.Stop();
                save.Start();
                if (Changed != null) Changed();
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
            UpdateLabel();
        }

        internal bool SetCompact(Window window, bool enabled, bool locked)
        {
            if (!enabled) Flush();
            if (enabled) error = null;
            bool ok = Apply(window, enabled ? (int)Math.Round(slider.Value) : 100, locked);
            UpdateLabel();
            return ok;
        }

        void UpdateLabel()
        {
            percentage.Text = slider.Value.ToString("0") + "%";
            slider.ToolTip = Notice ?? "Mini and Compact opacity " + percentage.Text;
        }

        // WPF element opacity blends with the window background. Use native
        // constant alpha to show the desktop through the entire rounded card.
        const int ExtendedStyle = -20, Layered = 0x80000, Transparent = 0x20, NoActivate = 0x08000000;
        const uint Alpha = 2;

        [DllImport("user32.dll")]
        static extern int GetWindowLong(IntPtr hwnd, int index);
        [DllImport("user32.dll", SetLastError = true)]
        static extern int SetWindowLong(IntPtr hwnd, int index, int value);
        [DllImport("user32.dll")]
        static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint key, byte alpha, uint flags);

        // WPF can reset extended styles on frame changes. Maintain only our additions.
        IntPtr KeepStyles(IntPtr hwnd, int message, IntPtr index, IntPtr styles, ref bool handled)
        {
            const int StyleChanging = 0x007C;
            if (message == StyleChanging && index.ToInt32() == ExtendedStyle)
            {
                // STYLESTRUCT contains two DWORDs: styleOld and styleNew.
                int next = Marshal.ReadInt32(styles, 4);
                Marshal.WriteInt32(styles, 4, next | addedStyles);
                handled = true;
            }
            return IntPtr.Zero;
        }

        bool SetStyles(IntPtr hwnd, int required)
        {
            var source = HwndSource.FromHwnd(hwnd);
            int style = GetWindowLong(hwnd, ExtendedStyle);
            int original = style & ~addedStyles;
            int target = original | required;
            if (style == target) return true;
            if (addedStyles == 0) source.AddHook(KeepStyles);
            addedStyles = required & ~original;
            SetWindowLong(hwnd, ExtendedStyle, target);
            // Retain ownership of any flags Windows failed to remove so cleanup can retry.
            int actual = GetWindowLong(hwnd, ExtendedStyle);
            addedStyles = actual & ~original & (Layered | Transparent | NoActivate);
            if (addedStyles == 0) source.RemoveHook(KeepStyles);
            return actual == target;
        }

        bool Apply(Window window, int percent, bool locked)
        {
            // WS_EX_TRANSPARENT on a layered window passes input to other processes
            // even at 100% opacity. WPF hit testing alone cannot do that.
            var hwnd = new WindowInteropHelper(window).Handle;
            int required = locked ? Layered | Transparent | NoActivate : percent < 100 ? Layered : 0;
            bool ok = SetStyles(hwnd, required);
            if (ok && required != 0)
                ok = SetLayeredWindowAttributes(hwnd, 0, (byte)Math.Round(255.0 * percent / 100), Alpha);
            if (!ok)
            {
                SetStyles(hwnd, 0);
                error = locked ? "Windows could not pass clicks through the card. Reopen Mini or Compact to retry." :
                    "Windows could not change the compact window opacity. Adjust it in Settings and reopen Mini or Compact.";
            }
            return ok;
        }
    }
}
