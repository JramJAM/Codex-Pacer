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
            try
            {
                Exercise(directory);
                IndependentFiles(Path.Combine(directory, "independent"));
                Ownership(Path.Combine(directory, "ownership"));
                Exports(Path.Combine(directory, "exports"));
                Metadata(Path.Combine(directory, "metadata"));
                Console.WriteLine("Verified independent theme files, replacement, ownership, exports, metadata and role mappings.");
            }
            finally { Directory.Delete(directory, true); }
        }

        static void Exercise(string directory)
        {
            string saved = Path.Combine(directory, "User Themes.json");
            string single = Path.Combine(directory, "Single theme.json");
            var catalog = ThemeCatalog.Load(directory);
            Check(catalog.Themes.Count == 0 && !File.Exists(saved), "no implicit defaults");
            Check(File.ReadAllBytes("assets/JAM Themes.json").SequenceEqual(
                new System.Text.UTF8Encoding(false).GetBytes(ThemeJson.Serialize(ThemeJson.Parse(
                    File.ReadAllText("assets/JAM Themes.json"))) + "\n")), "exact default asset round trip");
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
                var theme = catalog.Find((string)expected["id"]);
                Check(theme.Id == (string)expected["id"] && theme.Name == (string)expected["name"] &&
                    theme.Description == (string)expected["description"], "metadata by ID");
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
                ThemeCatalog.Load(directory).Themes.Count == entries.Length - 1, "remove and restart");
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
                catalog.FromKey("dark") == null && catalog.Remove("DaRk") == null &&
                catalog.FromKey(restored.ThemeId) == null, "mode isolation and missing theme fallback");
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
        }

        static string Bundle(string directory)
        {
            string assets = Path.Combine(directory, "app", "assets");
            Directory.CreateDirectory(assets);
            return Path.Combine(assets, "JAM Themes.json");
        }

        static Json Sample(string id)
        {
            var fixture = (Json)ThemeJson.Parse(File.ReadAllText("tests/themes.json"));
            var theme = (Json)((object[])fixture["themes"])[0];
            theme["id"] = id;
            theme["name"] = "Sample " + id;
            return theme;
        }

        static string Collection(params Json[] themes)
        {
            return ThemeJson.Serialize(new Json { { "Source", "prior writer" }, { "themes", themes } });
        }

        static Json Written(string file, int count)
        {
            var data = File.ReadAllText(file);
            var root = (Json)ThemeJson.Parse(data);
            Check(Equals(root["Source"], "https://github.com/JramJAM") && !data.Contains("jamDefaultThemes") &&
                !data.Contains("jamThemeNames") && !data.Contains("jamThemeLinks"), "attribution without history");
            var read = ThemeCatalog.ReadImport(file);
            Check(read.Warning == null && read.Themes.Count == count, "valid output " + Path.GetFileName(file));
            return root;
        }

        static void IndependentFiles(string directory)
        {
            string jam = Bundle(directory);
            string personal = Path.Combine(directory, "User Themes.json");
            string incoming = Path.Combine(directory, "incoming.json");
            string legacy = File.ReadAllText("tests/themes.json");
            string[] retired = { Path.Combine(directory, "themes.json"), Path.Combine(directory, "color-themes.json") };
            foreach (string file in retired) File.WriteAllText(file, legacy);
            string oldChoice = Path.Combine(directory, "appearance.txt");
            File.WriteAllText(oldChoice, "theme:sample-1");
            var defaults = Enumerable.Range(1, 10).Select(i => Sample("default-" + i)).ToArray();
            string original = Collection(defaults);
            File.WriteAllText(jam, original);
            var catalog = ThemeCatalog.Load(directory);
            Check(catalog.Warning == null && catalog.Themes.Count == 10 && catalog.Find("sample-1") == null &&
                !File.Exists(personal) && new AppearanceChoice(directory).ThemeId == null, "ignore legacy files");
            File.WriteAllText(incoming, "{");
            Check(catalog.Import(incoming) != null && catalog.Import(jam) != null &&
                !File.Exists(personal), "no personal file for invalid or identical imports");
            Check(catalog.Export(personal, null, false) != null && !File.Exists(personal), "protect absent personal file");
            File.WriteAllText(incoming, Collection(defaults[0], Sample("mine"), Sample("second"), Sample("third")));
            Check(catalog.Import(incoming) == null && catalog.ImportStatus.Contains("Skipped 1") &&
                catalog.Themes.Count == 13 && File.ReadAllText(jam) == original, "ten installed plus three personal");
            Written(personal, 3);
            string saved = File.ReadAllText(personal);
            new AppearanceChoice(directory).Set(null, catalog.Find("mine"));
            Check(catalog.Remove("default-1") == null && catalog.Remove("default-2") == null, "delete two defaults");
            Written(jam, 8);
            catalog = ThemeCatalog.Load(directory);
            Check(catalog.Themes.Count == 11 && catalog.Find("default-1") == null &&
                catalog.Find("default-2") == null && saved == File.ReadAllText(personal), "only defaults changed");

            File.WriteAllText(jam, Collection(Sample("a"), Sample("b"), Sample("c"), Sample("d")));
            catalog.Reload();
            Check(catalog.Themes.Count == 7 && catalog.Find("default-3") == null && catalog.Find("d") != null &&
                catalog.FromKey(new AppearanceChoice(directory).ThemeId).Id == "mine", "replace ten with four");
            var renamed = Sample("a");
            renamed["name"] = "Revised";
            ((Json)renamed["swatches"])["s4"] = "#ABCDEF";
            ((Json)renamed["roles"])["primaryText"] = "s4";
            File.WriteAllText(jam, Collection(renamed));
            catalog.Reload();
            Check(catalog.Find("a").Name == "Revised" && catalog.Find("a").Roles["primaryText"] == ColorOf("#ABCDEF"),
                "same ID reflects new name, role and color");
            File.WriteAllText(jam, original);
            catalog.Reload();
            Check(catalog.Themes.Count == 13 && catalog.Find("default-1") != null && catalog.Find("default-2") != null &&
                catalog.Find("a") == null && saved == File.ReadAllText(personal), "restore deleted defaults by file replacement");
            foreach (string value in new[] { Collection(), "{", null })
            {
                if (value == null) File.Delete(jam);
                else File.WriteAllText(jam, value);
                catalog.Reload();
                Check(catalog.Themes.Count == 3 && catalog.FromKey(new AppearanceChoice(directory).ThemeId).Id == "mine" &&
                    saved == File.ReadAllText(personal), "personal choice survives empty, damaged or missing defaults");
                Check(value == "{" ? catalog.Warning != null : catalog.Warning == null, "independent default warning");
                File.WriteAllText(incoming, Collection(Sample("new")));
                Check(catalog.Import(incoming) == null && catalog.Remove("new") == null &&
                    (value == null ? !File.Exists(jam) : File.ReadAllText(jam) == value), "edit personal independently");
            }
            Check(catalog.Export(jam, null, false) != null && !File.Exists(jam), "never regenerate missing defaults");
            foreach (string file in retired) Check(File.ReadAllText(file) == legacy, "retired library untouched");
            Check(File.ReadAllText(oldChoice) == "theme:sample-1", "retired appearance untouched");
        }

        static void Ownership(string directory)
        {
            string jam = Bundle(directory);
            string personal = Path.Combine(directory, "User Themes.json");
            string incoming = Path.Combine(directory, "incoming.json");
            string original = Collection(Sample("shared"));
            File.WriteAllText(jam, original);
            var first = ThemeCatalog.Load(directory);
            var stale = ThemeCatalog.Load(directory);
            var replacement = Sample("SHARED");
            replacement["name"] = "Personal";
            var other = Sample("distinct");
            other["name"] = "Personal";
            File.WriteAllText(incoming, Collection(replacement, other));
            Check(first.Import(incoming) == null && first.Themes.Count == 2 && first.Find("shared").Id == "SHARED" &&
                first.IsPersonal(first.Find("shared")) && first.Themes.All(t => t.Name == "Personal"),
                "personal ID wins case insensitively and duplicate names are allowed");
            string saved = File.ReadAllText(personal);
            Check(first.Import(jam) != null && stale.Remove("shared") != null && stale.Import("tests/themes.json") != null &&
                File.ReadAllText(jam) == original && File.ReadAllText(personal) == saved, "stale ownership and first creation");
            stale.Reload();
            Check(first.Remove("SHARED") == null && !first.IsPersonal(first.Find("shared")) &&
                first.Find("shared").Name == "Sample shared" && File.ReadAllText(jam) == original, "uncover installed theme");
            Check(stale.Remove("distinct") != null && ThemeCatalog.ReadImport(personal).Themes.Single().Id == "distinct",
                "stale personal writer");
            foreach (var file in new[] { jam, personal })
            {
                var before = File.ReadAllText(file);
                var attributes = File.GetAttributes(file);
                File.SetAttributes(file, attributes | FileAttributes.ReadOnly);
                try
                {
                    Check(first.Remove(file == jam ? "shared" : "distinct") != null && first.Themes.Count == 2 &&
                        File.ReadAllText(file) == before, "read-only source protected");
                }
                finally { File.SetAttributes(file, attributes); }
            }
            Check(first.Remove("distinct") == null, "remove last personal");
            Written(personal, 0);
            File.WriteAllText(personal, "damaged");
            first.Reload();
            stale.Reload();
            Check(first.Warning != null && first.Themes.Count == 1 && first.Import(incoming) != null &&
                first.Remove("shared") == null && File.ReadAllText(personal) == "damaged", "edit healthy defaults only");
            Check(stale.Remove("shared") != null, "stale installed writer");
            Written(jam, 0);
            File.Delete(personal);
            first.Reload();
            Check(first.Themes.Count == 0 && first.Warning == null && !File.Exists(personal), "empty stays empty");
        }

        static void Exports(string directory)
        {
            string jam = Bundle(directory);
            string personal = Path.Combine(directory, "User Themes.json");
            var light = Sample("day");
            var night = Sample("night");
            light["name"] = night["name"] = "Sky";
            light["pairedThemeId"] = "NIGHT";
            night["pairedThemeId"] = "day";
            night["appearance"] = "dark";
            File.WriteAllText(jam, ThemeJson.Serialize(new Json { { "installed", true }, { "themes", new[] { light } } }));
            File.WriteAllText(personal, ThemeJson.Serialize(new Json { { "personal", true },
                { "themes", new[] { night, Sample("third") } } }));
            var catalog = ThemeCatalog.Load(directory);
            var dark = catalog.Find("night");
            Check(catalog.Partner(dark) == catalog.Find("day") && catalog.Partner(catalog.Find("day")) == dark,
                "cross-source pair");
            string pair = Path.Combine(directory, ThemeCatalog.DefaultFileName(dark));
            string whole = Path.Combine(directory, "whole.json");
            string single = Path.Combine(directory, "one.json");
            string lightFile = Path.Combine(directory, "Sky Light.json");
            string darkFile = Path.Combine(directory, "Sky Dark.json");
            Check(catalog.Export(pair, dark, false) == null && catalog.Export(whole, null, false) == null &&
                catalog.Export(single, dark, false, true) == null && catalog.Export(directory, dark, true) == null,
                "combined, collection, single and split exports");
            var copy = ThemeCatalog.ReadImport(pair);
            Check(copy.Themes.Count == 2 && !copy.Themes[0].Dark && copy.Themes[1].Id == dark.Id &&
                copy.Partner(copy.Themes[1]) == copy.Themes[0], "combined order");
            foreach (var data in new[] { Written(pair, 2), Written(whole, 3) })
                Check(data.ContainsKey("installed") && data.ContainsKey("personal"), "combined extension data");
            foreach (string path in new[] { single, darkFile, lightFile })
            {
                var data = Written(path, 1);
                bool day = path == lightFile;
                Check(data.ContainsKey("installed") == day && data.ContainsKey("personal") != day &&
                    ThemeCatalog.ReadImport(path).Themes.Single().Id == (day ? "day" : "night"), "owner data");
            }
            Check(catalog.Export(pair, null, false) != null && ThemeCatalog.ReadImport(pair).Themes.Count == 2,
                "existing export protected");
            string cleared = Path.Combine(directory, "cleared");
            Directory.CreateDirectory(cleared);
            var blank = ThemeCatalog.Load(cleared);
            Check(blank.Themes.Count == 0 && blank.Import(darkFile) == null &&
                blank.Partner(blank.Find("night")) == null && blank.Import(lightFile) == null &&
                blank.Partner(blank.Find("night")) == blank.Find("day"), "restore pair by separate imports");
            Check(blank.Remove(dark.Id) == null && ThemeCatalog.Load(cleared).Themes.Count == 1,
                "keep partial pair on restart");
        }

        static void Metadata(string directory)
        {
            Directory.CreateDirectory(directory);
            string saved = Path.Combine(directory, "User Themes.json");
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
            var catalog = ThemeCatalog.Load(directory);
            var opaque = catalog.Find("Opaque / \u2605");
            Check(opaque != null && catalog.Partner(opaque) == null && File.ReadAllText(saved) == bytes,
                "ignore one-way link without rewriting");
            new AppearanceChoice(directory).Set(null, opaque);
            Check(catalog.Remove("sample-2") == null, "edit personal metadata fixture");
            catalog = ThemeCatalog.Load(directory);
            opaque = catalog.Find("Opaque / \u2605");
            Check(opaque != null && catalog.FromKey(new AppearanceChoice(directory).ThemeId) == opaque, "opaque ID selection");
            string whole = Path.Combine(directory, "whole.json");
            string single = Path.Combine(directory, "unpaired.json");
            Check(catalog.Export(whole, null, false) == null && catalog.Export(single, opaque, false) == null &&
                ThemeCatalog.ReadImport(single).Themes.Single().PairedThemeId == "SAMPLE-2", "whole and unpaired export");
            foreach (string path in new[] { saved, single, whole })
            {
                var data = File.ReadAllText(path);
                var root = Written(path, path == single ? 1 : ((object[])prior["themes"]).Length - 1);
                Check(Equals(root["source"], "case sensitive") && Equals(((Json)root["extension"])["Source"], "nested") &&
                    data.Contains("123456789012345678901234567890") && data.Contains("/Date(1000)/") &&
                    !data.Contains("schemaVersion") && !data.Contains("sourceOrder") &&
                    ThemeCatalog.ReadImport(path).Find(opaque.Id).ScrimOpacity == .45, "metadata and legacy normalization");
            }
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
