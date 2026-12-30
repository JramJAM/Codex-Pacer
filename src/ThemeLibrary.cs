// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
#if LINUX
using System.Runtime.InteropServices;
#endif
using Json = System.Collections.Generic.Dictionary<string, object>;

namespace Pacer
{
    internal sealed partial class ThemeCatalog
    {
        internal const int MaxBytes = ThemeJson.MaxBytes;
        const string SourceUrl = "https://github.com/JramJAM";
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        Collection defaults, personal;

        // Each snapshot retains its own metadata and exact input for conflict checks.
        // Missing files are empty. An unreadable file is never a writable empty library.
        sealed class Collection
        {
            internal readonly string FileName;
            internal string Original, Error;
            internal ThemeCatalog Data = new ThemeCatalog(new List<Theme>(), new Json());

            internal Collection(string path)
            {
                FileName = Path.GetFullPath(path);
            }

            internal string Read()
            {
                try
                {
                    RejectLink(Path.GetDirectoryName(FileName));
                    return ReadFile(FileName);
                }
                catch (FileNotFoundException) { return null; }
                catch (DirectoryNotFoundException) { return null; }
            }

            internal void Reload()
            {
                string raw = null;
                try
                {
                    raw = Read();
                    if (Error == null && raw == Original) return;
                    if (raw != null)
                    {
                        var parsed = Parse(raw, false);
                        if (parsed.Warning != null) throw new InvalidDataException();
                        Data = parsed;
                    }
                    else Data = new ThemeCatalog(new List<Theme>(), new Json());
                    Error = null;
                }
                catch (Exception error)
                {
                    if (!FileError(error)) throw;
                    Data = new ThemeCatalog(new List<Theme>(), new Json());
                    Error = "Cannot read " + Path.GetFileName(FileName) + ". Repair the file and reopen Color themes.";
                }
                Original = raw;
            }

            internal bool Current()
            {
                try { return Read() == Original; }
                catch (Exception error)
                {
                    // A still unreadable sibling cannot supply a new personal override.
                    if (!FileError(error)) throw;
                    return Error != null && Original == null;
                }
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
#if TEST
            // UI and catalog tests can edit only their disposable installation.
            string app = Path.Combine(directory, "app");
#elif LINUX
            string app = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..");
#else
            string app = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "app");
#endif
            var catalog = new ThemeCatalog(new List<Theme>(), new Json()) {
                defaults = new Collection(Path.Combine(app, "assets", "JAM Themes.json")),
                personal = new Collection(Path.Combine(directory, "User Themes.json"))
            };
            catalog.Reload();
            return catalog;
        }

        internal void Reload()
        {
            if (defaults == null) return;
            defaults.Reload();
            personal.Reload();
            ImportStatus = null;
            Merge();
        }

        void Merge()
        {
            var installed = defaults.Data;
            var user = personal.Data;
            var visible = installed.Themes.Select(t => user.Find(t.Id) ?? t).ToList();
            visible.AddRange(user.Themes.Where(t => installed.Find(t.Id) == null));
            Install(visible);
            metadata.Clear();
            foreach (var item in installed.metadata) metadata[item.Key] = item.Value;
            foreach (var item in user.metadata) metadata[item.Key] = item.Value;
            Warning = defaults.Error == null ? personal.Error : personal.Error == null ? defaults.Error :
                defaults.Error + " " + personal.Error;
        }

        internal bool IsPersonal(Theme theme)
        {
            return theme != null && personal.Data.Find(theme.Id) != null;
        }

        Collection Owner(Theme theme) { return IsPersonal(theme) ? personal : defaults; }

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
            if (personal.Error != null) return personal.Error;
            if (incoming.Warning != null) return incoming.Warning;
            if (incoming.Themes.Count == 0) return "This collection has no themes.";
            var next = new List<Theme>(personal.Data.Themes);
            foreach (var theme in incoming.Themes)
            {
                if (IsPersonal(theme)) continue;
                var shipped = defaults.Data.Find(theme.Id);
                if (shipped == null || !ThemeJson.Equivalent(theme.Source, shipped.Source)) next.Add(theme);
            }
            int added = next.Count - personal.Data.Themes.Count;
            int skipped = incoming.Themes.Count - added;
            if (added == 0) return "Skipped " + skipped + ". All themes are already in your library.";
            string error = Save(personal, next);
            if (error == null)
                ImportStatus = (added == 1 ? "Added 1 theme." : "Added " + added + " themes.") +
                    (skipped == 0 ? "" : " Skipped " + skipped + (skipped == 1 ? " existing ID." : " existing IDs."));
            return error;
        }

        public string Remove(string id)
        {
            var theme = Find(id);
            if (theme == null) return "Choose a theme in your library.";
            var owner = Owner(theme);
            return Save(owner, owner.Data.Themes.Where(t => t != theme).ToList());
        }

