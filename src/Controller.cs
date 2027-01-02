// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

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
        readonly DispatcherTimer timer = new DispatcherTimer();
        readonly ForecastInterval forecast;
        readonly WeeklyRingRange ringRange;
        readonly Forms.Timer trayClick = new Forms.Timer();
        readonly Forms.NotifyIcon tray = new Forms.NotifyIcon();
        readonly PointsIcon pointsIcon;
        readonly TrayIconChoice trayChoice;
        readonly AlwaysOnTopChoice stacking;
        readonly CompactLockChoice compactLock;
        bool Locked { get { return view.Layout.IsCompact && compactLock.Locked; } }
        int traySize;
        readonly TrayMenu menu;
        readonly Forms.ToolStripItem refreshItem;
        readonly Dashboard view;
        internal readonly DashboardCorner Corner;
        Dashboard independent;
        WindowPlacement cardPlacement;
        internal Window IndependentWindow { get { return independent == null ? null : independent.Window; } }
        readonly ModeChoice mode;
        readonly WindowPlacement placement;
        readonly WidgetOpacity opacity;
        internal Appearance Appearance { get { return view.Appearance; } }
        internal Window Window { get { return view.Window; } }
        DateTimeOffset due;
        Task<Reading> task;
        bool closing;
        bool syncingStartup;
        string error = "";

        internal Controller(Budget budget, Func<CancellationToken, Reading> read, WindowsStartup startup,
            AppearanceChoice choice, ModeChoice mode, string directory)
        {
            view = new Dashboard(choice);
            Corner = new DashboardCorner(view);
            forecast = new ForecastInterval(directory);
            timer.Interval = TimeSpan.FromSeconds(forecast.Seconds);
            view.ConfigureForecastRefresh(forecast.Seconds, seconds => {
                forecast.Select(seconds);
                ScheduleTick();
                Draw();
            });
            this.mode = mode;
            view.SetMode(mode);
            placement = new WindowPlacement(Window, directory);
            opacity = new WidgetOpacity(Window, directory);
            opacity.Changed += delegate { if (view.Layout.IsCompact || independent != null) ApplyCompactLock(); };
            WidgetDrag.Attach(Window, view.SwitchPacing, placement);
            view.Layout.TextScaleChanged += placement.ResizeWidget;
            view.DailyMode.Checked += delegate { ChangeMode(false); };
            view.WeeklyMode.Checked += delegate { ChangeMode(true); };
            this.startup = startup;
            this.budget = budget;
            // Accessible toggles change the checked state without raising Click.
            view.Rollover.Checked += ChangeRollover;
            view.Rollover.Unchecked += ChangeRollover;
            stacking = new AlwaysOnTopChoice(directory);
            placement.SetAlwaysOnTop(stacking.AlwaysOnTop);
            view.ShowAlwaysOnTop(stacking.AlwaysOnTop);
            view.AlwaysOnTop.Checked += ChangeAlwaysOnTop;
            view.AlwaysOnTop.Unchecked += ChangeAlwaysOnTop;
            compactLock = new CompactLockChoice(directory);
            view.ShowCompactLock(compactLock.Locked);
            view.LockCompact.Checked += delegate { ChangeCompactLock(true); };
            view.LockCompact.Unchecked += delegate { ChangeCompactLock(false); };
            view.Startup.Checked += delegate { SyncStartup(true); };
            view.Startup.Unchecked += delegate { SyncStartup(false); };
            view.Settings.ContextMenu.Opened += delegate { SyncStartup(null); };
            Window.Activated += delegate { SyncStartup(null); };
            Window.Loaded += delegate { if (!Window.IsActive) SyncStartup(null); };
            this.read = read;
            Window.Closing += (s, e) => {
                if (closing) return;
                if (view.Layout.IsCompact)
                {
                    e.Cancel = true;
                    Hide();
                }
                else Exit();
            };
            Window.StateChanged += delegate {
                if (Window.WindowState == WindowState.Minimized) Hide();
                else if (Window.WindowState == WindowState.Maximized) Window.WindowState = WindowState.Normal;
            };
            Window.PreviewKeyDown += (s, e) =>
            {
                if (Locked) { e.Handled = true; return; }
                if (e.SystemKey == Key.W && Keyboard.Modifiers == ModifierKeys.Alt && !view.Layout.IsCompact)
                {
                    if (!e.IsRepeat)
                    {
                        SyncStartup(null);
                        if (view.Startup.IsEnabled) SyncStartup(!view.Startup.IsChecked);
                    }
                }
                else if (e.Key == Key.Escape)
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
            view.AllowanceTime.Click += delegate { EditAllowanceTime(); view.Settings.Focus(); };
            view.EditReset += EditReset;
            view.Hide.Click += delegate { Hide(); };
            view.SwitchPacing.Click += delegate {
                if (view.Layout.IsCompact && !Locked) ChangeMode(!mode.Weekly);
            };
            view.ReturnDashboard.Click += delegate { if (!Locked) SetCompact(false); };
            foreach (var button in new[] { view.MiniMode, view.CompactMode })
            {
                button.PreviewKeyDown += (s, e) => {
                    if (e.IsRepeat && (e.Key == Key.Enter || e.Key == Key.Space)) e.Handled = true;
                };
                button.Click += delegate { ToggleCompact(Keyboard.Modifiers, button == view.MiniMode); };
            }
            view.Refresh.Click += delegate { Refresh(); };
            menu = new TrayMenu(Window);
            menu.Opening += delegate {
                if (!Window.IsLoaded) Appearance.Apply();
                SyncStartup(null);
            };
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
            menu.AddPosition(view.Settings.ContextMenu, (System.Windows.Controls.MenuItem)Window.FindName("WidgetPosition"), PositionCompact);
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.AddSettings(view, budget, SaveAllowanceTime, opacity.Flush);
            ringRange = new WeeklyRingRange(directory);
            menu.AddWeeklyRange(view, ringRange, Draw);
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("&Quit", null, delegate { Exit(); }).Name = "Quit";
            tray.ContextMenuStrip = menu;
            // NotifyIcon delivers the first click before Windows recognizes a double-click.
            trayClick.Tick += delegate {
                trayClick.Stop();
                if (!closing) ChangeMode(!mode.Weekly);
            };
            tray.MouseClick += (s, e) => {
                if (closing || e.Button != Forms.MouseButtons.Left) return;
                // A second ordinary click (outside the double-click area) is independent.
                if (trayClick.Enabled)
                {
                    trayClick.Stop();
                    ChangeMode(!mode.Weekly);
                }
                trayClick.Interval = Forms.SystemInformation.DoubleClickTime;
                trayClick.Start();
            };
            tray.MouseDoubleClick += (s, e) => {
                if (e.Button != Forms.MouseButtons.Left) return;
                trayClick.Stop();
                Show(dashboard: true);
            };
            pointsIcon = new PointsIcon(tray);
            traySize = PointsIcon.TraySize();
            Appearance.Changed += delegate {
                if (independent != null) Appearance.StyleCard(independent);
                UpdateIcon();
            };
            timer.Tick += delegate {
                if (DateTimeOffset.Now >= due && task == null) Refresh();
                else Draw();
                ScheduleTick();
            };
        }

        void ScheduleTick()
        {
            var now = DateTimeOffset.Now;
            var tick = task == null ? due : now.AddSeconds(forecast.Seconds);
            if (budget.CustomEnd < tick) tick = budget.CustomEnd.Value;
            timer.Interval = TimeSpan.FromMilliseconds(forecast.Delay(now, tick));
        }

        void UpdateIcon()
        {
            if (closing) return;
            if (!trayChoice.ShowPoints) pointsIcon.ShowClock();
            else pointsIcon.Update(view.TrayLabel, traySize, TrayMenu.Token(Window, "Card"), TrayMenu.Token(Window, "Ink"));
        }

        internal void ToggleCompact(ModifierKeys modifiers, bool mini = false)
        {
            if (closing || view.Layout.IsCompact) return;
            if (independent != null)
            {
                bool same = independent.Layout.IsMini == mini;
                independent.Window.Close();
                if (!same) OpenIndependent(mini);
            }
            else if ((modifiers & ModifierKeys.Shift) == 0) OpenIndependent(mini);
            else SetCompact(true, mini);
        }

        void PositionCompact(CompactCorner? corner, string device)
        {
            if (closing) return;
            if (view.Layout.IsCompact || (!Window.IsLoaded && placement.StartCompact))
            {
                if (!Window.IsVisible || Window.WindowState == WindowState.Minimized)
                    Show(dashboard: false, activate: false);
                if (view.Layout.IsCompact) placement.PositionWidget(corner, device);
                return;
            }
            // Leave the dashboard exactly as it was, including a hidden tray start.
            if (independent == null) OpenIndependent();
            if (independent == null) return;
            if (!independent.Window.IsVisible) independent.Window.Show();
            if (independent.Window.WindowState == WindowState.Minimized)
                independent.Window.WindowState = WindowState.Normal;
            cardPlacement.PositionWidget(corner, device);
        }

        void OpenIndependent(bool mini = false)
        {
            // Keep the card unowned so hiding the dashboard cannot hide it.
            var card = independent = Dashboard.CreateCard(mini);
            var window = card.Window;
            window.ShowInTaskbar = false;
            card.SetMode(mode);
            Appearance.StyleCard(card);
            cardPlacement = new WindowPlacement(window, placement, card.Layout.TextScale, mini);
            card.Layout.TextScaleChanged += cardPlacement.ResizeWidget;
            WidgetDrag.Attach(window, card.SwitchPacing, cardPlacement);
            card.SwitchPacing.Click += delegate { if (!compactLock.Locked) ChangeMode(!mode.Weekly); };
            card.ReturnDashboard.Click += delegate { if (!compactLock.Locked) window.Close(); };
            window.PreviewKeyDown += (s, e) => {
                if (compactLock.Locked) { e.Handled = true; return; }
                if (e.Key == Key.Escape) { if (!e.IsRepeat) window.Close(); }
                else if (e.Key == Key.F5) Refresh();
                else if (e.Key == Key.Q && Keyboard.Modifiers == ModifierKeys.Control) Exit();
                else return;
                e.Handled = true;
            };
            window.Closing += delegate {
                cardPlacement.Save();
                opacity.SetCompact(window, false, false);
            };
            window.Closed += delegate {
                independent = null;
                cardPlacement = null;
                if (closing) return;
                view.ShowCompactCommand(false);
                if (!Window.IsVisible) Show(dashboard: true);
                else Draw();
            };
            view.ShowCompactCommand(true, mini);
            ApplyCompactLock();
            if (independent == null) return;
            Draw();
            window.ShowActivated = false;
            window.Show();
        }

        void SetCompact(bool compact, bool mini = false)
        {
            if (view.Layout.IsCompact == compact) return;
            // Restore the opaque surface before WPF changes the native frame.
            if (!compact) opacity.SetCompact(Window, false, false);
            var command = view.Layout.IsMini ? view.MiniMode : view.CompactMode;
            view.Layout.SetCompact(compact, mini);
            placement.SetCompact(compact, view.Layout.TextScale, mini);
            if (compact) ApplyCompactLock();
            else placement.SetAlwaysOnTop(stacking.AlwaysOnTop);
            placement.Save();
            Draw();
            if (!Locked) (view.Layout.IsCompact ? view.SwitchPacing : command).Focus();
        }

        void ChangeCompactLock(bool locked)
        {
            if (compactLock.Locked == locked) return;
            compactLock.Set(locked);
            view.ShowCompactLock(locked);
            if (view.Layout.IsCompact || independent != null) ApplyCompactLock();
            Draw();
        }

        void ApplyCompactLock()
        {
            var card = independent ?? view;
            bool locked = compactLock.Locked;
            // If the native layer fails, keep Settings reachable and show its error.
            if (!opacity.SetCompact(card.Window, true, locked) && locked)
            {
                if (independent != null) card.Window.Close();
                else SetCompact(false);
                return;
            }
            card.Layout.SetCompactInput(locked);
            (cardPlacement ?? placement).SetAlwaysOnTop(locked || stacking.AlwaysOnTop);
            menu.RaiseOpenMenus();
        }

        void ChangeRollover(object sender, RoutedEventArgs args)
        {
            if (!view.Rollover.IsVisible || view.Layout.IsCompact || mode.Weekly) return;
            bool enabled = view.Rollover.IsChecked == true;
            if (enabled == budget.Rollover) return;
            budget.SetRollover(enabled);
            Draw();
        }

        void ChangeMode(bool weekly)
        {
            if (mode.Weekly == weekly) return;
            mode.Set(weekly);
            view.SetMode(mode);
            if (independent != null) independent.SetMode(mode);
            Draw();
        }

        void EditReset()
        {
            var now = DateTimeOffset.Now;
            budget.ExpireReset(now);
            ResetDialog.Show(Window, Appearance, budget.ResetDefault(now), budget.CustomEnd.HasValue, input => {
                var edited = DateTimeOffset.Now;
                string problem = budget.SetReset(input, edited);
                if (problem == null) RedrawSchedule(edited);
                return problem;
            });
        }

        void EditAllowanceTime()
        {
            AllowanceDialog.Show(Window, Appearance, budget.AllowanceTime,
                budget.Last == null ? (DateTimeOffset?)null : budget.Last.Reset, SaveAllowanceTime);
        }

        bool SaveAllowanceTime(int? minutes)
        {
            var now = DateTimeOffset.Now;
            if (!budget.SetAllowanceTime(minutes, now)) return false;
            RedrawSchedule(now);
            return true;
        }

        void RedrawSchedule(DateTimeOffset now)
        {
            // Bring the next refresh forward for an earlier cutoff without
            // postponing any pending check or treating a cached value as fresh.
            var next = RefreshPolicy.Next(budget.Last, now, error != null);
            if (next < due) due = next;
            ScheduleTick();
            DrawAt(now);
        }

        void ChangeAlwaysOnTop(object sender, RoutedEventArgs args)
        {
            stacking.Set(view.AlwaysOnTop.IsChecked);
            placement.SetAlwaysOnTop(Locked || stacking.AlwaysOnTop);
            if (cardPlacement != null) cardPlacement.SetAlwaysOnTop(compactLock.Locked || stacking.AlwaysOnTop);
            menu.RaiseOpenMenus();
            view.ShowAlwaysOnTop(stacking.AlwaysOnTop);
            Draw();
        }

        void SyncStartup(bool? requested)
        {
            if (syncingStartup) return;
            syncingStartup = true;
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
            finally { syncingStartup = false; }
        }

        public void Start(bool trayOnly)
        {
            // Route menu accelerators and arrow keys through the WPF message loop.
            Forms.Integration.WindowsFormsHost.EnableWindowsFormsInterop();
            Appearance.Apply();
            TrayToolTip.Set(tray, new TrayHint(null, null, false, true));
            tray.Visible = true;
            SystemEvents.UserPreferenceChanged += PreferenceChanged;
            SystemEvents.DisplaySettingsChanged += DisplaysChanged;
            SystemEvents.PowerModeChanged += PowerChanged;
            SystemEvents.TimeChanged += ClockChanged;
            timer.Start();
            if (trayOnly) Refresh();
            else Show(dashboard: false);
        }

        void DisplaysChanged(object sender, EventArgs args)
        {
            PreferenceChanged(sender, args);
            Window.Dispatcher.BeginInvoke(new Action(() => {
                if (!closing && (menu.Visible || view.Settings.ContextMenu.IsOpen)) menu.RefreshMonitors();
            }));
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
            // Explicit Open and a second launch must reach Settings even without a tray.
            Show(dashboard: compactLock.Locked || (Window.IsVisible && view.Layout.IsCompact));
        }

        void Show(bool dashboard, bool activate = true)
        {
            if (closing) return;
            bool reopening = !Window.IsVisible && Window.IsLoaded;
            // Create the native handle while hidden so the first frame is already the widget.
            if (!Window.IsLoaded && placement.StartCompact && !view.Layout.IsCompact)
            {
                new System.Windows.Interop.WindowInteropHelper(Window).EnsureHandle();
                SetCompact(true, placement.StartMini);
            }
            // Changing WindowState while hidden can leave the native window minimized.
            // Restoring a hidden card from Snap must leave the tray menu in control.
            bool showActivated = Window.ShowActivated;
            if (!activate) Window.ShowActivated = false;
            try
            {
                Window.Show();
                if (Window.WindowState == WindowState.Minimized) Window.WindowState = WindowState.Normal;
            }
            finally { if (!activate) Window.ShowActivated = showActivated; }
            if (dashboard) SetCompact(false);
            if (reopening) placement.EnsureVisible();
            if (activate && !Locked)
            {
                Window.Activate();
                if (view.Layout.IsCompact) view.SwitchPacing.Focus();
            }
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
            budget.ExpireReset(now);
            refreshItem.Enabled = task == null;
            string warning = string.Join(" ", budget.Warning, budget.ResetWarning, placement.Warning, trayChoice.Warning,
                stacking.Warning, compactLock.Warning, forecast.Warning, ringRange.Warning,
                view.Layout.IsCompact ? null : opacity.Notice).Trim();
            if (!mode.Weekly) warning = string.Join(" ", warning, budget.TimeWarning, budget.RolloverWarning).Trim();
            var hint = view.Draw(budget.Last, now, task != null, error, warning, budget.AllowanceTime, budget.CustomEnd, ringRange.Points);
            view.ShowRollover(budget.Rollover);
            if (independent != null)
                independent.Draw(budget.Last, now, task != null, error, warning, budget.AllowanceTime, budget.CustomEnd, ringRange.Points);
            UpdateIcon();
            TrayToolTip.Set(tray, hint);
        }

        internal static string Alert(Plan previous, Plan plan, bool weekly)
        {
            return RefreshPolicy.Alert(previous, plan, weekly);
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
                string alert = Alert(previous, plan, mode.Weekly);
                if (alert != null && !Window.IsVisible && independent == null)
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
                    due = RefreshPolicy.Next(budget.Last, DateTimeOffset.Now, error != null);
                    ScheduleTick();
                    Draw();
                }
            }
        }

        internal void Exit()
        {
            closing = true;
            placement.Save();
            Application.Current.Shutdown();
        }

        public void Dispose()
        {
            closing = true;
            opacity.Flush();
            trayClick.Dispose();
            timer.Stop();
            SystemEvents.UserPreferenceChanged -= PreferenceChanged;
            SystemEvents.DisplaySettingsChanged -= DisplaysChanged;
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
