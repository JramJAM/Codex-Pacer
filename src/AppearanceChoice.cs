// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System;
using System.IO;

namespace Pacer
{
    internal sealed class AppearanceChoice
    {
        readonly string file;
        internal string Folder { get { return Path.GetDirectoryName(file); } }
        public string ThemeId { get; private set; }
        public bool? Dark { get; private set; }
        public string Warning { get; private set; }

        public AppearanceChoice(string directory)
        {
            file = Path.Combine(directory, "appearance-v2.txt");
            try
            {
                string legacy = Path.Combine(directory, "appearance.txt");
                if (!File.Exists(file) && File.Exists(legacy))
                {
                    // Retire all previous palette IDs, even those reused by a new
                    // import. Only native light/dark preferences survive migration.
                    string old = new FileInfo(legacy).Length <= 160 ? File.ReadAllText(legacy).Trim() : "";
                    Set(old == "light" ? false : old == "dark" ? true : (bool?)null);
                    return;
                }
                string value = Read();
                if (value.StartsWith("theme:", StringComparison.Ordinal)) ThemeId = Theme.PreferenceKey(value.Substring(6));
                else if (value != "system") Dark = value == "dark";
            }
            catch (FormatException)
            {
                Warning = "Invalid appearance setting. Choose a mode to repair it.";
            }
            catch (Exception error)
            {
                if (!(error is IOException || error is UnauthorizedAccessException)) throw;
                Warning = "Cannot read the saved appearance. Check folder permissions.";
            }
        }

        string Read()
        {
            try
            {
                if (new FileInfo(file).Length > ThemeCatalog.MaxBytes + 6) throw new FormatException();
                string value = File.ReadAllText(file).Trim();
                if (value == "dark" || value == "light" || value == "system" ||
                    (value.StartsWith("theme:", StringComparison.Ordinal) && value.Length > 6 &&
                     !char.IsWhiteSpace(value[6])))
                    return value;
                throw new FormatException();
            }
            catch (FileNotFoundException) { return "system"; }
            catch (DirectoryNotFoundException) { return "system"; }
        }

        public void Set(bool? dark, Theme theme = null)
        {
            ThemeId = theme == null ? null : theme.Key;
            Dark = theme == null ? dark : null;
            try
            {
                Save(theme);
                Warning = null;
            }
            catch (Exception error)
            {
                if (!(error is IOException || error is UnauthorizedAccessException)) throw;
                Warning = "Appearance changed for this session only. Check folder permissions.";
            }
        }

        void Save(Theme theme)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            string temporary = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temporary, ThemeId != null ? "theme:" + theme.Id :
                    Dark == null ? "system" : Dark.Value ? "dark" : "light");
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
