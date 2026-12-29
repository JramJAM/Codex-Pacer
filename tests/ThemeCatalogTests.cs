// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System;
using System.IO;
using System.Linq;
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
            string saved = Path.Combine(directory, "color-themes.json");
            string single = Path.Combine(directory, "Single theme.json");
            var catalog = ThemeCatalog.Load(directory);
            Check(catalog.Warning == null && catalog.Themes.Count == 26 && File.Exists(saved), "fresh defaults");
            Check(catalog.Themes.Select(t => t.Name).Distinct().Count() == 13 &&
                catalog.Themes.All(t => catalog.Partner(t) != null && catalog.Partner(t).Dark != t.Dark &&
                    catalog.Partner(t).Name == t.Name && catalog.Partner(catalog.Partner(t)) == t), "13 complete pairs");
            Check(File.ReadAllBytes("assets/JAM Themes.json").SequenceEqual(
                new System.Text.UTF8Encoding(false).GetBytes(ThemeJson.Serialize(ThemeJson.Parse(
                    File.ReadAllText("assets/JAM Themes.json"))) + "\n")), "exact default asset round trip");
            Exports(catalog, directory);
            Upgrade(directory);
            var serializer = new JavaScriptSerializer();
            string fixture = File.ReadAllText("tests/themes.json");
            var source = (Json)serializer.DeserializeObject(fixture);
            var entries = (object[])source["themes"];
            File.WriteAllText(single, serializer.Serialize(entries[0]));
            Check(catalog.Import(single) == null && catalog.Themes.Count == 27, "single theme");
            Check(catalog.Import(single) != null && catalog.Themes.Count == 27, "duplicate");
            Check(catalog.Import("tests/themes.json") == null, "merge a collection");
            catalog = ThemeCatalog.Load(directory);
            Check(catalog.Find(null) == null && catalog.Warning == null, "system appearance is separate");
            Check(catalog.Themes.Count == 26 + entries.Length, "all entries retained");

            for (int i = 0; i < entries.Length; ++i)
            {
                var expected = (Json)entries[i];
                var theme = catalog.Themes[26 + i];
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
            Check(catalog.Remove("sample-1") == null &&
                ThemeCatalog.Load(directory).Themes.Count == 26 + entries.Length - 1, "remove and restart");
            Check(File.ReadAllText("tests/themes.json") == fixture && catalog.Import(single) == null,
                "preserve original and reimport");
            var reserved = (Json)serializer.DeserializeObject(File.ReadAllText(single));
            reserved["id"] = "DaRk";
            File.WriteAllText(single, serializer.Serialize(reserved));
            Check(catalog.Import(single) == null, "manual mode name as theme ID");
            var choice = new AppearanceChoice(directory);
            choice.Set(null, catalog.Find("dark"));
            var restored = new AppearanceChoice(directory);
            Check(restored.Dark == null && catalog.FromKey(restored.ThemeId).Id == "DaRk" &&
                catalog.FromKey("dark") == null && catalog.Remove("DaRk") == null, "mode and ID isolation");
            File.WriteAllText(single, "{");
            before = File.ReadAllText(saved);
            Check(catalog.Import(single) != null && File.ReadAllText(saved) == before, "invalid import");
            File.WriteAllText(saved, "damaged");
            Check(catalog.Remove(catalog.Themes[0].Id) != null && catalog.Themes.Count == 26 + entries.Length,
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
            extra["id"] = "SAMPLE-1";
            Check(parse().Themes.Count == 0, "ambiguous id");
            extra["id"] = "test-added-theme";
            var refs = (Json)extra["roles"];
            refs["primaryText"] = refs["surface"];
            Check(parse().Themes.Count == 2, "preserve authored colors for UI contrast fallback");
            refs["primaryText"] = "unknown";
            var partial = parse();
            Check(partial.Themes.Count == 0 && partial.Find("test-added-theme") == null &&
                partial.Warning != null, "broken reference");
            refs.Remove("primaryText");
            Check(parse().Themes.Count == 0, "missing role");
            extra["roles"] = ((Json)entries[0])["roles"];
            ((Json)extra["swatches"])["s1"] = "invalid";
            Check(parse().Themes.Count == 0, "invalid swatch");
            Console.WriteLine("Verified 13 paired defaults, library upgrades, exports, metadata and role mappings.");
        }

        static void Exports(ThemeCatalog catalog, string directory)
        {
            var dark = catalog.Themes.First(t => t.Name == "Sky" && t.Dark);
            string pair = Path.Combine(directory, ThemeCatalog.DefaultFileName(dark));
            Check(catalog.Export(pair, dark, false) == null, "combined export");
            var copy = ThemeCatalog.ReadImport(pair);
            Check(copy.Themes.Count == 2 && !copy.Themes[0].Dark && copy.Themes[1].Id == dark.Id &&
                copy.Partner(copy.Themes[1]) == copy.Themes[0], "combined order");
            string lightFile = Path.Combine(directory, "Sky Light.json");
            string darkFile = Path.Combine(directory, "Sky Dark.json");
            Check(catalog.Export(directory, dark, true) == null && ThemeCatalog.ReadImport(lightFile).Themes.Count == 1 &&
                ThemeCatalog.ReadImport(darkFile).Themes[0].PairedThemeId == catalog.Partner(dark).Id, "split export");
            Check(catalog.Export(pair, null, false) != null && ThemeCatalog.ReadImport(pair).Themes.Count == 2,
                "existing export protected");
            string cleared = Path.Combine(directory, "cleared");
            Directory.CreateDirectory(cleared);
            File.WriteAllText(Path.Combine(cleared, "color-themes.json"), "{\"jamDefaultThemes\":true,\"themes\":[]}");
            var blank = ThemeCatalog.Load(cleared);
            Check(blank.Themes.Count == 0 && blank.Import(darkFile) == null &&
                blank.Partner(blank.Themes[0]) == null && blank.Import(lightFile) == null &&
                blank.Partner(blank.Themes[0]) == blank.Themes[1], "restore pair by separate imports");
            Check(blank.Remove(dark.Id) == null && ThemeCatalog.Load(cleared).Themes.Count == 1,
                "keep partial pair on restart");
            foreach (string path in new[] { pair, lightFile, darkFile })
                Check(File.ReadAllText(path).Contains("\"Source\": \"https://github.com/JramJAM\"") &&
                    !File.ReadAllText(path).Contains("jamDefaultThemes"), "attribution without private markers");
        }

        static void Upgrade(string directory)
        {
            string profile = Path.Combine(directory, "upgrade");
            Directory.CreateDirectory(profile);
            string saved = Path.Combine(profile, "color-themes.json");
            string legacy = Path.Combine(profile, "themes.json");
            string oldChoice = Path.Combine(profile, "appearance.txt");
            string original = File.ReadAllText("tests/themes.json");
            File.WriteAllText(legacy, original);
            File.WriteAllText(oldChoice, "theme:sample-1");
            var migrated = ThemeCatalog.Load(profile);
            var defaults = ThemeCatalog.ReadImport("assets/JAM Themes.json");
            Check(migrated.Themes.Count == 26 && migrated.Themes.Select(t => ThemeJson.Serialize(t.Source))
                .SequenceEqual(defaults.Themes.Select(t => ThemeJson.Serialize(t.Source))) &&
                migrated.Find("sample-1") == null && new AppearanceChoice(profile).ThemeId == null,
                "replace legacy collection exactly once");
            var imported = migrated.Import("tests/themes.json");
            Check(imported == null && new AppearanceChoice(profile).ThemeId == null, "explicit reimport does not restore old ID");
            new AppearanceChoice(profile).Set(null, migrated.Find("sample-2"));
            string deleted = migrated.Themes[0].Id;
            Check(migrated.Remove(deleted) == null, "remove after migration");
            migrated = ThemeCatalog.Load(profile);
            Check(migrated.Themes.Count == 31 && migrated.Find(deleted) == null &&
                migrated.FromKey(new AppearanceChoice(profile).ThemeId) == migrated.Find("sample-2") &&
                File.ReadAllText(legacy) == original && File.ReadAllText(oldChoice) == "theme:sample-1",
                "second run keeps new imports, removals, selection and untouched legacy files");

            // A later upgrade of the new library preserves extension data and order.
            var prior = (Json)ThemeJson.Parse(File.ReadAllText("tests/themes.json"));
            var first = (Json)((object[])prior["themes"])[0];
            first["id"] = "Opaque / \u2605";
            first["pairedThemeId"] = "SAMPLE-2";
            prior["Source"] = "old writer";
            prior["source"] = "case sensitive";
            prior["extension"] = ThemeJson.Parse("{\"Source\":\"nested\",\"n\":123456789012345678901234567890}");
            first["extra"] = "/Date(1000)/";
            var bytes = ThemeJson.Serialize(prior);
            File.WriteAllText(saved, bytes);
            var upgraded = ThemeCatalog.Load(profile);
            Check(upgraded.Themes.Count == 32 && upgraded.Themes[0].Id == "Opaque / \u2605" &&
                upgraded.Partner(upgraded.Themes[0]) == null && File.ReadAllText(saved) == bytes,
                "upgrade retains order and ignores one-way link");
            new AppearanceChoice(profile).Set(null, upgraded.Themes[0]);
            var removed = upgraded.Themes[6];
            Check(upgraded.Remove(removed.Id) == null, "remove default");
            upgraded = ThemeCatalog.Load(profile);
            Check(upgraded.Themes.Count == 31 && upgraded.Find(removed.Id) == null &&
                upgraded.FromKey(new AppearanceChoice(profile).ThemeId) == upgraded.Themes[0], "upgrade choice and removal");
            string whole = Path.Combine(directory, "whole.json");
            string single = Path.Combine(directory, "unpaired.json");
            Check(upgraded.Export(whole, null, false) == null && ThemeCatalog.ReadImport(whole).Themes.Count == 31 &&
                upgraded.Export(single, upgraded.Themes[0], false) == null &&
                ThemeCatalog.ReadImport(single).Themes.Single().PairedThemeId == "SAMPLE-2", "whole and unpaired export");
            foreach (string path in new[] { saved, single, whole })
            {
                var data = File.ReadAllText(path);
                var root = (Json)ThemeJson.Parse(data);
                Check(Equals(root["Source"], "https://github.com/JramJAM") && Equals(root["source"], "case sensitive") &&
                    Equals(((Json)root["extension"])["Source"], "nested") && data.Contains("123456789012345678901234567890") &&
                    data.Contains("/Date(1000)/") && !data.Contains("schemaVersion") && !data.Contains("sourceOrder") &&
                    ThemeCatalog.ReadImport(path).Themes[0].ScrimOpacity == .45, "metadata and legacy normalization");
            }
            Check(upgraded.Import("assets/JAM Themes.json") == null && upgraded.ImportStatus.Contains("Skipped 25") &&
                ThemeCatalog.Load(profile).Themes.Count == 32, "restore missing defaults only");
            foreach (string malformed in new[] { "{\"themes\":[],\"them\\u0065s\":[]}", "{\"themes\":[],}",
                "{\"themes\":[],\"extra\":\"\\uD800\"}", "{\"themes\":[],\"schemaVersion\":2.0}" })
                Check(ThemeCatalog.Parse(malformed).Warning != null, "strict JSON and schema");
            foreach (string number in new[] { "-1e-1000", "1.00000000000000000001", "\"0.5\"", "null" })
            {
                first["scrimOpacity"] = ThemeJson.Parse(number);
                Check(ThemeCatalog.Parse(ThemeJson.Serialize(prior)).Warning != null, "opacity boundary");
            }
        }
    }
}