        string Document(IEnumerable<Theme> themes)
        {
            var root = new Json { { "Source", SourceUrl } };
            foreach (var pair in metadata) root.Add(pair.Key, pair.Value);
            root.Add("themes", themes.Select(t => t.Source).ToArray());
            string data = ThemeJson.Serialize(root);
            if (Utf8.GetByteCount(data) > MaxBytes) throw new InvalidDataException();
            return data;
        }

#if LINUX
        // Mono replaces the inode, so preserve Unix permissions explicitly.
        // Linux statx has the same layout on 32- and 64-bit architectures.
        [StructLayout(LayoutKind.Explicit, Size = 256)]
        struct FileStatus
        {
            [FieldOffset(28)] internal ushort Mode;
        }

        [DllImport("libc")]
        static extern int statx(int directory, string path, int flags, uint mask, out FileStatus status);
        [DllImport("libc")]
        static extern int chmod(string path, uint mode);
        [DllImport("libc")]
        static extern int access(string path, int mode);

        static void PreservePermissions(string file, string temp)
        {
            const int AtCurrentDirectory = -100, NoFollow = 0x100;
            const uint TypeAndMode = 3, PermissionBits = 0x1ff;
            FileStatus status;
            if (statx(AtCurrentDirectory, file, NoFollow, TypeAndMode, out status) != 0 ||
                (status.Mode & 0xf000) != 0x8000 || (status.Mode & 0x92) == 0 ||
                access(file, 2) != 0 || chmod(temp, status.Mode & PermissionBits) != 0)
                throw new UnauthorizedAccessException();
        }
#endif

        static string Stage(string path, string data)
        {
            string temp = Path.Combine(Path.GetDirectoryName(path), Path.GetRandomFileName());
            bool created = false;
            try
            {
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    created = true;
#if LINUX
                    if (chmod(temp, 0x180) != 0) throw new UnauthorizedAccessException(); // owner read/write
#endif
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

        string Save(Collection owner, List<Theme> next)
        {
            if (owner.Error != null) return owner.Error;
            string file = owner.FileName;
            string name = Path.GetFileName(file);
            try
            {
                string data = owner.Data.Document(next);
                var directory = Path.GetDirectoryName(file);
                if (owner == personal && owner.Original == null) Directory.CreateDirectory(directory);
                RejectLink(directory);
                string temp = Stage(file, data);
                try
                {
                    // Serialize the compare-and-replace step across Pacer processes.
                    // The empty guard exists only for the duration of this write.
                    using (new FileStream(file + ".lock", FileMode.CreateNew, FileAccess.Write,
                        FileShare.None, 1, FileOptions.DeleteOnClose))
                    {
                        if (owner == defaults && !personal.Current())
                            return "User Themes.json changed. Reopen Color themes before removing a theme.";
                        if (!owner.Current()) return name + " changed. Reopen Color themes before editing.";
                        if (owner.Original == null) File.Move(temp, file);
                        else
                        {
                            if ((File.GetAttributes(file) & FileAttributes.ReadOnly) != 0)
                                throw new UnauthorizedAccessException();
#if LINUX
                            PreservePermissions(file, temp);
#endif
                            File.Replace(temp, file, null);
                        }
                    }
                }
                finally { if (File.Exists(temp)) File.Delete(temp); }
                owner.Original = data;
                owner.Data.Install(next);
                Merge();
                return null;
            }
            catch (InvalidDataException) { return "The library exceeds the 16 MiB or nesting limit."; }
            catch (UnauthorizedAccessException)
            {
                return name + " or its folder is read-only. Allow writing there and reopen Color themes.";
            }
            catch (Exception error)
            {
                if (!FileError(error)) throw;
                return "Could not save " + name + ". Check permissions and reopen Color themes before editing.";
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

        internal static string DefaultFileName(Theme theme, bool single = false)
        {
            if (theme == null) return "Color themes.json";
            string stem = single && theme.PairedThemeId != null ? theme.Name + " " + theme.Mode : theme.Name;
            return SafeName(stem) ? stem + ".json" : "theme.json";
        }

        internal string Export(string path, Theme theme, bool separate, bool single = false)
        {
            var staged = new Dictionary<string, string>();
            int published = 0;
            try
            {
                if (theme != null && Find(theme.Id) != theme) return "Choose a current theme.";
                if (single && (theme == null || separate)) return "Choose one theme to export.";
                string target = Path.GetFullPath(path);
                var partner = single ? null : Partner(theme);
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
                        string.Equals(output.Key, personal.FileName, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(output.Key, defaults.FileName, StringComparison.OrdinalIgnoreCase))
                        return "Choose an unused file name or folder. Existing files are protected.";
                    var source = theme == null || (!separate && partner != null && Owner(theme) != Owner(partner))
                        ? this : Owner(output.Value.First()).Data;
                    staged.Add(output.Key, Stage(output.Key, source.Document(output.Value)));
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
