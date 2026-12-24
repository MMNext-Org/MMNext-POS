using System;
using System.Drawing;
using System.Collections.Generic;
using System.Drawing.Drawing2D;
using System.Runtime.CompilerServices;
using System.Windows.Forms;
using MMNextPOS.WinForms.Services;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// Brand theme facade: colors come from the active ThemeManager
    /// palette (default MMNext Green = green "N" logo, light-green check,
    /// cream tile), so switching theme recolors everything painted from
    /// here. Fonts/spacing stay constant. Native WinForms only.
    ///
    /// The Style* helpers below are the shared polish kit (rounded
    /// buttons with hover/pressed states, focus-tinted inputs, cards):
    /// every color is read from the palette at call time, so Midnight
    /// Dark and the other themes stay readable with no hard-coded
    /// colors in forms.
    /// </summary>
    public static class BrandTheme
    {
        // Buttons styled through the Style* helpers, re-styled when the
        // theme switches so hover/pressed shades (palette blends that
        // ThemeManager's exact-color remap cannot know) stay correct.
        private static readonly List<(WeakReference<Button> Ref, string Kind)> StyledButtons = new();

        static BrandTheme()
        {
            ThemeManager.ThemeChanged += _ => RestyleButtons();
        }

        private static void RestyleButtons()
        {
            for (var i = StyledButtons.Count - 1; i >= 0; i--)
            {
                if (!StyledButtons[i].Ref.TryGetTarget(out var button) || button.IsDisposed)
                {
                    StyledButtons.RemoveAt(i);
                    continue;
                }

                switch (StyledButtons[i].Kind)
                {
                    case "primary": StylePrimaryButton(button); break;
                    case "secondary": StyleSecondaryButton(button); break;
                    case "ghost": StyleGhostButton(button); break;
                    case "danger": StyleDangerButton(button); break;
                    case "danger-outline": StyleDangerOutlineButton(button); break;
                    case "warning": StyleWarningButton(button); break;
                    case "pay": StylePayButton(button); break;
                    case "sidebar": StyleSidebarButton(button); break;
                }
            }
        }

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
        public static Color Sidebar => ThemeManager.Current.Sidebar;
        public static Color SidebarText => ThemeManager.Current.SidebarText;
        public static Color SidebarSelected => ThemeManager.Current.SidebarSelected;
        public static Color Selection => ThemeManager.Current.Selection;
        public static Color GridHeader => ThemeManager.Current.GridHeader;
        public static Color GridAltRow => ThemeManager.Current.GridAltRow;

        /// <summary>Text on a Primary fill; every palette's Primary is dark enough for white.</summary>
        public static Color OnPrimary => Color.White;

        /// <summary>UI font family with Myanmar glyphs (Pyidaungsu bundled, Myanmar Text / Segoe UI fallback).</summary>
        public static string FontFamily => FontHelper.UiFontFamilyName;
        public static Font TitleFont => new(FontFamily, 18F, FontStyle.Bold);
        public static Font HeadingFont => new(FontFamily, 13F, FontStyle.Bold);
        public static Font BodyFont => new(FontFamily, 11F);
        public static Font SmallFont => new(FontFamily, 10F);
        public static Font KpiValueFont => new(FontFamily, 24F, FontStyle.Bold);
        public static Font TouchButtonFont => new(FontFamily, 12F, FontStyle.Bold);
        public static Font TotalFont => new(FontFamily, 28F, FontStyle.Bold);

        public const int Spacing = 16;
        public const int TouchButtonHeight = 52;
        public const int TouchInputHeight = 48;
        public const int CardPadding = 12;
        public const int NavItemHeight = 48;
        public const int GridRowHeight = 40;
        public const int GridHeaderHeight = 46;
        public const int CornerRadius = 10;

        /// <summary>Mix two palette colors; ratio is the share of <paramref name="b"/> (0..1).</summary>
        public static Color Blend(Color a, Color b, double ratio)
        {
            ratio = Math.Clamp(ratio, 0d, 1d);
            return Color.FromArgb(
                (int)Math.Round(a.R + (b.R - a.R) * ratio),
                (int)Math.Round(a.G + (b.G - a.G) * ratio),
                (int)Math.Round(a.B + (b.B - a.B) * ratio));
        }

        // -----------------------------------------------------------------
        // Buttons
        // -----------------------------------------------------------------

        /// <summary>Filled primary action: palette Primary, hover/pressed shades, rounded corners.</summary>
        public static void StylePrimaryButton(Button button)
        {
            StyleButton(button, "primary", Primary, OnPrimary, PrimaryHover, PrimaryDark, borderSize: 0, Border);
        }

        /// <summary>Outlined secondary action on the surface color.</summary>
        public static void StyleSecondaryButton(Button button)
        {
            StyleButton(button, "secondary", Surface, Text, CreamAlt, Selection, borderSize: 1, Border);
        }

        /// <summary>Quiet text-only action (Cancel / Exit / Close).</summary>
        public static void StyleGhostButton(Button button)
        {
            StyleButton(button, "ghost", Surface, MutedText, CreamAlt, Selection, borderSize: 0, Border);
        }

        /// <summary>Quiet button on the dark sidebar (Change Password / language toggle).</summary>
        public static void StyleSidebarButton(Button button)
        {
            StyleButton(
                button,
                "sidebar",
                Blend(Sidebar, SidebarText, 0.14),
                SidebarText,
                Blend(Sidebar, SidebarText, 0.26),
                Blend(Sidebar, SidebarText, 0.34),
                borderSize: 0,
                Border);
        }

        /// <summary>Destructive action in the palette Danger color.</summary>
        public static void StyleDangerButton(Button button)
        {
            StyleButton(button, "danger", Danger, OnPrimary, Blend(Danger, Text, 0.15), Blend(Danger, Text, 0.3), borderSize: 0, Border);
        }

        /// <summary>Hold / caution action in the palette Warning color (amber).</summary>
        public static void StyleWarningButton(Button button)
        {
            StyleButton(button, "warning", Warning, Color.Black, Blend(Warning, Color.White, 0.15), Blend(Warning, Color.Black, 0.12), borderSize: 0, Border);
        }

        /// <summary>Large green pay/checkout action — the primary money button on a sale screen.</summary>
        public static void StylePayButton(Button button)
        {
            StyleButton(button, "pay", Primary, OnPrimary, PrimaryHover, PrimaryDark, borderSize: 0, Border);
            button.Font = new Font(FontFamily, 14F, FontStyle.Bold);
            if (button.Height < TouchButtonHeight) button.Height = TouchButtonHeight;
        }

        /// <summary>Outlined destructive action (Delete in list toolbars).</summary>
        public static void StyleDangerOutlineButton(Button button)
        {
            StyleButton(button, "danger-outline", Surface, Danger, Blend(Surface, Danger, 0.12), Blend(Surface, Danger, 0.22), borderSize: 1, Danger);
        }

        private static void StyleButton(
            Button button, string kind, Color back, Color fore, Color hover, Color pressed, int borderSize, Color borderColor)
        {
            if (!StyledButtons.Exists(entry =>
                    entry.Ref.TryGetTarget(out var existing) && ReferenceEquals(existing, button)))
            {
                StyledButtons.Add((new WeakReference<Button>(button), kind));
            }

            button.FlatStyle = FlatStyle.Flat;
            button.UseVisualStyleBackColor = false;
            button.BackColor = back;
            button.ForeColor = fore;
            button.Cursor = Cursors.Hand;
            button.FlatAppearance.BorderSize = borderSize;
            button.FlatAppearance.BorderColor = borderColor;
            button.FlatAppearance.MouseOverBackColor = hover;
            button.FlatAppearance.MouseDownBackColor = pressed;
            ApplyRoundedCorners(button, 8);
        }

        /// <summary>Clip a control to rounded corners, re-applied whenever it resizes.</summary>
        public static void ApplyRoundedCorners(Control control, int radius)
        {
            void Apply()
            {
                if (control.Width <= radius * 2 || control.Height <= radius * 2)
                    return;
                using var path = RoundedRect(new Rectangle(0, 0, control.Width, control.Height), radius);
                control.Region = new Region(path);
            }

            control.SizeChanged += (s, e) => Apply();
            Apply();
        }

        internal static GraphicsPath RoundedRect(Rectangle bounds, int radius)
        {
            var path = new GraphicsPath();
            var d = radius * 2;
            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        // -----------------------------------------------------------------
        // Inputs / labels
        // -----------------------------------------------------------------

        /// <summary>
        /// Surface-colored input with palette text/border and a soft
        /// selection tint while focused, so the active field is obvious
        /// in light and dark themes alike. Font is left to the caller.
        /// </summary>
        private static readonly ConditionalWeakTable<Control, object> StyledInputs = new();

        public static void StyleInput(Control input)
        {
            input.BackColor = Surface;
            input.ForeColor = Text;
            switch (input)
            {
                case TextBoxBase textBox:
                    textBox.BorderStyle = BorderStyle.FixedSingle;
                    break;
                case ComboBox combo:
                    combo.FlatStyle = FlatStyle.Flat;
                    break;
                case NumericUpDown spin:
                    spin.BorderStyle = BorderStyle.FixedSingle;
                    break;
            }

            if (StyledInputs.TryGetValue(input, out _))
                return;
            StyledInputs.Add(input, new object());
            input.Enter += (s, e) => input.BackColor = Blend(Surface, Selection, 0.45);
            input.Leave += (s, e) => input.BackColor = Surface;
        }

        /// <summary>
        /// Palette defaults for controls a form did not style explicitly:
        /// inputs get the surface/focus treatment, plain buttons become
        /// secondary actions, labels take palette text (field captions
        /// ending in ':' go bold), tabs/group boxes follow the theme.
        /// Anything with an explicit non-default color is left alone, so
        /// sidebar, headers and primary buttons keep their styling.
        /// Called once per form from AsyncFormBase.OnLoad.
        /// </summary>
        public static void ApplyDefaultControlStyles(Control root)
        {
            foreach (Control control in root.Controls)
            {
                switch (control)
                {
                    case TextBoxBase:
                    case ComboBox:
                    case DateTimePicker:
                    case NumericUpDown:
                        if (control.BackColor == SystemColors.Window ||
                            control.BackColor == SystemColors.Control)
                        {
                            StyleInput(control);
                            if (control.Dock != DockStyle.None)
                                control.Margin = new Padding(2, 7, 2, 7);
                        }
                        break;
                    case CheckBox check:
                        if (check.ForeColor == SystemColors.ControlText)
                            check.ForeColor = Text;
                        check.BackColor = Color.Transparent;
                        check.Cursor = Cursors.Hand;
                        break;
                    case RadioButton radio:
                        if (radio.ForeColor == SystemColors.ControlText)
                            radio.ForeColor = Text;
                        radio.BackColor = Color.Transparent;
                        radio.Cursor = Cursors.Hand;
                        break;
                    case Button button:
                        if (button.FlatStyle == FlatStyle.Standard &&
                            (button.BackColor == SystemColors.Control ||
                             button.BackColor == SystemColors.ControlLight))
                        {
                            StyleSecondaryButton(button);
                        }
                        break;
                    case Label label:
                        if (label.ForeColor == SystemColors.ControlText)
                            label.ForeColor = Text;
                        if (label.BackColor == SystemColors.Control)
                            label.BackColor = Color.Transparent;
                        var caption = label.Text?.TrimEnd();
                        if (!string.IsNullOrEmpty(caption) &&
                            caption.EndsWith(":", StringComparison.Ordinal) &&
                            !label.Font.Bold)
                        {
                            label.Font = new Font(FontFamily, 10F, FontStyle.Bold);
                        }
                        break;
                    case GroupBox group:
                        if (group.ForeColor == SystemColors.ControlText)
                            group.ForeColor = Text;
                        group.BackColor = Color.Transparent;
                        break;
                    case TabPage page:
                        if (page.BackColor == SystemColors.Control)
                            page.BackColor = Surface;
                        if (page.ForeColor == SystemColors.ControlText)
                            page.ForeColor = Text;
                        break;
                    case ListBox list:
                        if (list.BackColor == SystemColors.Window)
                        {
                            list.BackColor = Surface;
                            list.ForeColor = Text;
                            list.BorderStyle = BorderStyle.FixedSingle;
                        }
                        break;
                    case TreeView tree:
                        if (tree.BackColor == SystemColors.Window)
                        {
                            tree.BackColor = Surface;
                            tree.ForeColor = Text;
                            tree.BorderStyle = BorderStyle.FixedSingle;
                        }
                        break;
                }

                if (control.HasChildren)
                    ApplyDefaultControlStyles(control);
            }
        }

        /// <summary>Bold field caption above an input.</summary>
        public static void StyleFieldLabel(Label label)
        {
            label.Font = new Font(FontFamily, 10F, FontStyle.Bold);
            label.ForeColor = Text;
            label.BackColor = Color.Transparent;
            label.TextAlign = ContentAlignment.BottomLeft;
        }

        /// <summary>Small muted hint / note text.</summary>
        public static void StyleHintLabel(Label label)
        {
            label.Font = SmallFont;
            label.ForeColor = MutedText;
            label.BackColor = Color.Transparent;
        }

        /// <summary>Thin accent rule used under titles and headers.</summary>
        public static Panel CreateAccentBar(int height = 3)
        {
            return new Panel
            {
                Height = height,
                BackColor = Accent,
                Dock = DockStyle.Fill,
                Margin = Padding.Empty
            };
        }

        /// <summary>
        /// Dashboard KPI tile: rounded surface card, accent rule on top,
        /// muted caption, large value. The caller keeps the value label
        /// and may recolor it for warning/danger states.
        /// </summary>
        public static CardPanel CreateKpiCard(string title, Color accent, out NativeLabel valueLabel)
        {
            var card = new CardPanel
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(6, 4, 6, 4),
                Padding = new Padding(16, 12, 16, 12)
            };

            var accentBar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 4,
                BackColor = accent,
                Margin = Padding.Empty
            };
            card.Controls.Add(accentBar);

            var titleLabel = new NativeLabel
            {
                Text = title,
                Font = new Font(FontFamily, 10F, FontStyle.Bold),
                ForeColor = MutedText,
                BackColor = Surface,
                Dock = DockStyle.Top,
                Height = 26,
                Padding = new Padding(0, 8, 0, 0),
                AutoSizeMode = NativeLabelAutoSizeMode.None
            };
            card.Controls.Add(titleLabel);

            valueLabel = new NativeLabel
            {
                Text = "-",
                Font = new Font(FontFamily, 18F, FontStyle.Bold),
                ForeColor = Text,
                BackColor = Surface,
                Dock = DockStyle.Fill,
                AutoEllipsis = true,
                AutoSizeMode = NativeLabelAutoSizeMode.None
            };
            card.Controls.Add(valueLabel);
            return card;
        }

        /// <summary>Apply brand styling to a list/dashboard grid in place.</summary>
        public static void StyleGrid(DataGridView grid)
        {
            grid.BackgroundColor = Surface;
            grid.BorderStyle = BorderStyle.None;
            grid.GridColor = Border;
            grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
            grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
            grid.RowHeadersVisible = false;
            grid.AllowUserToResizeRows = false;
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

    /// <summary>
    /// Rounded surface card with a palette border and a soft drop
    /// shadow. Give it padding so children stay clear of the corners;
    /// the corners show the parent's background, so host it on a solid
    /// palette background (Cream / BackgroundAlt).
    /// </summary>
    public class CardPanel : Panel
    {
        public CardPanel()
        {
            BackColor = BrandTheme.Surface;
            DoubleBuffered = true;
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw |
                ControlStyles.UserPaint,
                true);
        }

        public int CornerRadius { get; set; } = BrandTheme.CornerRadius;

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            // Corners outside the rounded card show the host background.
            var host = Parent?.BackColor ?? BrandTheme.Cream;
            e.Graphics.Clear(host);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var bounds = new Rectangle(0, 0, Width - 1, Height - 3);

            // Soft shadow one step below the card.
            var shadowBounds = new Rectangle(2, 3, Width - 5, Height - 4);
            using (var shadowPath = BrandTheme.RoundedRect(shadowBounds, CornerRadius))
            using (var shadowBrush = new SolidBrush(Color.FromArgb(70, BrandTheme.Border)))
            {
                g.FillPath(shadowBrush, shadowPath);
            }

            using var path = BrandTheme.RoundedRect(bounds, CornerRadius);
            using (var fill = new SolidBrush(BackColor))
            {
                g.FillPath(fill, path);
            }

            using var pen = new Pen(BrandTheme.Border);
            g.DrawPath(pen, path);
        }
    }

    /// <summary>
    /// Brand header band: PrimaryDark → Primary diagonal gradient with
    /// an Accent rule along the bottom edge. Host white title text and
    /// Accent subtitles on it; readable in every palette.
    /// </summary>
    public class GradientHeaderPanel : Panel
    {
        public GradientHeaderPanel()
        {
            BackColor = BrandTheme.PrimaryDark;
            DoubleBuffered = true;
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw |
                ControlStyles.UserPaint,
                true);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            var g = e.Graphics;
            if (Width <= 0 || Height <= 0)
                return;
            using var brush = new LinearGradientBrush(
                new Rectangle(0, 0, Width, Height),
                BrandTheme.PrimaryDark,
                BrandTheme.Primary,
                LinearGradientMode.ForwardDiagonal);
            g.FillRectangle(brush, 0, 0, Width, Height);
            using var accent = new SolidBrush(BrandTheme.Accent);
            g.FillRectangle(accent, 0, Height - 3, Width, 3);
        }
    }
}
