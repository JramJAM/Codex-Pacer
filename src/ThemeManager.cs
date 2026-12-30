// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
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
        readonly Button add, export, close;
        bool reading;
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
            close = (Button)Window.FindName("Close");
            close.Click += delegate { Window.Close(); };
            export = (Button)Window.FindName("ExportAll");
            export.Click += delegate { ChooseExport(null, false); };
            Window.Closing += (sender, args) => { if (reading) args.Cancel = true; };
            add.Click += async delegate {
                var chooser = new OpenFileDialog { Title = "Add themes", Filter = "JSON files (*.json)|*.json" };
                if (chooser.ShowDialog(Window) == true) await Import(chooser.FileName);
            };
            ((Button)Window.FindName("Cancel")).Click += delegate { Reset(); };
            ((Button)Window.FindName("Remove")).Click += delegate {
                bool active = appearance.Active == pending;
                string error = appearance.Catalog.Remove(pending.Id);
                if (error == null) refresh(active);
                Reset(error ?? (active ? "Theme removed. Restored System Default." : "Theme removed."));
            };
            Window.PreviewKeyDown += delegate(object sender, KeyEventArgs args) {
                if (args.Key == Key.Escape)
                {
                    args.Handled = true;
                    if (pending != null) Reset();
                    else Window.Close();
                }
                if (args.Key == Key.Q && Keyboard.Modifiers == ModifierKeys.Control) Application.Current.Shutdown();
            };
            Window.SourceInitialized += delegate { Style(); };
            Window.Loaded += delegate { add.Focus(); };
            Reset(appearance.Catalog.Warning);
        }

        internal void Show()
        {
            appearance.Changed += Style;
            try { appearance.ShowDialog(Window); }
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
            if (reading || pending != null) return;
            reading = true;
            list.IsEnabled = add.IsEnabled = export.IsEnabled = close.IsEnabled = false;
            status.Text = "Reading themes…";
            try
            {
                var incoming = await Task.Run(() => ThemeCatalog.ReadImport(path));
                if (!Window.IsVisible) return;
                string error = appearance.Import(incoming);
                if (error == null) refresh(false);
                Reset(error ?? appearance.Catalog.ImportStatus);
            }
            finally { reading = false; }
        }

        sealed class FolderOwner : System.Windows.Forms.IWin32Window
        {
            public IntPtr Handle { get; set; }
        }

        void ChooseExport(Theme theme, bool separate, bool single = false)
        {
            string path;
            if (separate)
            {
                using (var folder = new System.Windows.Forms.FolderBrowserDialog {
                    Description = "Export light and dark separately" })
                {
                    var owner = new FolderOwner { Handle = new WindowInteropHelper(Window).Handle };
                    if (folder.ShowDialog(owner) != System.Windows.Forms.DialogResult.OK) return;
                    path = folder.SelectedPath;
                }
            }
            else
            {
                var dialog = new SaveFileDialog {
                    Title = theme == null ? "Export whole collection" :
                        single || appearance.Catalog.Partner(theme) == null ? "Export theme" : "Export light and dark together",
                    Filter = "JSON files (*.json)|*.json", DefaultExt = ".json",
                    FileName = theme == null ? "Pacer themes.json" : ThemeCatalog.DefaultFileName(theme, single),
                    // Export creates new files only. Do not promise an overwrite in the dialog.
                    OverwritePrompt = false
                };
                if (dialog.ShowDialog(Window) != true) return;
                path = dialog.FileName;
            }
            Export(path, theme, separate, single);
        }

        internal void Export(string path, Theme theme, bool separate, bool single = false)
        {
            status.Text = appearance.Catalog.Export(path, theme, separate, single) ??
                (theme == null ? "Exported whole collection." : separate ? "Exported two files." : "Exported theme.");
            status.ToolTip = status.Text;
        }

        void ConfigureExport(FrameworkElement row, Theme theme)
        {
            var button = (Button)row.FindName("Export");
            var menu = new ContextMenu();
            menu.Resources.MergedDictionaries.Add(Window.Resources);
            row.ContextMenu = menu;
            var one = new MenuItem { Header = "Export theme…" };
            one.Click += delegate { ChooseExport(theme, false, true); };
            menu.Items.Add(one);
            if (appearance.Catalog.Partner(theme) == null)
            {
                button.Click += delegate { ChooseExport(theme, false, true); };
                return;
            }
            var together = new MenuItem { Header = "Export light and dark together…" };
            together.Click += delegate { ChooseExport(theme, false); };
            menu.Items.Add(together);
            var separate = new MenuItem { Header = "Export light and dark separately…" };
            separate.Click += delegate { ChooseExport(theme, true); };
            menu.Items.Add(separate);
            button.Click += delegate {
                menu.PlacementTarget = button;
                menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
                menu.IsOpen = true;
                one.Focus();
            };
        }

        void Reset(string message = null)
        {
            pending = null;
            confirm.Visibility = Visibility.Collapsed;
            list.IsEnabled = add.IsEnabled = close.IsEnabled = true;
            export.IsEnabled = appearance.Catalog.Themes.Count > 0;
            list.Children.Clear();
            foreach (var theme in appearance.Catalog.Themes.OrderBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase))
            {
                var row = (FrameworkElement)((DataTemplate)Window.FindResource("ThemeRow")).LoadContent();
                string label = theme.Name + ", " + theme.Mode + " (" + theme.Id + ")";
                row.DataContext = new { theme.Name, Id = theme.Mode + " · " + theme.Id,
                    Action = "Remove " + label, ExportAction = "Export " + label };
                ConfigureExport(row, theme);
                var button = (Button)row.FindName("Request");
                button.Click += delegate { Confirm(theme); };
                list.Children.Add(row);
            }
            status.Text = message ?? (list.Children.Count == 0 ? "No themes added yet." : "");
            status.ToolTip = status.Text;
            if (Window.IsLoaded) add.Focus();
        }

        void Confirm(Theme theme)
        {
            pending = theme;
            list.IsEnabled = add.IsEnabled = export.IsEnabled = false;
            status.Text = "";
            var prompt = (TextBlock)Window.FindName("Prompt");
            string file = appearance.Catalog.IsPersonal(theme) ? "User Themes.json" : "JAM Themes.json";
            prompt.Text = "Remove “" + theme.Name + "” (" + theme.Mode + ") from " + file + "?" +
                (theme == appearance.Active ? " This will restore System Default." : "");
            prompt.ToolTip = prompt.Text;
            confirm.Visibility = Visibility.Visible;
            ((Button)Window.FindName("Cancel")).Focus();
        }
    }
}
