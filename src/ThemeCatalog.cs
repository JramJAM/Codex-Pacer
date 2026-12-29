// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using System.IO;
using System.Text;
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
        public string Id, Name, Description, PairedThemeId;
        public double ScrimOpacity;
        public string Mode { get { return Dark ? "Dark" : "Light"; } }
        public string Key { get; private set; }

        // Keep legacy keys on the GTK pipe. Escape opaque IDs and built-in mode
        // names only on that boundary. Files always retain the exact original ID.
        internal static string PreferenceKey(string id)
        {
            return Regex.IsMatch(id, @"\A[A-Za-z0-9_-]{1,128}\z") &&
                !Regex.IsMatch(id, @"\A(system|light|dark)\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)
                ? id : ":" + Convert.ToBase64String(Encoding.UTF8.GetBytes(id));
        }

        internal Theme(string id)
        {
            Id = id;
            Key = PreferenceKey(id);
        }
        internal Json Source;
        public bool Dark;
        public Color[] Swatches;
        public Dictionary<string, Color> Roles;
    }

    internal sealed partial class ThemeCatalog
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

        readonly Json metadata;
        readonly Dictionary<string, Theme> byId = new Dictionary<string, Theme>(StringComparer.OrdinalIgnoreCase);
        public IList<Theme> Themes { get; private set; }
        public string Warning { get; private set; }
        internal string ImportStatus { get; private set; }

        ThemeCatalog(List<Theme> themes, Json metadata)
        {
            this.metadata = metadata;
            Install(themes);
        }

        void Install(List<Theme> themes)
        {
            Themes = themes.AsReadOnly();
            byId.Clear();
            foreach (var theme in themes) byId.Add(theme.Id, theme);
        }

        static ThemeCatalog Unavailable
        {
            get { return new ThemeCatalog(new List<Theme>(), new Json()) { Warning = "Choose a valid theme or collection." }; }
        }

        public Theme Find(string id)
        {
            Theme result;
            return id != null && byId.TryGetValue(id, out result) ? result : null;
        }

        internal Theme FromKey(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            if (key[0] != ':')
            {
                if (key == "system" || key == "light" || key == "dark") return null;
                return Find(key);
            }
            try { return Find(Encoding.UTF8.GetString(Convert.FromBase64String(key.Substring(1)))); }
            catch (FormatException) { return null; }
        }

        internal Theme Partner(Theme theme)
        {
            if (theme == null) return null;
            var other = Find(theme.PairedThemeId);
            return other != null && other.Dark != theme.Dark && Find(other.PairedThemeId) == theme ? other : null;
        }

        static object Field(Json obj, string name)
        {
            object value;
            return obj != null && obj.TryGetValue(name, out value) ? value : null;
        }

        static bool ValidId(string value)
        {
            return !string.IsNullOrWhiteSpace(value) && value.Trim() == value;
        }

        static bool ValidSchema(Json obj)
        {
            var number = Field(obj, "schemaVersion") as ThemeJson.Number;
            return !obj.ContainsKey("schemaVersion") || (number != null && number.Raw == "2");
        }

        internal static ThemeCatalog Parse(string json, bool allowSingle = true)
        {
            if (string.IsNullOrWhiteSpace(json)) return Unavailable;
            Json root;
            try { root = ThemeJson.Parse(json) as Json; }
            catch (InvalidDataException) { return Unavailable; }
            if (root == null) return Unavailable;
            if (allowSingle && !root.ContainsKey("themes") && root.ContainsKey("swatches"))
                root = new Json { { "themes", new object[] { root } } };
            var items = Field(root, "themes") as object[];
            if (items == null || !ValidSchema(root) || (root.ContainsKey("collectionVersion") &&
                string.IsNullOrWhiteSpace(root["collectionVersion"] as string))) return Unavailable;

            var themes = new List<Theme>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in items)
            {
                var source = item as Json;
                string id = Field(source, "id") as string;
                if (!ValidId(id) || !seen.Add(id)) return Unavailable;
                Theme theme = ReadTheme(source, id);
                if (theme == null) return Unavailable;
                themes.Add(theme);
            }
            root.Remove("themes");
            root.Remove("Source");
            root.Remove("schemaVersion");
            root.Remove("collectionVersion");
            return new ThemeCatalog(themes, root);
        }

        // Normalize only the legacy fields defined by Theme Builder. Unknown
        // properties, including extensions inside swatches and roles, round trip.
        static bool Normalize(Json source, out double opacity)
        {
            opacity = .48;
            if (!ValidSchema(source)) return false;
            if (source.ContainsKey("sourceOrder"))
            {
                int order;
                var number = source["sourceOrder"] as ThemeJson.Number;
                if (number == null || !int.TryParse(number.Raw, out order) || order <= 0) return false;
            }
            if (source.ContainsKey("treatments"))
            {
                var legacy = source["treatments"] as Json;
                if (legacy == null) return false;
                foreach (string state in new[] { "hover", "pressed", "selected", "focus", "disabled" })
                {
                    if (legacy.ContainsKey(state) && string.IsNullOrWhiteSpace(legacy[state] as string)) return false;
                    legacy.Remove(state);
                }
                if (legacy.ContainsKey("scrimOpacity"))
                {
                    if (!ThemeJson.TryOpacity(legacy["scrimOpacity"], out opacity)) return false;
                    if (!source.ContainsKey("scrimOpacity")) source["scrimOpacity"] = legacy["scrimOpacity"];
                    legacy.Remove("scrimOpacity");
                }
                if (legacy.Count == 0) source.Remove("treatments");
            }
            if (source.ContainsKey("scrimOpacity"))
            {
                if (!ThemeJson.TryOpacity(source["scrimOpacity"], out opacity)) return false;
                if (ThemeJson.IsDefaultOpacity(source["scrimOpacity"])) source.Remove("scrimOpacity");
            }
            source.Remove("schemaVersion");
            source.Remove("collectionVersion");
            source.Remove("sourceOrder");
            if (Equals(Field(source, "description"), "")) source.Remove("description");
            return true;
        }

        static Theme ReadTheme(Json source, string id)
        {
            string name = Field(source, "name") as string;
            string mode = Field(source, "appearance") as string;
            var swatches = Field(source, "swatches") as Json;
            var roles = Field(source, "roles") as Json;
            string description = Field(source, "description") as string ?? "";
            string partner = Field(source, "pairedThemeId") as string;
            double opacity;
            if (string.IsNullOrWhiteSpace(name) ||
                (source.ContainsKey("pairedThemeId") && !ValidId(partner)) ||
                (source.ContainsKey("description") && !(source["description"] is string)) ||
                (mode != "light" && mode != "dark") || swatches == null || roles == null ||
                !Normalize(source, out opacity)) return null;

            var colors = new Color[5];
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
            foreach (string role in RequiredRoles)
            {
                string key = Field(roles, role) as string;
                if (key == null || !palette.ContainsKey(key)) return null;
                resolved.Add(role, palette[key]);
            }
            return new Theme(id) { Source = source, Name = name, Description = description,
                PairedThemeId = partner, ScrimOpacity = opacity,
                Dark = mode == "dark", Swatches = colors, Roles = resolved };
        }
    }
}
