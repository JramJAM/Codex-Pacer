using System;
using System.IO;

namespace Pacer
{
    internal sealed class ModeChoice : SavedChoice
    {
        public bool Weekly { get { return Value; } }

        public ModeChoice(string directory) : base(Path.Combine(directory, "mode.txt"), "weekly", "daily",
            false, "mode", "Invalid saved mode. Using Daily Allowance. Switch modes to repair it.") { }
    }

    internal sealed class TrayIconChoice : SavedChoice
    {
        public bool ShowPoints { get { return Value; } }

        public TrayIconChoice(string directory) : base(Path.Combine(directory, "tray-icon.txt"), "points", "clock",
            true, "tray icon", "Invalid tray setting. Showing points. Change the tray icon to repair it.") { }
    }

    internal sealed class AlwaysOnTopChoice : SavedChoice
    {
        public bool AlwaysOnTop { get { return Value; } }

        public AlwaysOnTopChoice(string directory) : base(Path.Combine(directory, "always-on-top.txt"), "on", "off",
            false, "Always on top setting", "Invalid Always on top setting. Using Off. Toggle it in Settings to repair it.") { }
    }

    // Each two-way preference has its own file and recovery copy.
    internal abstract class SavedChoice
    {
        readonly string file, enabled, disabled, name;
        protected bool Value { get; private set; }
        public string Warning { get; private set; }

        protected SavedChoice(string file, string enabled, string disabled, bool fallback, string name, string invalid)
        {
            this.file = file;
            this.enabled = enabled;
            this.disabled = disabled;
            this.name = name;
            Value = fallback;
            try { Value = Read(); }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
            catch (FormatException) { Warning = invalid; }
            catch (Exception error)
            {
                if (!(error is IOException || error is UnauthorizedAccessException)) throw;
                Warning = "Cannot read the saved " + name + ". Check folder permissions and try again.";
            }
        }

        bool Read()
        {
            if (new FileInfo(file).Length > 64) throw new FormatException();
            string saved = File.ReadAllText(file).Trim();
            if (saved == enabled) return true;
            if (saved == disabled) return false;
            throw new FormatException();
        }

        public void Set(bool value)
        {
            Value = value;
            try
            {
                Save();
                Warning = null;
            }
            catch (Exception error)
            {
                if (!(error is IOException || error is UnauthorizedAccessException)) throw;
                Warning = "The " + name + " changed for this session only. Check folder permissions and retry.";
            }
        }

        void Save()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            string temporary = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temporary, Value ? enabled : disabled);
                if (File.Exists(file))
                {
                    string backup = null;
                    try { Read(); }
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
