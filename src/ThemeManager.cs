// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using Microsoft.Win32;

namespace Pacer
{
    internal sealed class ThemeManager
    {
        internal readonly Window Window;
        readonly Appearance appearance;
        readonly Action<bool> refresh;
        readonly StackPanel list, confirm;
        readonly TextBlock status;
        readonly Button add;
        Theme pending;

        internal ThemeManager(Window owner, Appearance appearance, Action<bool> refresh)
        {
            this.appearance = appearance;
            this.refresh = refresh;
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("ThemeManager.xaml"))
                Window = (Window)XamlReader.Load(stream);
            Window.Owner = owner;
            Window.Resources.MergedDictionaries.Add(owner.Resources);
            list = (StackPanel)Window.FindName("List");
            confirm = (StackPanel)Window.FindName("Confirm");
            status = (TextBlock)Window.FindName("Status");
            add = (Button)Window.FindName("Import");
            add.Click += async delegate {
                var chooser = new OpenFileDialog { Title = "Add themes", Filter = "JSON files (*.json)|*.json" };
                if (chooser.ShowDialog(Window) == true) await Import(chooser.FileName);
            };
            ((Button)Window.FindName("Cancel")).Click += delegate { Reset(); };
            ((Button)Window.FindName("Remove")).Click += delegate {
                bool active = appearance.Active == pending;
                string error = appearance.Catalog.Remove(pending.Id);
                if (error == null) refresh(active);
                Reset(error ?? "Theme removed.");
            };
            Window.PreviewKeyDown += delegate(object sender, KeyEventArgs args) {
                if (args.Key == Key.Escape && pending != null) { args.Handled = true; Reset(); }
                if (args.Key == Key.Q && Keyboard.Modifiers == ModifierKeys.Control) Application.Current.Shutdown();
            };
            Window.SourceInitialized += delegate { Style(); };
            Window.Loaded += delegate { add.Focus(); };
            Reset(appearance.Catalog.Warning);
        }

        internal void Show()
        {
            appearance.Changed += Style;
            try { Window.ShowDialog(); }
            finally { appearance.Changed -= Style; }
        }

        void Style()
        {
            double scale = appearance.StyleDialog(Window);
            ((DockPanel)Window.FindName("Page")).LayoutTransform = new ScaleTransform(scale, scale);
            Window.MaxWidth = SystemParameters.WorkArea.Width;
            Window.MaxHeight = SystemParameters.WorkArea.Height;
            Window.MinWidth = Math.Min(Window.MaxWidth, 340 * scale);
            Window.MinHeight = Math.Min(Window.MaxHeight, 410 * scale);
            Window.Width = Math.Max(Window.Width, 480 * scale);
            Window.Height = Math.Max(Window.Height, 510 * scale);
        }

        internal async Task Import(string path)
        {
            list.IsEnabled = add.IsEnabled = false;
            status.Text = "Reading themes...";
            var incoming = await Task.Run(() => ThemeCatalog.ReadImport(path));
            if (!Window.IsVisible) return;
            int before = appearance.Catalog.Themes.Count;
            string error = appearance.Catalog.Import(incoming);
            if (error == null) refresh(false);
            int added = appearance.Catalog.Themes.Count - before;
            Reset(error ?? (added == 1 ? "Added 1 theme." : "Added " + added + " themes.") +
                (added < incoming.Themes.Count ? " Skipped existing IDs." : ""));
        }

        void Reset(string message = null)
        {
            pending = null;
            confirm.Visibility = Visibility.Collapsed;
            list.IsEnabled = add.IsEnabled = true;
            list.Children.Clear();
            foreach (var theme in appearance.Catalog.Themes)
            {
                var row = (FrameworkElement)((DataTemplate)Window.FindResource("ThemeRow")).LoadContent();
                row.DataContext = new { theme.Name, theme.Id, Action = "Remove " + theme.Name + " (" + theme.Id + ")" };
                var button = (Button)row.FindName("Request");
                button.Click += delegate { Confirm(theme); };
                list.Children.Add(row);
            }
            status.Text = message ?? (list.Children.Count == 0 ? "No themes added yet." : "");
            add.Focus();
        }

        void Confirm(Theme theme)
        {
            pending = theme;
            list.IsEnabled = add.IsEnabled = false;
            status.Text = "";
            ((TextBlock)Window.FindName("Prompt")).Text = "Remove " + theme.Name + " (" + theme.Id + ")?" +
                (theme == appearance.Active ? " Pacer will use System Default." : "");
            confirm.Visibility = Visibility.Visible;
            ((Button)Window.FindName("Cancel")).Focus();
        }
    }
}
