// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Pacer
{
    internal sealed class DashboardCorner
    {
        readonly Dashboard dashboard;
        readonly ScrollViewer client;
        Point? start;
        Window dialog;

        internal DashboardCorner(Dashboard dashboard)
        {
            this.dashboard = dashboard;
            client = (ScrollViewer)dashboard.Window.Content;
            client.PreviewMouseDown += (s, e) => {
                if (!Press(e.GetPosition(client), e.ChangedButton, Keyboard.Modifiers, MouseOnly(e))) return;
                if (client.CaptureMouse()) e.Handled = true;
                else Cancel();
            };
            client.PreviewMouseMove += (s, e) => {
                // WPF can route the release position as a move before MouseUp,
                // with the left button already up. Validate the path until MouseUp.
                if (start.HasValue)
                    Move(e.GetPosition(client), Keyboard.Modifiers, client.IsMouseCaptured && MouseOnly(e));
            };
            client.PreviewMouseUp += (s, e) => {
                if (start.HasValue && Release(e.GetPosition(client), e.ChangedButton, Keyboard.Modifiers,
                    client.IsMouseCaptured && MouseOnly(e))) e.Handled = true;
            };
            client.LostMouseCapture += delegate { Cancel(); };
            client.MouseLeave += delegate { Cancel(); };
            client.ScrollChanged += (s, e) => {
                if (e.HorizontalChange != 0 || e.VerticalChange != 0) Cancel();
            };
            var owner = dashboard.Window;
            owner.Deactivated += delegate { Cancel(); };
            owner.LostKeyboardFocus += delegate { Cancel(); };
            owner.PreviewKeyDown += (s, e) => {
                if (e.IsRepeat && (e.Key == Key.LeftShift || e.Key == Key.RightShift) &&
                    Keyboard.Modifiers == ModifierKeys.Shift) return;
                Cancel();
            };
            owner.PreviewKeyUp += delegate { Cancel(); };
            owner.IsVisibleChanged += delegate {
                Cancel();
                if (!owner.IsVisible && dialog != null) dialog.Close();
            };
        }

        static bool MouseOnly(MouseEventArgs e)
        {
            return e.StylusDevice == null && e.RightButton == MouseButtonState.Released &&
                e.MiddleButton == MouseButtonState.Released && e.XButton1 == MouseButtonState.Released &&
                e.XButton2 == MouseButtonState.Released;
        }

        // The viewport stays at the client origin as the body scrolls or scales.
        bool Inside(Point p, ModifierKeys modifiers, bool mouseOnly)
        {
            return mouseOnly && modifiers == ModifierKeys.Shift && !dashboard.Layout.IsCompact &&
                p.X >= 0 && p.X < 8 && p.Y >= 0 && p.Y < 8;
        }

        internal bool Press(Point p, MouseButton button, ModifierKeys modifiers, bool mouseOnly)
        {
            Cancel();
            if (button != MouseButton.Left || dialog != null || Mouse.Captured != null ||
                !Inside(p, modifiers, mouseOnly)) return false;
            start = p;
            return true;
        }

        internal void Move(Point p, ModifierKeys modifiers, bool mouseOnly)
        {
            if (start.HasValue && (!Inside(p, modifiers, mouseOnly) ||
                WidgetDrag.BeyondThreshold(start.Value, p))) Cancel();
        }

        internal bool Release(Point p, MouseButton button, ModifierKeys modifiers, bool mouseOnly)
        {
            Move(p, modifiers, mouseOnly);
            bool activate = start.HasValue && button == MouseButton.Left;
            Cancel();
            if (activate) Open();
            return activate;
        }

        void Cancel()
        {
            if (!start.HasValue) return;
            start = null;
            if (client.IsMouseCaptured) client.ReleaseMouseCapture();
        }

        void Open()
        {
            if (dialog != null) return;
            dialog = LicenseDialog.Create(dashboard.Window, dashboard.Appearance);
            try { dashboard.Appearance.ShowDialog(dialog); }
            finally { dialog = null; }
        }
    }
}
