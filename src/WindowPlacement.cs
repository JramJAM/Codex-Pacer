// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Rectangle = System.Drawing.Rectangle;
using Screen = System.Windows.Forms.Screen;

namespace Pacer
{
    internal enum CompactCorner { TopLeft, TopRight, BottomLeft, BottomRight }

    internal sealed class WindowPlacement
    {
        readonly Window window;
        readonly WindowPlacement primary;
        readonly PlacementFile dashboard, widget;
        WidgetCorners corners;
        bool isMini;
        internal bool StartMini { get; private set; }
        internal bool StartCompact { get; private set; }
        bool ready;
        Rectangle fullBounds, widgetBounds;
        WindowStyle fullStyle;
        ResizeMode fullResize;
        Size fullMinimum;
        internal string Warning
        {
            get { return dashboard.Warning ?? widget.Warning; }
        }

        // Positions use virtual desktop pixels. Sizes use WPF units so changing
        // the display scale preserves the intended amount of usable space.
        internal WindowPlacement(Window window, string directory)
        {
            this.window = window;
            dashboard = new PlacementFile(directory, "window");
            widget = new PlacementFile(directory, "widget");
            bool ignored;
            var saved = dashboard.Load(out ignored);
            bool compact;
            widgetBounds = widget.Load(out compact);
            StartCompact = compact;
            StartMini = widget.StartMini;
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.SourceInitialized += delegate {
                // Older files include a user-selected size and maximize flag. Keep only the position.
                if (!saved.IsEmpty)
                    saved = new Rectangle(saved.X, saved.Y, (int)window.Width, (int)window.Height);
                Place(saved);
            };
            window.Loaded += delegate {
                if (ready) return;
                if (!saved.IsEmpty || dashboard.Warning != null) dashboard.Baseline = Current();
                ready = true;
            };
        }

        [DllImport("user32.dll")]
        static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);

        [DllImport("user32.dll")]
        static extern uint GetDpiForWindow(IntPtr hwnd);

        internal static void RaiseWithoutActivation(IntPtr handle)
        {
            const uint noSize = 1, noMove = 2, noActivate = 0x10;
            SetWindowPos(handle, IntPtr.Zero, 0, 0, 0, 0, noSize | noMove | noActivate);
        }

        internal void SetAlwaysOnTop(bool enabled)
        {
            // Set the initial state before creating the handle.
            window.Topmost = enabled;
            if (!enabled || !window.IsVisible) return;

            // On an active window WPF can leave WS_EX_TOPMOST unset. Apply the
            // native request without moving, resizing, activating or reordering owners.
            const uint flags = 0x0001 | 0x0002 | 0x0010 | 0x0200;
            SetWindowPos(new WindowInteropHelper(window).Handle, new IntPtr(-1), 0, 0, 0, 0, flags);
        }

        double Scale
        {
            get { return GetDpiForWindow(new WindowInteropHelper(window).Handle) / 96.0; }
        }

        internal static Rectangle Fit(Rectangle requested, Rectangle work, double scale, Size minimum, bool center)
        {
            int width = Math.Min(work.Width, (int)Math.Round(Math.Max(minimum.Width, requested.Width) * scale));
            int height = Math.Min(work.Height, (int)Math.Round(Math.Max(minimum.Height, requested.Height) * scale));
            int x = center ? work.Left + (work.Width - width) / 2 :
                Math.Max(work.Left, Math.Min(requested.X, work.Right - width));
            int y = center ? work.Top + (work.Height - height) / 2 :
                Math.Max(work.Top, Math.Min(requested.Y, work.Bottom - height));
            return new Rectangle(x, y, width, height);
        }

        void Place(Rectangle requested)
        {
            IntPtr handle = new WindowInteropHelper(window).Handle;
            var current = Screen.FromHandle(handle);
            bool initial = requested.IsEmpty;
            if (initial) requested = new Rectangle(0, 0, (int)window.Width, (int)window.Height);
            var work = initial ? current.WorkingArea : Screen.FromRectangle(requested).WorkingArea;
            bool center = initial || !work.IntersectsWith(requested);
            var minimum = new Size(window.MinWidth, window.MinHeight);
            Position(handle, scale => Fit(requested, work, scale, minimum, center));
        }

        void Position(IntPtr handle, Func<double, Rectangle> layout)
        {
            double scale = Scale;
            var bounds = layout(scale);
            // Do not activate, change z-order, or show a hidden tray window.
            const uint flags = 0x0004 | 0x0010;
            SetWindowPos(handle, IntPtr.Zero, bounds.X, bounds.Y, bounds.Width, bounds.Height, flags);
            // A move to another monitor can change both size and corner offsets.
            if (Scale != scale)
            {
                bounds = layout(Scale);
                SetWindowPos(handle, IntPtr.Zero, bounds.X, bounds.Y, bounds.Width, bounds.Height, flags);
            }
        }

