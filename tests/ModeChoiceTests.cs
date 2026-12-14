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
            }
            finally
            {
                if (Directory.Exists(directory)) Directory.Delete(directory, true);
            }
        }
    }
}
