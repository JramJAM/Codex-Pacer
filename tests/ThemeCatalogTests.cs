// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System;
using System.IO;
using System.Web.Script.Serialization;
#if LINUX
using Color = System.Drawing.Color;
#else
using System.Windows.Media;
#endif
using Json = System.Collections.Generic.Dictionary<string, object>;

namespace Pacer
{
    internal static class ThemeCatalogTests
    {
        static void Check(bool ok, string step)
        {
            if (!ok) throw new Exception("Theme catalog failed at " + step);
        }

        static Color ColorOf(object hex)
        {
#if LINUX
            return Color.FromArgb(unchecked((int)0xff000000) | Convert.ToInt32(((string)hex).Substring(1), 16));
#else
            return (Color)ColorConverter.ConvertFromString((string)hex);
#endif
        }

        public static void Run()
        {
            string directory = Path.Combine(Path.GetTempPath(), "Pacer themes " + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try { Exercise(directory); }
            finally { Directory.Delete(directory, true); }
        }

        static void Exercise(string directory)
        {
            string saved = Path.Combine(directory, "themes.json");
            string single = Path.Combine(directory, "Single theme.json");
            var catalog = ThemeCatalog.Load(directory);
            Check(catalog.Warning == null && catalog.Themes.Count == 0 && !File.Exists(saved), "empty library");
            var serializer = new JavaScriptSerializer();
            string fixture = File.ReadAllText("tests/themes.json");
            var source = (Json)serializer.DeserializeObject(fixture);
            var entries = (object[])source["themes"];
            File.WriteAllText(single, serializer.Serialize(entries[0]));
            Check(catalog.Import(single) == null && catalog.Themes.Count == 1, "single theme");
            Check(catalog.Import(single) != null && catalog.Themes.Count == 1, "duplicate");
            Check(catalog.Import("tests/themes.json") == null, "merge a collection");
            catalog = ThemeCatalog.Load(directory);
            Check(catalog.Find(null) == null && catalog.Warning == null, "system appearance is separate");
            Check(catalog.Themes.Count == entries.Length, "all entries retained");

            for (int i = 0; i < entries.Length; ++i)
            {
                var expected = (Json)entries[i];
                var theme = catalog.Themes[i];
                Check(theme.Id == (string)expected["id"] && theme.Name == (string)expected["name"] &&
                    theme.Description == (string)expected["description"], "metadata and order");
                Check(theme.Dark == Equals(expected["appearance"], "dark"), "appearance");
                Check(catalog.Find(theme.Id) == theme, "lookup");
                var palette = (Json)expected["swatches"];
                Check(theme.Swatches.Length == palette.Count, "palette size");
                for (int j = 0; j < theme.Swatches.Length; ++j)
                    Check(theme.Swatches[j] == ColorOf(palette["s" + (j + 1)]), "exact swatch");
                var roles = (Json)expected["roles"];
                Check(theme.Roles.Count == roles.Count, "role count");
                foreach (var pair in roles)
                    Check(theme.Roles[pair.Key] == ColorOf(palette[(string)pair.Value]), "mapping " + pair.Key);
            }

            foreach (var bad in new[] { null, "", "{", "[]", "{}", "{\"schemaVersion\":2,\"themes\":[null]}" })
            {
                var failed = ThemeCatalog.Parse(bad);
                Check(failed.Themes.Count == 0 && failed.Warning != null, "malformed collection fallback");
            }

            string before = File.ReadAllText(saved);
            Check(catalog.Remove("system") != null && File.ReadAllText(saved) == before, "protect system");
            Check(catalog.Remove(catalog.Themes[0].Id) == null &&
                ThemeCatalog.Load(directory).Themes.Count == entries.Length - 1, "remove and restart");
            Check(File.ReadAllText("tests/themes.json") == fixture && catalog.Import(single) == null,
                "preserve original and reimport");
            var reserved = (Json)serializer.DeserializeObject(File.ReadAllText(single));
            reserved["id"] = "DaRk";
            File.WriteAllText(single, serializer.Serialize(reserved));
            Check(catalog.Import(single) != null, "reserved ID");
            File.WriteAllText(single, "{");
            before = File.ReadAllText(saved);
            Check(catalog.Import(single) != null && File.ReadAllText(saved) == before, "invalid import");
            File.WriteAllText(saved, "damaged");
            Check(catalog.Remove(catalog.Themes[0].Id) != null && catalog.Themes.Count == entries.Length,
                "external change preserved on failed save");
            catalog = ThemeCatalog.Load(directory);
            Check(catalog.Warning != null && catalog.Import("tests/themes.json") != null &&
                File.ReadAllText(saved) == "damaged", "preserve damaged library");
            File.Delete(saved);
            catalog = ThemeCatalog.Load(directory);
            Check(catalog.Import("tests/themes.json") == null, "recover after moving damaged file");

            var extra = (Json)serializer.DeserializeObject(serializer.Serialize(entries[0]));
            extra["id"] = "test-added-theme";
            source["themes"] = new[] { entries[0], extra };
            Func<ThemeCatalog> parse = () => ThemeCatalog.Parse(serializer.Serialize(source));
            Check(parse().Themes.Count == 2, "dynamic addition");
            extra["id"] = catalog.Themes[0].Id;
            Check(parse().Themes.Count == 0, "ambiguous id");
            extra["id"] = "test-added-theme";
            var refs = (Json)extra["roles"];
            refs["primaryText"] = refs["surface"];
            Check(parse().Themes.Count == 1, "unreadable text");
            refs["primaryText"] = "unknown";
            var partial = parse();
            Check(partial.Themes.Count == 1 && partial.Find("test-added-theme") == null &&
                partial.Warning != null, "broken reference");
            refs.Remove("primaryText");
            Check(parse().Themes.Count == 1, "missing role");
            extra["roles"] = ((Json)entries[0])["roles"];
            ((Json)extra["swatches"])["s1"] = "invalid";
            Check(parse().Themes.Count == 1, "invalid swatch");
            Console.WriteLine("Verified all " + entries.Length + " theme palettes, role mappings and fallback.");
        }
    }
}
