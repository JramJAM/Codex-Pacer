// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Pacer
{
    // Clip the native window so the desktop receives input outside the rounded card.
    internal sealed class WidgetCorners
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Bounds { internal int Left, Top, Right, Bottom; }

        [DllImport("user32.dll")]
        static extern bool GetClientRect(IntPtr hwnd, out Bounds bounds);

        [DllImport("gdi32.dll")]
        static extern IntPtr CreateRoundRectRgn(int left, int top, int right, int bottom, int width, int height);

        [DllImport("user32.dll")]
        static extern int SetWindowRgn(IntPtr hwnd, IntPtr region, bool redraw);

        [DllImport("gdi32.dll")]
        static extern bool DeleteObject(IntPtr obj);

        readonly bool mini;

        internal WidgetCorners(Window window, bool mini)
        {
            this.mini = mini;
            window.SizeChanged += SizeChanged;
            window.DpiChanged += DpiChanged;
            Apply(window);
        }

        internal void Detach(Window window)
        {
            window.SizeChanged -= SizeChanged;
            window.DpiChanged -= DpiChanged;
            SetWindowRgn(new WindowInteropHelper(window).Handle, IntPtr.Zero, true);
        }

        void SizeChanged(object sender, SizeChangedEventArgs e)
        {
            Apply((Window)sender);
        }

        void DpiChanged(object sender, DpiChangedEventArgs e)
        {
            // The physical size can change even when the DIP dimensions stay fixed.
            var window = (Window)sender;
            window.Dispatcher.BeginInvoke(new Action(() => Apply(window)));
        }

        void Apply(Window window)
        {
            if (window.WindowStyle != WindowStyle.None || window.WindowState != WindowState.Normal) return;
            var handle = new WindowInteropHelper(window).Handle;
            Bounds rect;
            if (handle == IntPtr.Zero || !GetClientRect(handle, out rect) || rect.Right <= 0 || rect.Bottom <= 0) return;

            int diameter = mini ? Math.Min(rect.Right, rect.Bottom) : (int)Math.Round(24 * System.Windows.Media.VisualTreeHelper.GetDpi(window).DpiScaleX);
            var region = CreateRoundRectRgn(0, 0, rect.Right + 1, rect.Bottom + 1, diameter, diameter);
            // Windows takes ownership only when SetWindowRgn succeeds.
            if (region != IntPtr.Zero && SetWindowRgn(handle, region, true) == 0) DeleteObject(region);
        }
    }
}
