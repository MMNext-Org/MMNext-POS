using System.Drawing;
using System.Windows.Forms;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// MMNext brand theme constants (green "N" logo with light-green check
    /// on cream). Single source for shell/dashboard/login/grid colors,
    /// fonts and spacing so the UI stays consistent. Native WinForms only;
    /// no logic lives here. User-selected Theme palettes (ThemeApplier)
    /// still override form background/text when applied.
    /// </summary>
    public static class BrandTheme
    {
        // Brand greens (logo) + cream (logo tile).
        public static readonly Color Primary = Color.FromArgb(27, 122, 67);       // deep green
        public static readonly Color PrimaryDark = Color.FromArgb(18, 63, 38);   // sidebar
        public static readonly Color PrimaryHover = Color.FromArgb(34, 148, 82);
        public static readonly Color Accent = Color.FromArgb(126, 200, 80);      // light-green check
        public static readonly Color Cream = Color.FromArgb(250, 247, 238);      // app background
        public static readonly Color CreamAlt = Color.FromArgb(243, 238, 222);   // alternating row
        public static readonly Color Surface = Color.White;                       // cards
        public static readonly Color Text = Color.FromArgb(33, 37, 33);
        public static readonly Color MutedText = Color.FromArgb(107, 114, 107);
        public static readonly Color Border = Color.FromArgb(220, 226, 214);
        public static readonly Color Danger = Color.FromArgb(192, 57, 43);
        public static readonly Color Warning = Color.FromArgb(217, 164, 32);
        public static readonly Color SidebarText = Color.FromArgb(232, 242, 233);
        public static readonly Color SidebarSelected = Color.FromArgb(27, 122, 67);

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
                BackColor = Primary,
                ForeColor = Color.White,
                Font = new Font(FontFamily, 10F, FontStyle.Bold),
                Alignment = DataGridViewContentAlignment.MiddleLeft,
                Padding = new Padding(6, 0, 6, 0)
            };
            grid.DefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = Surface,
                ForeColor = Text,
                SelectionBackColor = Color.FromArgb(214, 238, 220),
                SelectionForeColor = Text,
                Padding = new Padding(6, 0, 6, 0)
            };
            grid.AlternatingRowsDefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = Cream,
                ForeColor = Text,
                SelectionBackColor = Color.FromArgb(214, 238, 220),
                SelectionForeColor = Text
            };
        }
    }
}
