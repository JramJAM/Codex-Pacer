using System;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Web.Script.Serialization;
using System.Windows.Media;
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
            return (Color)ColorConverter.ConvertFromString((string)hex);
        }

        public static void Run()
        {
            var catalog = ThemeCatalog.Load();
            Check(catalog.Warning == null && catalog.Themes.Count > 0, "load embedded collection");
            Check(ReferenceEquals(catalog, ThemeCatalog.Load()), "single load");
            Check(catalog.Find(null) == null, "system appearance is separate");

            var serializer = new JavaScriptSerializer();
            Json source;
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(ThemeCatalog.Resource))
            using (var reader = new StreamReader(stream))
                source = (Json)serializer.DeserializeObject(reader.ReadToEnd());
            var entries = (object[])source["themes"];
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(ThemeCatalog.Resource))
            using (var sha = SHA256.Create())
            {
                string hash = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
                Check(File.ReadAllText("tests/catalog.sha256") == hash + "\n", "approved embedded catalog");
            }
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

            // Derive fixtures in memory so tests never maintain another copy of a palette.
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
