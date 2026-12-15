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
    internal sealed class WindowPlacement
    {
        readonly Window window;
        readonly string file;
        bool maximized, ready;
        string baseline;
        Rectangle fullBounds;
        bool fullMaximized;
        double fullMinHeight;
        internal string Warning { get; private set; }

        // Positions use virtual desktop pixels. Sizes use WPF units so changing
        // the display scale preserves the intended amount of usable space.
        internal WindowPlacement(Window window, string directory)
        {
            this.window = window;
            file = Path.Combine(directory, "window.txt");
            Rectangle saved = Rectangle.Empty;
            bool startMaximized = false;
            try { saved = Read(out startMaximized); }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
            catch (FormatException)
            {
                Warning = "Invalid window settings. Move or resize the window to save a new position.";
            }
            catch (Exception ex)
            {
                if (!(ex is IOException || ex is UnauthorizedAccessException)) throw;
                Warning = "Cannot read the saved window position. Check folder permissions.";
            }
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.SourceInitialized += delegate { Place(saved); };
            window.StateChanged += delegate {
                if (window.WindowState != WindowState.Minimized)
                    maximized = window.WindowState == WindowState.Maximized;
            };
            window.Loaded += delegate {
                if (ready) return;
                if (startMaximized) window.WindowState = WindowState.Maximized;
                baseline = Current();
                ready = true;
            };
        }

        [DllImport("user32.dll")]
        static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);

        [DllImport("user32.dll")]
        static extern uint GetDpiForWindow(IntPtr hwnd);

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
            double scale = Scale;
            var bounds = Fit(requested, work, scale, minimum, center);
            // Do not activate, change z-order, or show a hidden tray window.
            const uint flags = 0x0004 | 0x0010;
            SetWindowPos(handle, IntPtr.Zero, bounds.X, bounds.Y, bounds.Width, bounds.Height, flags);
            if (Scale != scale)
            {
                bounds = Fit(requested, work, Scale, minimum, center);
                SetWindowPos(handle, IntPtr.Zero, bounds.X, bounds.Y, bounds.Width, bounds.Height, flags);
            }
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

        // Compact mode lasts for this session. Only full bounds belong in window.txt.
        internal void SetCompact(bool compact, double textScale)
        {
            if (compact)
            {
                fullBounds = NormalBounds();
                fullMaximized = maximized;
                fullMinHeight = window.MinHeight;
                window.WindowState = WindowState.Normal;
                window.MinHeight = 180;
                var small = fullBounds;
                small.Width = (int)Math.Ceiling(356 * textScale);
                small.Height = (int)Math.Ceiling(40 + 156 * textScale);
                Place(small);
            }
            else
            {
                window.WindowState = WindowState.Normal;
                window.MinHeight = fullMinHeight;
                Place(fullBounds);
                if (fullMaximized) window.WindowState = WindowState.Maximized;
                fullBounds = Rectangle.Empty;
            }
        }

        string Current()
        {
            if (!fullBounds.IsEmpty) return Encode(fullBounds, fullMaximized);
            var bounds = NormalBounds();
            return bounds.IsEmpty ? null : Encode(bounds, maximized);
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

        Rectangle Read(out bool max)
        {
            if (new FileInfo(file).Length > 128) throw new FormatException();
            return Decode(File.ReadAllText(file), out max);
        }

        internal void Save()
        {
            if (!ready || new WindowInteropHelper(window).Handle == IntPtr.Zero) return;
            string value = Current();
            if (value == null || value == baseline) return;
            try
            {
                Write(value);
                baseline = value;
                Warning = null;
            }
            catch (Exception ex)
            {
                if (!(ex is IOException || ex is UnauthorizedAccessException)) throw;
                Warning = "Cannot save the window position. Check folder permissions.";
            }
        }

        void Write(string value)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            string temporary = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temporary, value);
                if (File.Exists(file))
                {
                    string backup = null;
                    bool ignored;
                    try { Read(out ignored); }
                    catch (FormatException) { backup = temporary + ".damaged"; }
                    File.Replace(temporary, file, backup);
                }
                else File.Move(temporary, file);
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }
    }
}
