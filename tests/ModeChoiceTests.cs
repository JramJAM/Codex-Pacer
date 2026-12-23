// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System;
using System.IO;

namespace Pacer
{
    internal static class ModeChoiceTests
    {
        static void Check(bool ok, string step)
        {
            if (!ok) throw new Exception("Pacing mode preference failed at " + step);
        }

        internal static void Run()
        {
            string directory = Path.Combine(Path.GetTempPath(), "Pacer mode " + Guid.NewGuid().ToString("N"));
            string file = Path.Combine(directory, "mode.txt");
            try
            {
                var mode = new ModeChoice(directory);
                Check(!mode.Weekly && mode.Warning == null && !File.Exists(file), "first run");
                Directory.CreateDirectory(directory);
                string budget = Path.Combine(directory, "budget.txt");
                string appearance = Path.Combine(directory, "appearance.txt");
                File.WriteAllText(budget, "sample budget");
                File.WriteAllText(appearance, "dark");
                foreach (bool weekly in new[] { true, false })
                {
                    mode.Set(weekly);
                    Check(mode.Weekly == weekly && mode.Warning == null, "switch");
                    mode = new ModeChoice(directory);
                    Check(mode.Weekly == weekly && mode.Warning == null, "restart");
                }

                File.WriteAllText(file, "invalid");
                mode = new ModeChoice(directory);
                Check(!mode.Weekly && mode.Warning != null && File.ReadAllText(file) == "invalid", "fallback");
                mode.Set(true);
                string[] backups = Directory.GetFiles(directory, "mode.txt.*.damaged");
                Check(backups.Length == 1 && File.ReadAllText(backups[0]) == "invalid", "preserve original");
                Check(mode.Warning == null && new ModeChoice(directory).Weekly, "repair");

                using (File.Open(file, FileMode.Open, FileAccess.Read, FileShare.None))
                {
                    var blocked = new ModeChoice(directory);
                    Check(!blocked.Weekly && blocked.Warning != null, "unreadable setting");
                }
                using (File.Open(file, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    mode.Set(false);
                    Check(!mode.Weekly && mode.Warning != null, "session only");
                    Check(new ModeChoice(directory).Weekly, "retain last saved mode");
                }
                mode.Set(false);
                Check(mode.Warning == null && !new ModeChoice(directory).Weekly, "retry");
                Check(File.ReadAllText(budget) == "sample budget" && File.ReadAllText(appearance) == "dark",
                    "independent settings");
                Check(Directory.GetFiles(directory).Length == 4, "temporary file cleanup");

                string trayFile = Path.Combine(directory, "tray-icon.txt");
                Check(new TrayIconChoice(directory).ShowPoints && !File.Exists(trayFile), "default to points");
                File.WriteAllText(trayFile, "invalid");
                var tray = new TrayIconChoice(directory);
                Check(tray.ShowPoints && tray.Warning != null, "invalid tray choice");
                tray.Set(false);
                string[] damaged = Directory.GetFiles(directory, "tray-icon.txt.*.damaged");
                Check(damaged.Length == 1 && File.ReadAllText(damaged[0]) == "invalid" &&
                    !new TrayIconChoice(directory).ShowPoints, "recover damaged tray choice");
                using (File.Open(trayFile, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    tray.Set(true);
                    Check(tray.ShowPoints && tray.Warning != null && !new TrayIconChoice(directory).ShowPoints,
                        "failed write keeps previous tray choice");
                }
                tray.Set(true);
                Check(tray.Warning == null && new TrayIconChoice(directory).ShowPoints &&
                    File.ReadAllText(file) == "daily", "tray retry independent of mode");

                string topFile = Path.Combine(directory, "always-on-top.txt");
                Check(!new AlwaysOnTopChoice(directory).AlwaysOnTop && !File.Exists(topFile), "default off");
                File.WriteAllText(topFile, "invalid");
                var top = new AlwaysOnTopChoice(directory);
                Check(!top.AlwaysOnTop && top.Warning != null, "invalid Always on top defaults off");
                top.Set(true);
                Check(new AlwaysOnTopChoice(directory).AlwaysOnTop &&
                    Directory.GetFiles(directory, "always-on-top.txt.*.damaged").Length == 1, "repair Always on top");

                string lockFile = Path.Combine(directory, "compact-lock.txt");
                Check(!new CompactLockChoice(directory).Locked && !File.Exists(lockFile), "default unlocked");
                File.WriteAllText(lockFile, "damaged");
                var compactLock = new CompactLockChoice(directory);
                Check(!compactLock.Locked && compactLock.Warning != null, "damaged lock defaults off");
                compactLock.Set(true);
                Check(new CompactLockChoice(directory).Locked &&
                    Directory.GetFiles(directory, "compact-lock.txt.*.damaged").Length == 1, "repair lock");
                using (File.Open(lockFile, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    compactLock.Set(false);
                    Check(!compactLock.Locked && compactLock.Warning != null && new CompactLockChoice(directory).Locked,
                        "unlock for session even if save fails");
                }
            }
            finally
            {
                if (Directory.Exists(directory)) Directory.Delete(directory, true);
            }
        }
    }
}