        internal static Rectangle CornerBounds(Rectangle work, CompactCorner corner, System.Drawing.Size size, double scale)
        {
            // Fit clamps the chosen edges using the card's size in target pixels.
            int x = corner == CompactCorner.TopRight || corner == CompactCorner.BottomRight ? work.Right : work.Left;
            int y = corner == CompactCorner.BottomLeft || corner == CompactCorner.BottomRight ? work.Bottom : work.Top;
            return Fit(new Rectangle(x, y, size.Width, size.Height), work, scale, new Size(), false);
        }

        internal void PositionWidget(CompactCorner? corner, string device)
        {
            if (corner.HasValue)
            {
                var monitor = Screen.FromHandle(new WindowInteropHelper(window).Handle);
                Snap(monitor.WorkingArea, corner.Value);
                return;
            }
            // Re-resolve on click. A remote session can replace the entire display list.
            var screens = Screen.AllScreens;
            foreach (var screen in screens)
                if (screen.DeviceName == device || screens.Length == 1)
                {
                    Center(screen.WorkingArea);
                    return;
                }
        }

        internal void Center(Rectangle workArea)
        {
            if (!IsWidget || window.WindowState != WindowState.Normal ||
                workArea.Width <= 0 || workArea.Height <= 0) return;
            // Only use the widget's size. Its old monitor may no longer exist.
            var size = NormalBounds().Size;
            if (size.IsEmpty) return;
            var handle = new WindowInteropHelper(window).Handle;
            Position(handle, scale => Fit(new Rectangle(System.Drawing.Point.Empty, size),
                workArea, scale, new Size(), true));
            RaiseWithoutActivation(handle);
            SaveWidget();
        }

        internal void Snap(Rectangle workArea, CompactCorner corner)
        {
            if (!IsWidget || window.WindowState != WindowState.Normal || workArea.Width <= 0 || workArea.Height <= 0)
                return;
            var bounds = NormalBounds();
            if (bounds.IsEmpty) return;
            Position(new WindowInteropHelper(window).Handle, scale => CornerBounds(workArea, corner, bounds.Size, scale));
            // The first tray command can run before Loaded. Save only the card.
            SaveWidget();
        }

        Rectangle NormalBounds()
        {
            var rect = window.RestoreBounds;
            if (rect.IsEmpty) return Rectangle.Empty;
            double scale = Scale;
            return new Rectangle((int)Math.Round(rect.X * scale), (int)Math.Round(rect.Y * scale),
                (int)Math.Round(rect.Width), (int)Math.Round(rect.Height));
        }

        internal void EnsureVisible()
        {
            if (!ready || window.WindowState != WindowState.Normal) return;
            var bounds = NormalBounds();
            if (!bounds.IsEmpty) Place(bounds);
        }

        // An independent card shares the saved widget position, but never changes
        // the dashboard position or requests compact startup.
        internal WindowPlacement(Window window, WindowPlacement primary, double textScale, bool mini = false)
        {
            this.window = window;
            this.primary = primary;
            isMini = mini;
            dashboard = primary.dashboard;
            widget = primary.widget;
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            SetWidgetFrame();
            new WindowInteropHelper(window).EnsureHandle();
            PlaceWidget(primary.widgetBounds, textScale);
            PlaceBesideDashboard();
            corners = new WidgetCorners(window, isMini);
            ready = true;
        }

        Rectangle Pixels()
        {
            var bounds = NormalBounds();
            bounds.Width = (int)Math.Round(bounds.Width * Scale);
            bounds.Height = (int)Math.Round(bounds.Height * Scale);
            return bounds;
        }

        void PlaceBesideDashboard()
        {
            if (!primary.window.IsVisible) return;
            var main = primary.Pixels();
            var card = Pixels();
            if (!primary.widgetBounds.IsEmpty)
            {
                if (!card.IntersectsWith(main)) return;
                // Preserve a saved corner even if the dashboard overlaps it.
                var area = Screen.FromRectangle(card).WorkingArea;
                if ((card.Left == area.Left || card.Right == area.Right) &&
                    (card.Top == area.Top || card.Bottom == area.Bottom)) return;
            }
            var work = Screen.FromRectangle(main).WorkingArea;
            int gap = (int)Math.Round(8 * primary.Scale);
            int x = Math.Max(work.Left, Math.Min(main.Left, work.Right - card.Width));
            int y = Math.Max(work.Top, Math.Min(main.Top, work.Bottom - card.Height));
            if (main.Right + gap + card.Width <= work.Right) x = main.Right + gap;
            else if (main.Left - gap - card.Width >= work.Left) x = main.Left - gap - card.Width;
            else if (main.Bottom + gap + card.Height <= work.Bottom) y = main.Bottom + gap;
            else y = Math.Max(work.Top, main.Top - gap - card.Height);
            var bounds = NormalBounds();
            bounds.X = x;
            bounds.Y = y;
            Place(bounds);
        }

        void SetWidgetFrame()
        {
            window.WindowState = WindowState.Normal;
            window.ResizeMode = ResizeMode.NoResize;
            window.WindowStyle = WindowStyle.None;
            window.MinWidth = 0;
            window.MinHeight = 0;
        }

        bool IsWidget { get { return primary != null || !fullBounds.IsEmpty; } }

