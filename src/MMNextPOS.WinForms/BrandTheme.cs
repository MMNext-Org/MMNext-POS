using System.Drawing;
using System.Windows.Forms;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// Brand theme facade: colors come from the active ThemeManager
    /// palette (default MMNext Green = green "N" logo, light-green check,
    /// cream tile), so switching theme recolors everything painted from
    /// here. Fonts/spacing stay constant. Native WinForms only.
    /// </summary>
    public static class BrandTheme
    {
        // Brand greens (logo) + cream (logo tile).
        public static Color Primary => ThemeManager.Current.Primary;
        public static Color PrimaryDark => ThemeManager.Current.PrimaryDark;
        public static Color PrimaryHover => ThemeManager.Current.PrimaryHover;
        public static Color Accent => ThemeManager.Current.Accent;
        public static Color Cream => ThemeManager.Current.Background;
        public static Color CreamAlt => ThemeManager.Current.BackgroundAlt;
        public static Color Surface => ThemeManager.Current.Surface;
        public static Color Text => ThemeManager.Current.Text;
        public static Color MutedText => ThemeManager.Current.MutedText;
        public static Color Border => ThemeManager.Current.Border;
        public static Color Danger => ThemeManager.Current.Danger;
        public static Color Warning => ThemeManager.Current.Warning;
        public static Color SidebarText => ThemeManager.Current.SidebarText;
        public static Color SidebarSelected => ThemeManager.Current.SidebarSelected;

        public const string FontFamily = "Segoe UI";
        public static Font TitleFont => new(FontFamily, 16F, FontStyle.Bold);
        public static Font HeadingFont => new(FontFamily, 12F, FontStyle.Bold);
        public static Font BodyFont => new(FontFamily, 10F);
        public static Font SmallFont => new(FontFamily, 9F);
        public static Font KpiValueFont => new(FontFamily, 20F, FontStyle.Bold);

        public const int Spacing = 12;
        public const int CardPadding = 12;
        public const int NavItemHeight = 36;
        public const int GridRowHeight = 28;
        public const int GridHeaderHeight = 34;

        /// <summary>Apply brand styling to a list/dashboard grid in place.</summary>
        public static void StyleGrid(DataGridView grid)
        {
            grid.BackgroundColor = Surface;
            grid.BorderStyle = BorderStyle.None;
            grid.GridColor = Border;
            grid.Font = BodyFont;
            grid.RowTemplate.Height = GridRowHeight;
            grid.ColumnHeadersHeight = GridHeaderHeight;
            grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            grid.EnableHeadersVisualStyles = false;
            grid.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = ThemeManager.Current.GridHeader,
                ForeColor = Color.White,
                Font = new Font(FontFamily, 10F, FontStyle.Bold),
                Alignment = DataGridViewContentAlignment.MiddleLeft,
                Padding = new Padding(6, 0, 6, 0)
            };
            grid.DefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = Surface,
                ForeColor = Text,
                SelectionBackColor = ThemeManager.Current.Selection,
                SelectionForeColor = Text,
                Padding = new Padding(6, 0, 6, 0)
            };
            grid.AlternatingRowsDefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = ThemeManager.Current.GridAltRow,
                ForeColor = Text,
                SelectionBackColor = ThemeManager.Current.Selection,
                SelectionForeColor = Text
            };
        }
    }
}
