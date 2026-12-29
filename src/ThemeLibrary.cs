// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Json = System.Collections.Generic.Dictionary<string, object>;

namespace Pacer
{
    internal sealed partial class ThemeCatalog
    {
        internal const int MaxBytes = ThemeJson.MaxBytes;
        const string SourceUrl = "https://github.com/JramJAM";
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        string file, original, unavailable;

        static string DefaultPath
        {
            get
            {
#if TEST
                return Path.GetFullPath("assets/JAM Themes.json");
#elif LINUX
                return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "assets", "JAM Themes.json");
#else
                return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "app", "assets", "JAM Themes.json");
#endif
            }
        }

        static void RejectLink(string path)
        {
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Choose the actual theme file or folder.");
        }

        static string ReadFile(string path)
        {
            RejectLink(path);
            using (var input = File.OpenRead(path))
            {
                if (input.Length > MaxBytes) throw new InvalidDataException();
                // Retain any BOM for exact conflict detection.
                using (var reader = new StreamReader(input, Utf8, false)) return reader.ReadToEnd();
            }
        }

        static bool FileError(Exception error)
        {
            return error is IOException || error is UnauthorizedAccessException ||
                error is InvalidDataException || error is ArgumentException || error is NotSupportedException;
        }

        public static ThemeCatalog Load(string directory)
        {
            // This filename is the migration boundary. The retired themes.json stays
            // untouched and is never merged, including on the first upgrade.
            string path = Path.Combine(directory, "color-themes.json");
            string data = null;
            ThemeCatalog catalog;
            try
            {
                try { RejectLink(directory); data = ReadFile(path); }
                catch (FileNotFoundException) { }
                catch (DirectoryNotFoundException) { }
                catalog = data == null ? new ThemeCatalog(new List<Theme>(), new Json()) : Parse(data, false);
            }
            catch (Exception error)
            {
                if (!FileError(error)) throw;
                catalog = Unavailable;
            }
            catalog.file = path;
            catalog.original = data;
            if (catalog.Warning != null)
                catalog.Warning = catalog.unavailable = "Cannot read saved color themes. Check color-themes.json in Pacer's settings folder and restart.";
            else
            {
                try
                {
                    var bundled = Parse(ReadFile(DefaultPath), false);
                    if (bundled.Warning != null) throw new InvalidDataException();
                    catalog.LoadDefaults(bundled);
                    if (data == null)
                        catalog.Warning = catalog.Save(new List<Theme>(catalog.Themes));
                }
                catch (Exception error)
                {
                    if (!FileError(error)) throw;
                    catalog.Warning = "Cannot load JAM Themes.json. Check the app's assets folder.";
                }
            }
            return catalog;
        }

        // Older libraries used one boolean for the original eight pairs.
        static readonly HashSet<string> OriginalPairs = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "421d13b7-38d0-4e08-b97b-f294af775769", "a7e0b427-a8d4-4789-b13d-6c8d03b95538",
            "a78d259f-5bd6-4ca9-82b3-183eef0a9a59", "50b3d83d-70a6-4294-8146-8dc857085077",
            "1b20d85d-8dc3-43f0-b81d-f991de8fb5fa", "cccd55e3-ff66-431a-b4fc-3b2db445fba2",
            "7da8a904-a1a1-4498-a356-f21a5690cf60", "1b429d03-6650-4ae0-bd10-5139b67e1ce8"
        };

        void LoadDefaults(ThemeCatalog bundled)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var previous = Field(metadata, "jamDefaultThemes") as object[];
            if (previous != null) seen.UnionWith(previous.OfType<string>());
            else if (metadata.ContainsKey("jamDefaultThemes"))
            {
                bool cleared = !Themes.Any(t => bundled.Find(t.Id) != null);
                foreach (var t in bundled.Themes)
                    if (cleared || OriginalPairs.Contains(t.Id) || OriginalPairs.Contains(t.PairedThemeId) ||
                        Find(t.PairedThemeId) != null) seen.Add(t.Id);
            }

            // For an existing library, save newly offered IDs on the next edit.
            var installed = new List<Theme>(Themes);
            foreach (var theme in bundled.Themes)
                if (seen.Add(theme.Id) && Find(theme.Id) == null) installed.Add(theme);
            metadata["jamDefaultThemes"] = seen.OrderBy(id => id, StringComparer.OrdinalIgnoreCase).ToArray();
            Install(installed);
            if (metadata.ContainsKey("jamThemeNames")) return;
            foreach (var theme in Themes)
            {
                var shipped = bundled.Find(theme.Id);
                if (shipped == null) continue;
                if (!metadata.ContainsKey("jamThemeLinks") && theme.PairedThemeId == null && shipped.PairedThemeId != null)
                    theme.Source["pairedThemeId"] = theme.PairedThemeId = shipped.PairedThemeId;
                if (theme.Name == shipped.Name + " " + shipped.Mode)
                    theme.Source["name"] = theme.Name = shipped.Name;
            }
            metadata["jamThemeLinks"] = metadata["jamThemeNames"] = true;
        }

        internal static ThemeCatalog ReadImport(string path)
        {
            try { return Parse(ReadFile(path)); }
            catch (Exception error)
            {
                if (!FileError(error)) throw;
                var failed = Unavailable;
                failed.Warning = "Choose a readable JSON file no larger than 16 MiB.";
                return failed;
            }
        }

        public string Import(string path) { return Import(ReadImport(path)); }

        internal string Import(ThemeCatalog incoming)
        {
            ImportStatus = null;
            if (unavailable != null) return unavailable;
            if (incoming.Warning != null) return incoming.Warning;
            if (incoming.Themes.Count == 0) return "This collection has no themes.";
            var combined = new List<Theme>(Themes);
            combined.AddRange(incoming.Themes.Where(t => Find(t.Id) == null));
            int added = combined.Count - Themes.Count;
            int skipped = incoming.Themes.Count - added;
            if (added == 0) return "Skipped " + skipped + ". All theme IDs are already in your library.";
            string error = Save(combined);
            if (error == null)
                ImportStatus = (added == 1 ? "Added 1 theme." : "Added " + added + " themes.") +
                    (skipped == 0 ? "" : " Skipped " + skipped + (skipped == 1 ? " existing ID." : " existing IDs."));
            return error;
        }

        public string Remove(string id)
        {
            var theme = Find(id);
            if (theme == null) return "Choose a theme in your library.";
            var remaining = new List<Theme>(Themes);
            remaining.Remove(theme);
            return Save(remaining);
        }

        string Document(IEnumerable<Theme> themes, bool local)
        {
            var root = new Json { { "Source", SourceUrl } };
            foreach (var pair in metadata)
                if (local || (pair.Key != "jamDefaultThemes" && pair.Key != "jamThemeLinks" && pair.Key != "jamThemeNames"))
                    root.Add(pair.Key, pair.Value);
            root.Add("themes", themes.Select(t => t.Source).ToArray());
            string data = ThemeJson.Serialize(root);
            if (Utf8.GetByteCount(data) > MaxBytes) throw new InvalidDataException();
            return data;
        }

        static string Stage(string path, string data)
        {
            string temp = Path.Combine(Path.GetDirectoryName(path), Path.GetRandomFileName());
            bool created = false;
            try
            {
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    created = true;
                    byte[] bytes = Utf8.GetBytes(data);
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush(true);
                }
                return temp;
            }
            catch
            {
                if (created) File.Delete(temp);
                throw;
            }
        }

        string Save(List<Theme> next)
        {
            if (unavailable != null) return unavailable;
            try
            {
                string data = Document(next, true);
                var directory = Path.GetDirectoryName(file);
                Directory.CreateDirectory(directory);
                RejectLink(directory);
                string temp = Stage(file, data);
                try
                {
                    if (original == null) File.Move(temp, file);
                    else
                    {
                        if (ReadFile(file) != original) return "The theme library changed. Restart Pacer and try again.";
                        if ((File.GetAttributes(file) & FileAttributes.ReadOnly) != 0) throw new UnauthorizedAccessException();
                        File.Replace(temp, file, null);
                    }
                }
                finally { if (File.Exists(temp)) File.Delete(temp); }
                original = data;
                Install(next);
                return null;
            }
            catch (InvalidDataException) { return "The library exceeds the 16 MiB or nesting limit."; }
            catch (Exception error)
            {
                if (!FileError(error)) throw;
                return "Could not save themes. Check your settings folder permissions and try again.";
            }
        }

        static bool SafeName(string name)
        {
            if (string.IsNullOrWhiteSpace(name) || name.Length > 250 ||
                name.Any(c => c < ' ' || "<>:\"/\\|?*".Contains(c))) return false;
#if LINUX
            if (Utf8.GetByteCount(name) > 250) return false;
#endif
            string stem = name.Split('.')[0].TrimEnd(' ').ToUpperInvariant();
            return !new[] { "CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$" }.Contains(stem) &&
                !(stem.Length == 4 && (stem.StartsWith("COM") || stem.StartsWith("LPT")) &&
                    "123456789\u00b9\u00b2\u00b3".Contains(stem[3]));
        }

        internal static string DefaultFileName(Theme theme)
        {
            return theme == null ? "Color themes.json" : SafeName(theme.Name) ? theme.Name + ".json" : "theme.json";
        }

        internal string Export(string path, Theme theme, bool separate)
        {
            var staged = new Dictionary<string, string>();
            int published = 0;
            try
            {
                if (unavailable != null) return unavailable;
                string target = Path.GetFullPath(path);
                var partner = Partner(theme);
                var outputs = new Dictionary<string, IEnumerable<Theme>>(StringComparer.OrdinalIgnoreCase);
                if (separate)
                {
                    if (partner == null) return "Choose a linked light and dark theme.";
                    RejectLink(target);
                    bool shared = string.Equals(theme.Name, partner.Name, StringComparison.OrdinalIgnoreCase);
                    foreach (var item in new[] { theme, partner })
                    {
                        string stem = shared ? item.Name + " " + item.Mode : item.Name;
                        if (!SafeName(stem)) return "Choose a combined export and enter a valid file name.";
                        outputs.Add(Path.Combine(target, stem + ".json"), new[] { item });
                    }
                }
                else if (theme == null) outputs.Add(target, Themes);
                else if (partner == null) outputs.Add(target, new[] { theme });
                else outputs.Add(target, theme.Dark ? new[] { partner, theme } : new[] { theme, partner });

                foreach (var output in outputs)
                {
                    if (File.Exists(output.Key) || Directory.Exists(output.Key) ||
                        string.Equals(output.Key, Path.GetFullPath(file), StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(output.Key, Path.GetFullPath(DefaultPath), StringComparison.OrdinalIgnoreCase))
                        return "Choose an unused file name or folder. Existing files are protected.";
                    staged.Add(output.Key, Stage(output.Key, Document(output.Value, false)));
                }
                foreach (var output in staged)
                {
                    File.Move(output.Value, output.Key);
                    published++;
                }
                return null;
            }
            catch (Exception error)
            {
                if (!FileError(error)) throw;
                return (published == 0 ? "" : "Exported one file. ") +
                    "Could not finish exporting. Check the location and the 16 MiB file limit.";
            }
            finally
            {
                foreach (string temp in staged.Values)
                    try { if (File.Exists(temp)) File.Delete(temp); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
            }
        }
    }
}
