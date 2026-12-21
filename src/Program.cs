// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows;

[assembly: AssemblyTitle("JAM Codex Pacer")]
[assembly: AssemblyProduct("JAM Codex Pacer")]

namespace Pacer
{
    internal static class Program
    {
        internal const string Title = "JAM Codex Pacer";
        [STAThread]
        static int Main(string[] args)
        {
            try
            {
                bool trayOnly = WindowsStartup.TrayOnly(args);
                bool first;
                using (var open = new EventWaitHandle(false, EventResetMode.AutoReset,
                    @"Local\JAM.CodexPacer.Show", out first))
                {
                    if (!first)
                    {
                        if (!trayOnly) open.Set();
                        return 0;
                    }
                    var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                    string directory = Path.Combine(Environment.GetFolderPath(
                        Environment.SpecialFolder.LocalApplicationData), Title);
                    using (var pacer = new Controller(new Budget(directory), CodexReader.Read, new WindowsStartup(),
                        new AppearanceChoice(directory), new ModeChoice(directory), directory))
                    {
                        var waiter = ThreadPool.RegisterWaitForSingleObject(open, delegate {
                            app.Dispatcher.BeginInvoke(new Action(pacer.Show));
                        }, null, Timeout.Infinite, false);
                        try
                        {
                            app.Startup += delegate { pacer.Start(trayOnly); };
                            return app.Run();
                        }
                        finally { waiter.Unregister(null); }
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("Pacer could not continue. Close other copies and reopen the app. If this persists, check your Windows installation.\n\n" +
                    ex.GetBaseException().GetType().Name, Title, MessageBoxButton.OK, MessageBoxImage.Error);
                return 1;
            }
        }
    }
}
