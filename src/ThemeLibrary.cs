// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace Pacer
{
    internal sealed partial class ThemeCatalog
    {
        const int MaxBytes = 2 * 1024 * 1024;
        string file, original;

        static string ReadFile(string path)
        {
            using (var input = File.OpenRead(path))
            {
                if (input.Length > MaxBytes) throw new InvalidDataException();
                using (var reader = new StreamReader(input, new UTF8Encoding(false, true)))
                    return reader.ReadToEnd();
            }
        }

        static bool FileError(Exception error)
        {
            return error is IOException || error is UnauthorizedAccessException ||
                error is InvalidDataException || error is ArgumentException || error is NotSupportedException;
        }

        public static ThemeCatalog Load(string directory)
        {
            string path = Path.Combine(directory, "themes.json");
            string data = null;
            ThemeCatalog catalog;
            try
            {
                try { data = ReadFile(path); }
                catch (FileNotFoundException) { }
                catch (DirectoryNotFoundException) { }
                catalog = data == null ? new ThemeCatalog(new List<Theme>(), 0) : Parse(data);
            }
            catch (Exception error)
            {
                if (!FileError(error)) throw;
                catalog = Unavailable;
            }
            if (catalog.Warning != null)
                catalog.Warning = "Could not load all saved themes. Check themes.json in Pacer's settings folder, then restart.";
            catalog.file = path;
            catalog.original = data;
            return catalog;
        }

        internal static ThemeCatalog ReadImport(string path)
        {
            try { return Parse(ReadFile(path)); }
            catch (Exception error)
            {
                if (!FileError(error)) throw;
                var failed = Unavailable;
                failed.Warning = "Choose a readable JSON file no larger than 2 MiB.";
                return failed;
            }
        }

        public string Import(string path) { return Import(ReadImport(path)); }

        internal string Import(ThemeCatalog incoming)
        {
            if (incoming.Warning != null) return incoming.Warning;
            if (incoming.Themes.Count == 0) return "This collection has no themes.";
            var ids = new HashSet<string>(Themes.Select(t => t.Id), StringComparer.OrdinalIgnoreCase);
            var combined = new List<Theme>(Themes);
            combined.AddRange(incoming.Themes.Where(t => !ids.Contains(t.Id)));
            return combined.Count == Themes.Count ? "These theme IDs are already in your library." : Save(combined);
        }

        public string Remove(string id)
        {
            var theme = Find(id);
            if (theme == null) return "Choose an imported theme to remove.";
            var remaining = new List<Theme>(Themes);
            remaining.Remove(theme);
            return Save(remaining);
        }

        string Save(List<Theme> next)
        {
            // Never drop unreadable entries or overwrite a library edited outside this session.
            if (Warning != null) return Warning;
            string temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                var data = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(new {
                    schemaVersion = 2, collectionVersion = "2.0.0", themes = next.Select(t => t.Source).ToArray()
                });
                if (Encoding.UTF8.GetByteCount(data) > MaxBytes)
                    return "The theme library would exceed 2 MiB. Choose a smaller collection.";
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                try
                {
                    File.WriteAllText(temp, data);
                    if (original == null) File.Move(temp, file);
                    else
                    {
                        if (ReadFile(file) != original) return "The theme library changed. Restart Pacer and try again.";
                        File.Replace(temp, file, null);
                    }
                }
                finally { if (File.Exists(temp)) File.Delete(temp); }
                original = data;
                Themes = next.AsReadOnly();
                return null;
            }
            catch (Exception error)
            {
                if (!FileError(error)) throw;
                return "Could not save themes. Check your settings folder permissions and try again.";
            }
        }
    }
}
