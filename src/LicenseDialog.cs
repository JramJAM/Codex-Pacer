// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;

namespace Pacer
{
    internal static class LicenseDialog
    {
        internal static Window Create(Window owner, Appearance appearance)
        {
            var assembly = Assembly.GetExecutingAssembly();
            Window dialog;
            using (var stream = assembly.GetManifestResourceStream("LicenseDialog.xaml"))
                dialog = (Window)XamlReader.Load(stream);
            dialog.Owner = owner;
            dialog.Title = Program.Title + " — License";
            dialog.Resources.MergedDictionaries.Add(owner.Resources);
            var text = (TextBox)dialog.FindName("LicenseText");
            using (var reader = new StreamReader(assembly.GetManifestResourceStream("LICENSE")))
                text.Text = reader.ReadToEnd();
            var heading = (TextBlock)dialog.FindName("Heading");
            Action apply = delegate {
                double scale = appearance.StyleDialog(dialog);
                dialog.FontSize = 14 * scale;
                heading.FontSize = 22 * scale;
            };
            dialog.SourceInitialized += delegate { apply(); };
            appearance.Changed += apply;
            dialog.Closed += delegate { appearance.Changed -= apply; };
            dialog.PreviewKeyDown += (s, e) => {
                if (e.Key == Key.Escape) { e.Handled = true; dialog.Close(); }
            };
            var close = (Button)dialog.FindName("Dismiss");
            close.Click += delegate { dialog.Close(); };
            dialog.Loaded += delegate { text.ScrollToHome(); close.Focus(); };
            return dialog;
        }
    }
}
