using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace Pacer
{
    internal sealed class Controller : IDisposable
    {
        readonly Budget budget;
        readonly WindowsStartup startup;
        readonly Func<CancellationToken, Reading> read;
        readonly CancellationTokenSource quit = new CancellationTokenSource();
        readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        readonly Forms.NotifyIcon tray = new Forms.NotifyIcon();
        readonly PointsIcon pointsIcon;
        readonly TrayIconChoice trayChoice;
        int traySize;
        readonly TrayMenu menu;
        readonly Forms.ToolStripItem refreshItem;
        readonly Dashboard view;
        readonly ModeChoice mode;
        readonly SleepChoice sleep;
        readonly WindowPlacement placement;
        WindowState restoreState = WindowState.Normal;
        internal Appearance Appearance { get { return view.Appearance; } }
        internal Window Window { get { return view.Window; } }
        DateTimeOffset due;
        Task<Reading> task;
        bool closing;
        string error = "";

        internal Controller(Budget budget, Func<CancellationToken, Reading> read, WindowsStartup startup,
            AppearanceChoice choice, ModeChoice mode, SleepChoice sleep, string directory)
        {
            this.sleep = sleep;
            view = new Dashboard(choice, sleep: sleep);
            view.Sleep.Changed += Draw;
            this.mode = mode;
            view.SetMode(mode);
            if (!mode.Weekly) Window.Height = 645;
            placement = new WindowPlacement(Window, directory);
            WidgetDrag.Attach(Window, view.SwitchPacing, placement);
            view.Layout.TextScaleChanged += placement.ResizeWidget;
            view.DailyMode.Checked += delegate { ChangeMode(false); };
            view.WeeklyMode.Checked += delegate { ChangeMode(true); };
            this.startup = startup;
            this.budget = budget;
            view.Startup.Click += delegate { SyncStartup(view.Startup.IsChecked); };
            Window.Activated += delegate { SyncStartup(null); };
            Window.Loaded += delegate { if (!Window.IsActive) SyncStartup(null); };
            this.read = read;
            Window.Closing += (s, e) => { if (!closing) { e.Cancel = true; Hide(); } };
            Window.StateChanged += delegate {
                if (Window.WindowState == WindowState.Minimized) Hide();
                else restoreState = Window.WindowState;
            };
            Window.PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape)
                {
                    if (e.IsRepeat) { e.Handled = true; return; }
                    if (view.Layout.IsCompact) SetCompact(false);
                    else Hide();
                }
                else if (e.Key == Key.F5) Refresh();
                else if (e.Key == Key.Q && Keyboard.Modifiers == ModifierKeys.Control) Exit();
                else return;
                e.Handled = true;
            };
            view.Hide.Click += delegate { Hide(); };
            view.SwitchPacing.Click += delegate {
                if (view.Layout.IsCompact) ChangeMode(!mode.Weekly);
            };
            view.CompactMode.Click += delegate { SetCompact(true); };
            view.Refresh.Click += delegate { Refresh(); };
            menu = new TrayMenu(Window);
            menu.Opening += delegate { if (!Window.IsLoaded) Appearance.Apply(); };
            menu.Items.Add("&Open JAM Codex Pacer", null, delegate { Show(); }).Font = menu.DefaultItemFont;
            refreshItem = menu.Items.Add("&Refresh", null, delegate { Refresh(); });
            trayChoice = new TrayIconChoice(directory);
            var showPoints = new Forms.ToolStripMenuItem("Show &points on tray icon") {
                Name = "ShowPoints", AccessibleName = "Show points on tray icon",
                CheckOnClick = true, Checked = trayChoice.ShowPoints
            };
            showPoints.Click += delegate {
                trayChoice.Set(showPoints.Checked);
                Draw();
            };
            menu.Items.Add(showPoints);
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("&Quit", null, delegate { Exit(); });
            tray.ContextMenuStrip = menu;
            tray.MouseClick += (s, e) => { if (e.Button == Forms.MouseButtons.Left) Show(); };
            pointsIcon = new PointsIcon(tray);
            traySize = PointsIcon.TraySize();
            Appearance.Changed += UpdateIcon;
            timer.Tick += delegate {
                if (DateTimeOffset.Now >= due && task == null) Refresh();
                else if (mode.Weekly || task != null) Draw();
            };
        }

        void UpdateIcon()
        {
            if (closing) return;
            if (!trayChoice.ShowPoints) pointsIcon.ShowClock();
            else pointsIcon.Update(view.TrayLabel, traySize, TrayMenu.Token(Window, "Card"), TrayMenu.Token(Window, "Ink"));
        }

        void SetCompact(bool compact)
        {
            if (view.Layout.IsCompact == compact) return;
            view.Layout.SetCompact(compact);
            placement.SetCompact(compact, view.Layout.TextScale);
            placement.Save();
            Draw();
            (compact ? view.SwitchPacing : view.CompactMode).Focus();
        }

        void ChangeMode(bool weekly)
        {
            if (mode.Weekly == weekly) return;
            mode.Set(weekly);
            view.SetMode(mode);
            Draw();
        }

        void SyncStartup(bool? requested)
        {
            try
            {
                if (requested.HasValue) startup.Enabled = requested.Value;
                view.ShowStartup(startup.Enabled, null);
            }
            catch (Exception ex)
            {
                string message = ex is InvalidOperationException ? ex.Message :
                    "Can’t access Windows startup settings. Check permissions and reopen Pacer.";
                bool? current = null;
                if (requested.HasValue)
                {
                    try { current = startup.Enabled; }
                    catch (Exception) { /* The setting is unavailable until the next activation. */ }
                }
                view.ShowStartup(current, message);
            }
        }

        public void Start(bool trayOnly)
        {
            // Route menu accelerators and arrow keys through the WPF message loop.
            Forms.Integration.WindowsFormsHost.EnableWindowsFormsInterop();
            Appearance.Apply();
            tray.Visible = true;
            SystemEvents.UserPreferenceChanged += PreferenceChanged;
            SystemEvents.DisplaySettingsChanged += PreferenceChanged;
            SystemEvents.PowerModeChanged += PowerChanged;
            SystemEvents.TimeChanged += ClockChanged;
            timer.Start();
            if (trayOnly) Refresh();
            else Show();
        }

        void PreferenceChanged(object sender, EventArgs args)
        {
            Window.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (closing) return;
                traySize = PointsIcon.TraySize();
                Appearance.Apply();
                if (menu.Visible) menu.Invalidate();
            }));
        }

        void PowerChanged(object sender, PowerModeChangedEventArgs args)
        {
            if (args.Mode == PowerModes.Resume) ClockChanged(sender, args);
        }

        void ClockChanged(object sender, EventArgs args)
        {
            Window.Dispatcher.BeginInvoke(new Action(() => { TimeZoneInfo.ClearCachedData(); Refresh(); }));
        }

        void Hide()
        {
            placement.Save();
            Window.Hide();
        }

        public void Show()
        {
            if (closing) return;
            bool reopening = !Window.IsVisible && Window.IsLoaded;
            // Create the native handle while hidden so the first frame is already the widget.
            if (!Window.IsLoaded && placement.StartCompact && !view.Layout.IsCompact)
            {
                new System.Windows.Interop.WindowInteropHelper(Window).EnsureHandle();
                SetCompact(true);
            }
            // Changing WindowState while hidden can leave the native window minimized.
            Window.Show();
            if (Window.WindowState == WindowState.Minimized) Window.WindowState = restoreState;
            if (reopening) placement.EnsureVisible();
            Window.Activate();
            if (view.Layout.IsCompact) view.SwitchPacing.Focus();
            if (DateTimeOffset.Now >= due || error != null) Refresh();
            else Draw();
        }

        void Draw()
        {
            DrawAt(DateTimeOffset.Now);
        }

        internal void DrawAt(DateTimeOffset now)
        {
            if (closing) return;
            refreshItem.Enabled = task == null;
            string warning = (budget.Warning + " " + placement.Warning + " " + trayChoice.Warning).Trim();
            string hint = view.Draw(budget.Last, now, task != null, error, warning);
            UpdateIcon();
            string tooltip = Program.Title + "\n" + hint;
            tooltip = tooltip.Substring(0, Math.Min(tooltip.Length, 63));
            if (tray.Text != tooltip) tray.Text = tooltip;
        }

        // Only a new reading can move pace down through zero. Never alert on a
        // redraw, a mode switch, a new week or repeated readings below zero.
        internal static string Alert(Plan previous, Plan plan, bool weekly, SleepChoice sleep = null)
        {
            if (previous == null || plan.Reset != previous.Reset || plan.Checked < previous.Checked)
                return null;
            if (weekly)
            {
                // Count recovery between fresh reads, but don't assume unused
                // time during an outage. Both observations share the same reset.
                bool fresh = plan.Checked - previous.Checked < Dashboard.MaxAge;
                // Evaluate both balances on the same schedule, even after an edit.
                var schedule = WeeklyPace.Schedule(plan, sleep);
                var before = new WeeklyPace(previous, fresh ? plan.Checked : previous.Checked, schedule);
                if (!before.Warning && new WeeklyPace(plan, plan.Checked, schedule).Warning)
                    return plan.Remaining == 0 ? "Weekly limit reached. Wait for the weekly reset." :
                        "Weekly Pace is at or below zero. Pause to get back above zero.";
            }
            else if (plan.Left == 0 && previous.Left > 0 && plan.Checked < previous.NextDay)
                return "You’ve reached today’s stop point.";
            return null;
        }

        internal async void Refresh()
        {
            if (closing || task != null) return;
            var token = quit.Token;
            task = Task.Run(() => read(token), token);
            Draw();
            try
            {
                Reading reading = await task;
                if (closing) return;
                var previous = budget.Last;
                var plan = budget.Update(reading, DateTimeOffset.Now);
                error = null;
                string alert = Alert(previous, plan, mode.Weekly, sleep);
                if (alert != null && !Window.IsVisible)
                    tray.ShowBalloonTip(6000, Program.Title, alert, Forms.ToolTipIcon.Info);
            }
            catch (OperationCanceledException) { if (!closing) error = "Check cancelled. Refresh to retry."; }
            catch (ReadFailure ex) { error = ex.Message; }
            catch (Exception) { error = "Could not update usage. Refresh to try again."; }
            finally
            {
                task = null;
                if (!closing)
                {
                    due = DateTimeOffset.Now.AddMinutes(error == null ? 1 : 2);
                    if (budget.Last != null)
                    {
                        var boundary = budget.Last.NextDay > DateTimeOffset.Now ? budget.Last.NextDay : budget.Last.Reset;
                        if (boundary > DateTimeOffset.Now && boundary < due) due = boundary;
                    }
                    Draw();
                }
            }
        }

        internal void Exit()
        {
            closing = true;
            placement.Save();
            view.Sleep.Commit();
            Application.Current.Shutdown();
        }

        public void Dispose()
        {
            closing = true;
            timer.Stop();
            SystemEvents.UserPreferenceChanged -= PreferenceChanged;
            SystemEvents.DisplaySettingsChanged -= PreferenceChanged;
            SystemEvents.PowerModeChanged -= PowerChanged;
            SystemEvents.TimeChanged -= ClockChanged;
            tray.Visible = false;
            var icon = tray.Icon;
            tray.Dispose();
            menu.Dispose();
            if (icon != null) icon.Dispose();
            quit.Cancel();
            if (task != null) { try { task.Wait(1500); } catch (AggregateException) { } }
            quit.Dispose();
        }
    }
}
