// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System;
using System.IO;

namespace Pacer
{
    internal static class AppearanceChoiceTests
    {
        static void Check(bool condition, string step)
        {
            if (!condition) throw new Exception("Appearance preference failed at " + step);
        }

        public static void Run()
        {
            string directory = Path.Combine(Path.GetTempPath(), "Pacer appearance " + Guid.NewGuid().ToString("N"));
            string file = Path.Combine(directory, "appearance-v2.txt");
            try
            {
                var choice = new AppearanceChoice(directory);
                Check(choice.Dark == null && choice.Warning == null && !File.Exists(file), "first run");
                foreach (bool? dark in new bool?[] { true, false, null })
                {
                    choice.Set(dark);
                    Check(choice.Dark == dark && choice.Warning == null, "save");
                    choice = new AppearanceChoice(directory);
                    Check(choice.Dark == dark && choice.Warning == null, "restart");
                }

                var upgrade = Path.Combine(directory, "legacy");
                Directory.CreateDirectory(upgrade);
                var old = Path.Combine(upgrade, "appearance.txt");
                File.WriteAllText(old, "dark");
                Check(new AppearanceChoice(upgrade).Dark == true && File.ReadAllText(old) == "dark", "legacy manual mode");
                new AppearanceChoice(upgrade).Set(null);
                Check(new AppearanceChoice(upgrade).Dark == null && File.ReadAllText(old) == "dark", "one-time migration");

                File.WriteAllText(file, "invalid");
                choice = new AppearanceChoice(directory);
                Check(choice.Dark == null && choice.Warning != null, "invalid setting");
                choice.Set(true);
                string[] backups = Directory.GetFiles(directory, "*.damaged");
                Check(backups.Length == 1 && File.ReadAllText(backups[0]) == "invalid", "preserve original");
                Check(choice.Warning == null && new AppearanceChoice(directory).Dark == true, "repair");

                using (File.Open(file, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    choice.Set(false);
                    Check(choice.Dark == false && choice.Warning != null, "in-session change");
                    Check(new AppearanceChoice(directory).Dark == true, "last good setting");
                }
                choice.Set(false);
                Check(choice.Warning == null && new AppearanceChoice(directory).Dark == false, "retry");
                Check(Directory.GetFiles(directory).Length == 2, "cleanup");
            }
            finally
            {
                if (Directory.Exists(directory)) Directory.Delete(directory, true);
            }
        }
    }
}
