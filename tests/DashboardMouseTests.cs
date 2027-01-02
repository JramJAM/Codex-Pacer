// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Pacer
{
    // No global input, cursor movement or desktop switch is involved.
    internal static class DashboardMouseTests
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr CreateDesktop(string name, IntPtr device, IntPtr mode, int flags, int access, IntPtr security);
        [DllImport("user32.dll", SetLastError = true)] static extern bool SetThreadDesktop(IntPtr desktop);
        [DllImport("user32.dll")] static extern bool SetKeyboardState(byte[] keys);
        [DllImport("user32.dll")] static extern IntPtr SetCapture(IntPtr hwnd);
        [DllImport("user32.dll")] static extern IntPtr GetCapture();
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam);

        static bool isolated;

        // A non-interactive desktop has no cursor events. Give WPF a mouse
        // source before it needs to capture for menu focus or a Space press.
        internal static void PrimeMouse(UIElement element)
        {
            if (Environment.GetEnvironmentVariable("PACER_TEST_PRIVATE_DESKTOP") != "1" ||
                GetForegroundWindow() != IntPtr.Zero) return;
            var handle = ((HwndSource)PresentationSource.FromVisual(element)).Handle;
            var capture = GetCapture();
            if (capture == IntPtr.Zero) SetCapture(handle);
            if (GetCapture() != handle) throw new Exception("Expected native capture on the private desktop.");
            SendMessage(handle, 0x200, IntPtr.Zero, (IntPtr)0x00030003);
        }

        internal static int Isolate(Guid id)
        {
            var desktop = CreateDesktop("Pacer-" + Guid.NewGuid().ToString("N"), IntPtr.Zero, IntPtr.Zero,
                0, 0x1ff, IntPtr.Zero);
            int result = 1;
            var thread = new Thread(() => {
                isolated = desktop != IntPtr.Zero && SetThreadDesktop(desktop);
                if (!isolated) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
                result = RestartTests.Child(id, "corner");
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            return result;
        }

        static void Keys(bool shift, bool left)
        {
            var state = new byte[256];
            if (shift) state[0x10] = state[0xa0] = 128;
            if (left) state[1] = 128;
            if (!SetKeyboardState(state)) throw new Exception("Could not set test thread key state.");
        }

        internal static void RightClick(Button button)
        {
            if (!isolated) throw new Exception("Expected private desktop.");
            var window = Window.GetWindow(button);
            var client = (ScrollViewer)window.Content;
            var handle = new WindowInteropHelper(window).Handle;
            button.BringIntoView();
            window.UpdateLayout();
            var middle = button.TranslatePoint(new Point(button.ActualWidth / 2, button.ActualHeight / 2), client);
            var device = PresentationSource.FromVisual(client).CompositionTarget.TransformToDevice.Transform(middle);
            int point = ((int)device.Y << 16) | (int)device.X;
            SetCapture(handle);
            try
            {
                SendMessage(handle, 0x200, IntPtr.Zero, (IntPtr)point);
                SendMessage(handle, 0x204, (IntPtr)2, (IntPtr)point);
                SendMessage(handle, 0x205, IntPtr.Zero, (IntPtr)point);
            }
            finally { if (GetCapture() == handle) ReleaseCapture(); }
        }

        internal static void Run(Window owner)
        {
            if (!isolated) throw new Exception("Expected private desktop.");
            var hwnd = new WindowInteropHelper(owner).Handle;
            var client = (ScrollViewer)owner.Content;
            var pixel = (int)Math.Round(6 * PresentationSource.FromVisual(client).CompositionTarget.TransformToDevice.M11);
            int center = (pixel << 16) | pixel;
            const int keyDown = 0x100, keyUp = 0x101, move = 0x200, down = 0x201, up = 0x202;
            const int shift = 4, held = shift | 1, vkShift = 0x10;
            Action<int,int,int> send = (m, w, l) => SendMessage(hwnd, m, (IntPtr)w, (IntPtr)l);
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(25) };
            bool opened = false;
            timer.Tick += delegate {
                if (owner.OwnedWindows.Count != 1) return;
                var dialog = owner.OwnedWindows[0];
                var text = dialog.FindName("LicenseText") as TextBox;
                opened = dialog.IsVisible && text != null && text.Text == File.ReadAllText("LICENSE");
                dialog.Close();
            };
            timer.Start();
            try
            {
                var calendar = (TextBlock)owner.FindName("ResetCalendar");
                calendar.BringIntoView();
                owner.UpdateLayout();
                var middle = calendar.TranslatePoint(new Point(calendar.ActualWidth / 2, calendar.ActualHeight / 2), client);
                if (client.InputHitTest(middle) != calendar)
                    throw new Exception("Calendar icon is not a separate hit target.");
                var device = PresentationSource.FromVisual(client).CompositionTarget.TransformToDevice.Transform(middle);
                int point = ((int)device.Y << 16) | (int)device.X;
                SetCapture(hwnd);
                send(move, 0, point);
                send(0x204, 2, point);
                send(0x205, 0, point);
                if (!calendar.ContextMenu.IsOpen)
                    throw new Exception("Right-click did not open the calendar menu.");
                calendar.ContextMenu.IsOpen = false;
                ReleaseCapture();
                client.ScrollToTop();
                owner.UpdateLayout();
                foreach (var step in new[] { "final move", "repeat", "release shift", "leave", "plain" })
                {
                    opened = false;
                    bool modified = step != "plain";
                    // Give the HWND mouse input without a system pointer on this desktop.
                    // WPF's own element capture must still be established on button down.
                    SetCapture(hwnd);
                    Keys(modified, false);
                    if (modified) send(keyDown, vkShift, 0x2a0001);
                    send(move, modified ? shift : 0, center);
                    Keys(modified, true);
                    send(down, modified ? held : 1, center);
                    if (modified && (Mouse.Captured != client || Keyboard.Modifiers != ModifierKeys.Shift))
                        throw new Exception("Routed Shift press failed: " + step);
                    if (step == "repeat") send(keyDown, vkShift, 0x402a0001);
                    if (step == "release shift")
                    {
                        Keys(false, true);
                        send(keyUp, vkShift, unchecked((int)0xc02a0001));
                        Keys(true, true);
                        send(keyDown, vkShift, 0x2a0001);
                    }
                    if (step == "leave") { send(move, held, center + 30); send(move, held, center); }
                    Keys(modified, false);
                    send(up, modified ? shift : 0, step == "final move" ? center + 1 : center);
                    Keys(false, false);
                    if (modified) send(keyUp, vkShift, unchecked((int)0xc02a0001));
                    ReleaseCapture();
                    if (opened != (step == "final move" || step == "repeat") || Mouse.Captured != null)
                        throw new Exception("Routed dashboard click failed: " + step);
                }
                Console.WriteLine("Routed mouse and key messages passed on the private desktop.");
            }
            finally
            {
                timer.Stop();
                ReleaseCapture();
                Keys(false, false);
            }
        }
    }
}
