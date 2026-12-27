using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// Owns the active <see cref="ThemePalette"/>. Switching recolors every
    /// open form in place (old palette colors are remapped to the new
    /// palette, grids are restyled, owner-drawn controls repaint), so the
    /// whole app changes immediately without reopening forms. The choice
    /// persists per device in %AppData%\MMNextPOS\theme.txt so the login
    /// screen is themed too; the picker also mirrors it into the
    /// SystemSetting "UI.Theme" row when the database is reachable.
    /// </summary>
    public static class ThemeManager
    {
        public const string SettingKey = "UI.Theme";

        private static ThemePalette _current = ThemePalette.MmNextGreen;

        public static ThemePalette Current => _current;

        public static IReadOnlyList<ThemePalette> Palettes => ThemePalette.All;

        /// <summary>Raised after the palette changed and open forms recolored.</summary>
        public static event Action<ThemePalette>? ThemeChanged;

        public static ThemePalette? Find(string? code) =>
            Palettes.FirstOrDefault(p =>
                string.Equals(p.Code, code, StringComparison.OrdinalIgnoreCase));

        /// <summary>Load the persisted choice (call before the login form).</summary>
        public static void LoadPersisted()
        {
            try
            {
                var path = PersistPath();
                if (File.Exists(path))
                {
                    var palette = Find(File.ReadAllText(path).Trim());
                    if (palette != null) _current = palette;
                }
            }
            catch
            {
                // A missing/corrupt preference must never block startup.
            }
        }

        /// <summary>Switch theme now, recolor open forms, and persist.</summary>
        public static void SetTheme(ThemePalette palette, bool persist = true)
        {
            if (palette == null) throw new ArgumentNullException(nameof(palette));
            var previous = _current;
            _current = palette;
            if (!ReferenceEquals(previous, palette))
                RecolorOpenForms(previous, palette);
            if (persist) SavePersisted(palette.Code);
            ThemeChanged?.Invoke(palette);
        }

        public static bool SetTheme(string code, bool persist = true)
        {
            var palette = Find(code);
            if (palette == null) return false;
            SetTheme(palette, persist);
            return true;
        }

        private static string PersistPath() => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "MMNextPOS", "theme.txt");

        private static void SavePersisted(string code)
        {
            try
            {
                var path = PersistPath();
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, code);
            }
            catch
            {
                // Preference persistence is best-effort.
            }
        }

        private static void RecolorOpenForms(ThemePalette from, ThemePalette to)
        {
            var backMap = BuildMap(from, to, background: true);
            var foreMap = BuildMap(from, to, background: false);
            foreach (Form form in System.Windows.Forms.Application.OpenForms.Cast<Form>().ToList())
            {
                RecolorControl(form, backMap, foreMap);
                form.Invalidate(true);
            }
        }

        private static Dictionary<int, Color> BuildMap(
            ThemePalette from, ThemePalette to, bool background)
        {
            var pairs = background
                ? new[]
                {
                    (from.Primary, to.Primary),
                    (from.PrimaryDark, to.PrimaryDark),
                    (from.PrimaryHover, to.PrimaryHover),
                    (from.Accent, to.Accent),
                    (from.Background, to.Background),
                    (from.BackgroundAlt, to.BackgroundAlt),
                    (from.Surface, to.Surface),
                    (from.Sidebar, to.Sidebar),
                    (from.SidebarSelected, to.SidebarSelected),
                    (from.GridHeader, to.GridHeader),
                    (from.GridAltRow, to.GridAltRow),
                    (from.Selection, to.Selection),
                    (from.Danger, to.Danger),
                    (from.Warning, to.Warning),
                    (from.PrimaryText, to.PrimaryText),
                    (from.DangerText, to.DangerText),
                    (from.WarningText, to.WarningText),
                    (from.Border, to.Border)
                }
                : new[]
                {
                    // Foreground map deliberately excludes Surface/white so
                    // white text on primary buttons stays white in dark mode.
                    (from.Text, to.Text),
                    (from.MutedText, to.MutedText),
                    (from.SidebarText, to.SidebarText),
                    // Fill colors used as text remap to the readable
                    // semantic text variants of the new palette.
                    (from.Primary, to.PrimaryText),
                    (from.PrimaryDark, to.PrimaryText),
                    (from.PrimaryText, to.PrimaryText),
                    (from.Accent, to.Accent),
                    (from.Danger, to.DangerText),
                    (from.DangerText, to.DangerText),
                    (from.Warning, to.WarningText),
                    (from.WarningText, to.WarningText)
                };

            var map = new Dictionary<int, Color>();
            foreach (var (oldColor, newColor) in pairs)
                map.TryAdd(oldColor.ToArgb(), newColor);
            return map;
        }

        private static void RecolorControl(
            Control control,
            IReadOnlyDictionary<int, Color> backMap,
            IReadOnlyDictionary<int, Color> foreMap)
        {
            if (control is DataGridView grid)
            {
                BrandTheme.StyleGrid(grid);
            }
            else
            {
                if (backMap.TryGetValue(control.BackColor.ToArgb(), out var back))
                    control.BackColor = back;
                if (foreMap.TryGetValue(control.ForeColor.ToArgb(), out var fore))
                    control.ForeColor = fore;
                if (control is Button button)
                {
                    var flat = button.FlatAppearance;
                    if (backMap.TryGetValue(flat.MouseOverBackColor.ToArgb(), out var over))
                        flat.MouseOverBackColor = over;
                    if (backMap.TryGetValue(flat.MouseDownBackColor.ToArgb(), out var down))
                        flat.MouseDownBackColor = down;
                    if (backMap.TryGetValue(flat.BorderColor.ToArgb(), out var border))
                        flat.BorderColor = border;
                }
            }

            foreach (Control child in control.Controls)
                RecolorControl(child, backMap, foreMap);
        }
    }
}
