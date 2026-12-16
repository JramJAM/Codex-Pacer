using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
#if LINUX
using Color = System.Drawing.Color;
#else
using System.Windows.Media;
#endif
using Json = System.Collections.Generic.Dictionary<string, object>;

namespace Pacer
{
    internal sealed class Theme
    {
        public string Id, Name, Description;
        public bool Dark;
        public Color[] Swatches;
        public Dictionary<string, Color> Roles;
    }

    internal sealed class ThemeCatalog
    {
        static double Linear(byte channel)
        {
            double c = channel / 255.0;
            return c <= .04045 ? c / 12.92 : Math.Pow((c + .055) / 1.055, 2.4);
        }

        internal static double Luminance(Color color)
        {
            return .2126 * Linear(color.R) + .7152 * Linear(color.G) + .0722 * Linear(color.B);
        }

        internal static double Contrast(Color a, Color b)
        {
            double ratio = (Luminance(a) + .05) / (Luminance(b) + .05);
            return Math.Max(ratio, 1 / ratio);
        }

        internal const string Resource = "modern-color-schemes.json";
        static readonly Lazy<ThemeCatalog> Bundled = new Lazy<ThemeCatalog>(ReadResource);
        static readonly ThemeCatalog Unavailable = new ThemeCatalog(new List<Theme>(), 0);

        // Schema requirements only. Every mapping and color comes from the collection.
        static readonly string[] RequiredRoles = (
            "appBackground navigationBackground surface alternateSurface elevatedSurface " +
            "primaryText secondaryText navigationText disabledText decorativeBorder controlBorder " +
            "selectedBorder focusIndicator navigationFocus primaryAction onPrimaryAction " +
            "primaryHover onPrimaryHover primaryPressed onPrimaryPressed secondaryAction " +
            "onSecondaryAction inputBackground inputText placeholder inputBorder selectedBackground " +
            "selectedForeground linkText linkHover modalScrim graphicAccent successBackground " +
            "successForeground warningBackground warningForeground errorBackground errorForeground " +
            "informationBackground informationForeground").Split(' ');
        static readonly string[] TextPairs = (
            "primaryText surface primaryText appBackground secondaryText surface secondaryText appBackground " +
            "navigationText navigationBackground onPrimaryAction primaryAction onPrimaryHover primaryHover " +
            "onPrimaryPressed primaryPressed onSecondaryAction secondaryAction inputText inputBackground " +
            "selectedForeground selectedBackground warningForeground warningBackground " +
            "successForeground successBackground errorForeground errorBackground " +
            "informationForeground informationBackground").Split(' ');

        public IList<Theme> Themes { get; private set; }
        public string Warning { get; private set; }

        ThemeCatalog(List<Theme> themes, int expected)
        {
            Themes = themes.AsReadOnly();
            if (themes.Count == 0) Warning = "The bundled theme collection is unavailable.";
            else if (themes.Count != expected) Warning = "Some bundled themes could not be loaded.";
        }

        public Theme Find(string id)
        {
            foreach (var theme in Themes)
                if (theme.Id == id) return theme;
            return null;
        }

        public static ThemeCatalog Load() { return Bundled.Value; }

        static ThemeCatalog ReadResource()
        {
            try
            {
                using (var input = Assembly.GetExecutingAssembly().GetManifestResourceStream(Resource))
                {
                    if (input != null)
                        using (var reader = new StreamReader(input)) return Parse(reader.ReadToEnd());
                }
            }
            catch (IOException) { }
            return Unavailable;
        }

        static object Field(Json obj, string name)
        {
            object value;
            return obj != null && obj.TryGetValue(name, out value) ? value : null;
        }

        internal static ThemeCatalog Parse(string json)
        {
            var themes = new List<Theme>();
            Json root;
            try { root = new JavaScriptSerializer().DeserializeObject(json) as Json; }
            catch (ArgumentException) { return Unavailable; }
            catch (InvalidOperationException) { return Unavailable; }
            catch (FormatException) { return Unavailable; }
            catch (OverflowException) { return Unavailable; }
            var items = Field(root, "themes") as object[];
            if (items == null || !Equals(Field(root, "schemaVersion"), 2))
                return Unavailable;

            // Keep array order. An ambiguous ID cannot safely restore a saved preference.
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var duplicates = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in items)
            {
                var source = item as Json;
                string id = Field(source, "id") as string;
                if (id == null || !Regex.IsMatch(id, @"\A[A-Za-z0-9_-]{1,128}\z")) continue;
                if (!seen.Add(id)) { duplicates.Add(id); continue; }
                Theme theme = ReadTheme(source, id);
                if (theme != null) themes.Add(theme);
            }
            themes.RemoveAll(theme => duplicates.Contains(theme.Id));
            return new ThemeCatalog(themes, items.Length);
        }

        static Theme ReadTheme(Json source, string id)
        {
            string name = Field(source, "name") as string;
            string mode = Field(source, "appearance") as string;
            var swatches = Field(source, "swatches") as Json;
            var roles = Field(source, "roles") as Json;
            if (!Equals(Field(source, "schemaVersion"), 2) || string.IsNullOrWhiteSpace(name) ||
                (mode != "light" && mode != "dark") || swatches == null || swatches.Count != 5 || roles == null)
                return null;

            var colors = new Color[swatches.Count];
            var palette = new Dictionary<string, Color>();
            for (int i = 0; i < colors.Length; ++i)
            {
                string key = "s" + (i + 1);
                string hex = Field(swatches, key) as string;
                if (hex == null || !Regex.IsMatch(hex, @"\A#[0-9a-fA-F]{6}\z")) return null;
                int rgb = int.Parse(hex.Substring(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
#if LINUX
                colors[i] = Color.FromArgb(255, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
#else
                colors[i] = Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
#endif
                palette.Add(key, colors[i]);
            }
            var resolved = new Dictionary<string, Color>();
            foreach (var pair in roles)
            {
                string key = pair.Value as string;
                if (key == null || !palette.ContainsKey(key)) return null;
                resolved.Add(pair.Key, palette[key]);
            }
            foreach (string role in RequiredRoles)
                if (!resolved.ContainsKey(role)) return null;
            for (int i = 0; i < TextPairs.Length; i += 2)
                if (Contrast(resolved[TextPairs[i]], resolved[TextPairs[i + 1]]) < 4.5)
                    return null;

            return new Theme { Id = id, Name = name, Description = Field(source, "description") as string ?? "",
                Dark = mode == "dark", Swatches = colors, Roles = resolved };
        }
    }
}