        // Each view owns its placement. The widget always uses the current text scale.
        internal void SetCompact(bool compact, double textScale, bool mini = false)
        {
            isMini = compact && mini;
            if (compact)
            {
                fullBounds = NormalBounds();
                fullMinimum = new Size(window.MinWidth, window.MinHeight);
                fullStyle = window.WindowStyle;
                fullResize = window.ResizeMode;
                SetWidgetFrame();
                PlaceWidget(widgetBounds.IsEmpty ? fullBounds : widgetBounds, textScale);
                corners = new WidgetCorners(window, isMini);
            }
            else
            {
                corners.Detach(window);
                widgetBounds = NormalBounds();
                window.WindowState = WindowState.Normal;
                window.WindowStyle = fullStyle;
                window.ResizeMode = fullResize;
                window.MinWidth = fullMinimum.Width;
                window.MinHeight = fullMinimum.Height;
                Place(fullBounds);
                fullBounds = Rectangle.Empty;
            }
        }

        internal void MoveWidget(Point anchor, Point current)
        {
            if (!IsWidget || window.WindowState != WindowState.Normal) return;
            // The pointer is in virtual desktop pixels. Keep the grab point in DIPs
            // so it tracks the same part of the card across monitor DPI changes.
            var pointer = window.PointToScreen(current);
            double scale = Scale;
            var requested = new Rectangle((int)Math.Round(pointer.X - anchor.X * scale),
                (int)Math.Round(pointer.Y - anchor.Y * scale), (int)Math.Round(window.ActualWidth),
                (int)Math.Round(window.ActualHeight));
            Place(requested);
        }

        void PlaceWidget(Rectangle bounds, double textScale)
        {
            if (isMini) bounds.Width = bounds.Height = DashboardLayout.MiniSize(textScale);
            else
            {
                bounds.Width = (int)Math.Ceiling(300 * textScale);
                bounds.Height = DashboardLayout.CompactHeight(textScale);
            }
            Place(bounds);
        }

        internal static void FitCompactHeight(Window window, double height)
        {
            var handle = new WindowInteropHelper(window).Handle;
            if (handle == IntPtr.Zero) return;
            var work = Screen.FromHandle(handle).WorkingArea;
            double scale = GetDpiForWindow(handle) / 96.0;
            int pixels = Math.Min(work.Height, (int)Math.Round(height * scale));
            int current = (int)Math.Round(window.ActualHeight * scale);
            if (pixels == current) return;

            // Grow a bottom-snapped card upwards and keep it pinned on recovery.
            var origin = window.PointToScreen(new Point());
            int y = (int)Math.Round(origin.Y);
            if (y + current == work.Bottom || y + pixels > work.Bottom) y = work.Bottom - pixels;
            const uint noZOrderOrActivation = 0x0004 | 0x0010;
            SetWindowPos(handle, IntPtr.Zero, (int)Math.Round(origin.X), y,
                (int)Math.Round(window.ActualWidth * scale), pixels, noZOrderOrActivation);
        }

        internal void ResizeWidget(double textScale)
        {
            if (IsWidget && window.WindowState == WindowState.Normal)
                PlaceWidget(NormalBounds(), textScale);
        }

        string Current()
        {
            if (!fullBounds.IsEmpty) return Encode(fullBounds, false);
            var bounds = NormalBounds();
            return bounds.IsEmpty ? null : Encode(bounds, false);
        }

        internal static string Encode(Rectangle bounds, bool maximized)
        {
            return string.Format(CultureInfo.InvariantCulture, "1|{0}|{1}|{2}|{3}|{4}",
                bounds.X, bounds.Y, bounds.Width, bounds.Height, maximized ? 1 : 0);
        }

        internal static Rectangle Decode(string value, out bool maximized)
        {
            string[] fields = value.Trim().Split('|');
            if (fields.Length != 6 || fields[0] != "1" || (fields[5] != "0" && fields[5] != "1"))
                throw new FormatException();
            var numbers = new int[4];
            for (int i = 0; i < numbers.Length; ++i)
                if (!int.TryParse(fields[i + 1], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture,
                    out numbers[i]) || numbers[i] < -1000000 || numbers[i] > 1000000)
                    throw new FormatException();
            if (numbers[2] <= 0 || numbers[3] <= 0) throw new FormatException();
            maximized = fields[5] == "1";
            return new Rectangle(numbers[0], numbers[1], numbers[2], numbers[3]);
        }

        void SaveWidget()
        {
            var bounds = NormalBounds();
            if (bounds.IsEmpty) return;
            (primary ?? this).widgetBounds = bounds;
            widget.Save(Encode(bounds, primary == null) + (primary == null && isMini ? "|mini" : ""));
        }

        internal void Save()
        {
            if (!ready || new WindowInteropHelper(window).Handle == IntPtr.Zero) return;
            if (primary == null) dashboard.Save(Current());
            if (IsWidget) SaveWidget();
            else if (!widgetBounds.IsEmpty) widget.Save(Encode(widgetBounds, false));
        }
    }
}
