// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System;
using System.Globalization;
using System.IO;

namespace Pacer
{
    internal sealed class ModeChoice : SavedChoice
    {
        public bool Weekly { get { return Value; } }

        public ModeChoice(string directory) : base(Path.Combine(directory, "mode.txt"), "weekly", "daily",
            false, "mode", "Invalid saved mode. Using Daily Allowance. Switch modes to repair it.") { }
    }

    internal sealed class RolloverChoice : SavedChoice
    {
        internal bool Enabled { get { return Value; } }

        internal RolloverChoice(string directory) : base(Path.Combine(directory, "rollover.txt"), "on", "off",
            false, "Rollover Mode setting", "Invalid Rollover Mode setting. Using Off. Toggle + to repair it.") { }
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

    internal sealed class CompactLockChoice : SavedChoice
    {
        public bool Locked { get { return Value; } }

        public CompactLockChoice(string directory) : base(Path.Combine(directory, "compact-lock.txt"), "on", "off",
            false, "Mini and Compact lock", "Invalid Mini and Compact lock setting. Using Off. Toggle it in Settings to repair it.") { }
    }

    internal sealed class WeeklyRingRange : SavedPreference<int>
    {
        internal const int Default = 10;
        internal int Points { get { return Value; } }

        internal WeeklyRingRange(string directory)
            : base(Path.Combine(directory, "weekly-ring-range.txt"), Default, "weekly ring range",
                "Invalid weekly ring range. Using 10 points. Adjust Weekly Ring Range in Settings to repair it.",
                Parse, value => value.ToString(CultureInfo.InvariantCulture)) { }

        internal static bool TryParse(string text, out int points)
        {
            return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out points)
                && points >= 1 && points <= 100;
        }

        static int Parse(string text)
        {
            int points;
            if (!TryParse(text, out points)) throw new FormatException();
            return points;
        }

        internal void Select(int points)
        {
            if (points >= 1 && points <= 100 && (points != Value || Warning != null)) Set(points);
        }
    }

    internal sealed class ForecastInterval : SavedPreference<int>
    {
        internal static readonly System.Collections.ObjectModel.ReadOnlyCollection<int> Options =
            Array.AsReadOnly(new[] { 5, 15, 30, 60 });
        internal int Seconds { get { return Value; } }

        internal ForecastInterval(string directory)
            : base(Path.Combine(directory, "forecast-interval.txt"), 60, "forecast refresh interval",
                "Invalid forecast interval. Using 60 seconds. Choose Forecast refresh in Settings to repair it.",
                Parse, value => value.ToString(CultureInfo.InvariantCulture)) { }

        static int Parse(string text)
        {
            int value;
            if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value) ||
                !Options.Contains(value)) throw new FormatException();
            return value;
        }

        internal void Select(int seconds)
        {
            if (Options.Contains(seconds)) Set(seconds);
        }

        // The display interval never moves a usage check or an earlier cutoff.
        internal int Delay(DateTimeOffset now, DateTimeOffset due)
        {
            return (int)Math.Max(1, Math.Min(Seconds * 1000, Math.Ceiling((due - now).TotalMilliseconds)));
        }
    }

    // Each two-way preference has its own file and recovery copy.
    internal abstract class SavedChoice : SavedPreference<bool>
    {
        protected SavedChoice(string file, string enabled, string disabled, bool fallback, string name, string invalid)
            : base(file, fallback, name, invalid, saved => {
                if (saved == enabled) return true;
                if (saved == disabled) return false;
                throw new FormatException();
            }, value => value ? enabled : disabled) { }
    }

    internal abstract class SavedPreference<T>
    {
        readonly string file, name;
        readonly Func<string, T> parse;
        readonly Func<T, string> format;
        readonly int maxBytes;
        protected T Value { get; private set; }
        public string Warning { get; private set; }

        protected SavedPreference(string file, T fallback, string name, string invalid,
            Func<string, T> parse, Func<T, string> format, int maxBytes = 64)
        {
            this.file = file;
            this.name = name;
            this.parse = parse;
            this.format = format;
            this.maxBytes = maxBytes;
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

        T Read()
        {
            if (new FileInfo(file).Length > maxBytes) throw new FormatException();
            return parse(File.ReadAllText(file).Trim());
        }

        public void Set(T value)
        {
            if (!TrySave(value))
            {
                Value = value;
                Warning = "The " + name + " changed for this session only. Check folder permissions and retry.";
            }
        }

        protected bool TrySave(T value)
        {
            try
            {
                Save(value);
                Value = value;
                Warning = null;
                return true;
            }
            catch (Exception error)
            {
                if (!(error is IOException || error is UnauthorizedAccessException)) throw;
                return false;
            }
        }

        void Save(T value)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            string temporary = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temporary, format(value));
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
