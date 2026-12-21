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
            file = Path.Combine(directory, "appearance.txt");
            try
            {
                string value = Read();
                if (value.StartsWith("theme:", StringComparison.Ordinal)) ThemeId = value.Substring(6);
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
                if (new FileInfo(file).Length > 160) throw new FormatException();
                string value = File.ReadAllText(file).Trim();
                if (value == "dark" || value == "light" || value == "system" ||
                    System.Text.RegularExpressions.Regex.IsMatch(value, @"^theme:[A-Za-z0-9_-]{1,128}$"))
                    return value;
                throw new FormatException();
            }
            catch (FileNotFoundException) { return "system"; }
            catch (DirectoryNotFoundException) { return "system"; }
        }

        public void Set(bool? dark, Theme theme = null)
        {
            ThemeId = theme == null ? null : theme.Id;
            Dark = theme == null ? dark : null;
            try
            {
                Save();
                Warning = null;
            }
            catch (Exception error)
            {
                if (!(error is IOException || error is UnauthorizedAccessException)) throw;
                Warning = "Appearance changed for this session only. Check folder permissions.";
            }
        }

        void Save()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            string temporary = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temporary, ThemeId != null ? "theme:" + ThemeId :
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
