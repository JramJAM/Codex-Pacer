// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System;
using System.IO;
using Rectangle = System.Drawing.Rectangle;

namespace Pacer
{
    // Both files use the existing versioned geometry format. The last flag means
    // maximized for window.txt and open as a widget for widget.txt. Only an
    // active primary Mini appends a view marker to the original format.
    internal sealed class PlacementFile
    {
        readonly string file, name;
        internal bool StartMini { get; private set; }
        internal string Baseline { private get; set; }
        internal string Warning { get; private set; }

        internal PlacementFile(string directory, string name)
        {
            this.name = name;
            file = Path.Combine(directory, name + ".txt");
        }

        internal Rectangle Load(out bool flag)
        {
            try
            {
                bool mini;
                var bounds = Read(out flag, out mini);
                StartMini = mini;
                Baseline = WindowPlacement.Encode(bounds, flag) + (mini ? "|mini" : "");
                return bounds;
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
            catch (FormatException)
            {
                Warning = "Invalid " + name + " settings. " + (name == "widget" ?
                    "Open Mini or Compact to save a new position." :
                    "Move the window to save a new position.");
            }
            catch (Exception ex)
            {
                if (!(ex is IOException || ex is UnauthorizedAccessException)) throw;
                Warning = "Cannot read the saved " + name + " position. Check folder permissions.";
            }
            flag = false;
            return Rectangle.Empty;
        }

        Rectangle Read(out bool flag, out bool mini)
        {
            if (new FileInfo(file).Length > 128) throw new FormatException();
            string value = File.ReadAllText(file).Trim();
            mini = name == "widget" && value.EndsWith("|1|mini", StringComparison.Ordinal);
            if (mini) value = value.Substring(0, value.Length - "|mini".Length);
            return WindowPlacement.Decode(value, out flag);
        }

        internal void Save(string value)
        {
            if (value == null || value == Baseline) return;
            try
            {
                Write(value);
                Baseline = value;
                Warning = null;
            }
            catch (Exception ex)
            {
                if (!(ex is IOException || ex is UnauthorizedAccessException)) throw;
                Warning = "Cannot save the " + name + " position. Check folder permissions.";
            }
        }

        void Write(string value)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            string temporary = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temporary, value);
                if (File.Exists(file))
                {
                    string backup = null;
                    bool ignored, mini;
                    try { Read(out ignored, out mini); }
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
