using System;
using System.Drawing;
using System.Collections.Generic;
using System.Linq;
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
            ThemeManager.ThemeChanged += _ =>
            {
                RestyleButtons();
                RestyleInputs();
            };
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
        /// <summary>Readable primary-colored text on Surface (see ThemePalette).</summary>
        public static Color PrimaryText => ThemeManager.Current.PrimaryText;
        public static Color DangerText => ThemeManager.Current.DangerText;
        public static Color WarningText => ThemeManager.Current.WarningText;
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
        // Typography scale (Pyidaungsu throughout): one ramp for every
        // page instead of per-form point sizes. Myanmar glyphs need more
        // room than Latin at the same point size, so the floor is 10pt
        // (caption), body text is 11.5pt, buttons are 12.5pt bold and
        // headings run 15-16pt; KPI/total figures stay large. Use these
        // properties (or the *Size constants where a raw size is needed)
        // instead of hard-coding point sizes in forms.
        public const float CaptionSize = 10F;
        public const float SmallSize = 10.5F;
        public const float BodySize = 11.5F;
        public const float InputSize = 12F;
        public const float ButtonSize = 12.5F;
        public const float SubtitleSize = 13F;
        public const float PayButtonSize = 14F;
        public const float HeadingSize = 15F;
        public const float HeadingLargeSize = 16F;
        public const float TitleSize = 20F;
        public const float DisplaySize = 24F;
        public const float TotalSize = 30F;

        /// <summary>Smallest UI text: hints, axis/version/status lines.</summary>
        public static Font CaptionFont => new(FontFamily, CaptionSize);
        public static Font CaptionStrongFont => new(FontFamily, CaptionSize, FontStyle.Bold);
        /// <summary>Secondary text: subtitles, hints, badges' neighbours.</summary>
        public static Font SmallFont => new(FontFamily, SmallSize);
        /// <summary>Field/filter captions and status badges.</summary>
        public static Font SmallStrongFont => new(FontFamily, SmallSize, FontStyle.Bold);
        public static Font SmallItalicFont => new(FontFamily, SmallSize, FontStyle.Italic);
        /// <summary>Default body text: labels, grid cells, list items.</summary>
        public static Font BodyFont => new(FontFamily, BodySize);
        public static Font BodyStrongFont => new(FontFamily, BodySize, FontStyle.Bold);
        /// <summary>Text typed into search/input fields.</summary>
        public static Font InputFont => new(FontFamily, InputSize);
        /// <summary>Standard touch button text.</summary>
        public static Font TouchButtonFont => new(FontFamily, ButtonSize, FontStyle.Bold);
        /// <summary>Section titles inside a page/card.</summary>
        public static Font SubtitleFont => new(FontFamily, SubtitleSize, FontStyle.Bold);
        /// <summary>Large pay/checkout button text.</summary>
        public static Font PayButtonFont => new(FontFamily, PayButtonSize, FontStyle.Bold);
        public static Font HeadingFont => new(FontFamily, HeadingSize, FontStyle.Bold);
        public static Font HeadingLargeFont => new(FontFamily, HeadingLargeSize, FontStyle.Bold);
        /// <summary>KPI value in a compact strip card (dashboard cards use KpiValueFont).</summary>
        public static Font KpiStripFont => new(FontFamily, HeadingLargeSize, FontStyle.Bold);
        public static Font TitleFont => new(FontFamily, TitleSize, FontStyle.Bold);
        /// <summary>Brand/display text (e.g. login wordmark).</summary>
        public static Font DisplayFont => new(FontFamily, DisplaySize, FontStyle.Bold);
        public static Font KpiValueFont => new(FontFamily, DisplaySize, FontStyle.Bold);
        public static Font TotalFont => new(FontFamily, TotalSize, FontStyle.Bold);

        // Spacing scale (4pt grid) + shared component metrics.
        public const int SpacingXs = 4;
        public const int SpacingSm = 8;
        public const int SpacingMd = 12;
        public const int Spacing = 16;
        public const int SpacingLg = 24;
        public const int SpacingXl = 32;
        public const int TouchButtonHeight = 52;
        public const int TouchInputHeight = 48;
        public const int CardPadding = 16;
        public const int NavItemHeight = 48;
        public const int GridRowHeight = 44;
        public const int GridHeaderHeight = 48;
        public const int CornerRadiusSm = 8;
        public const int CornerRadius = 12;
        public const int CornerRadiusLg = 16;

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
            button.Font = PayButtonFont;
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
            button.UseCompatibleTextRendering = false;
            button.BackColor = back;
            button.ForeColor = fore;
            button.Cursor = Cursors.Hand;
            if (button.Padding == Padding.Empty)
                button.Padding = new Padding(SpacingMd, 0, SpacingMd, 0);
            button.FlatAppearance.BorderSize = borderSize;
            button.FlatAppearance.BorderColor = borderColor;
            button.FlatAppearance.MouseOverBackColor = hover;
            button.FlatAppearance.MouseDownBackColor = pressed;
            ApplyRoundedCorners(button, CornerRadiusSm);
            AttachButtonState(button);
        }

        private sealed class ButtonState
        {
            public bool Hovered;
            public bool Pressed;
        }

        private static readonly ConditionalWeakTable<Button, ButtonState> ButtonStates = new();

        /// <summary>
        /// Hover/pressed/focus feedback painted over the flat button:
        /// a soft inset ring on hover, a stronger accent ring while
        /// pressed or keyboard-focused, so touch and keyboard users
        /// both see the state. Handlers attach once per button.
        /// </summary>
        private static void AttachButtonState(Button button)
        {
            if (ButtonStates.TryGetValue(button, out _))
                return;
            var state = new ButtonState();
            ButtonStates.Add(button, state);
            button.MouseEnter += (s, e) => { state.Hovered = true; button.Invalidate(); };
            button.MouseLeave += (s, e) => { state.Hovered = false; state.Pressed = false; button.Invalidate(); };
            button.MouseDown += (s, e) => { state.Pressed = true; button.Invalidate(); };
            button.MouseUp += (s, e) => { state.Pressed = false; button.Invalidate(); };
            button.GotFocus += (s, e) => button.Invalidate();
            button.LostFocus += (s, e) => button.Invalidate();
            button.Paint += (s, e) =>
            {
                if (!button.Enabled || button.Width < 8 || button.Height < 8)
                    return;
                var focused = button.Focused;
                if (!focused && !state.Hovered && !state.Pressed)
                    return;
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                var ring = new Rectangle(1, 1, button.Width - 3, button.Height - 3);
                using var path = RoundedRect(ring, CornerRadiusSm);
                var color = focused || state.Pressed
                    ? Accent
                    : Blend(button.BackColor, button.ForeColor, 0.35);
                using var pen = new Pen(color, focused || state.Pressed ? 2f : 1.25f);
                e.Graphics.DrawPath(pen, path);
            };
        }

        private sealed class RoundedState
        {
            public int Radius;
        }

        private static readonly ConditionalWeakTable<Control, RoundedState> RoundedStates = new();

        /// <summary>
        /// Clip a control to rounded corners, re-applied whenever it
        /// resizes. The resize handler attaches once (restyling on a
        /// theme switch used to stack another handler every time).
        /// </summary>
        public static void ApplyRoundedCorners(Control control, int radius)
        {
            if (!RoundedStates.TryGetValue(control, out var state))
            {
                state = new RoundedState();
                RoundedStates.Add(control, state);
                control.SizeChanged += (s, e) => ApplyRoundedRegion(control, state.Radius);
            }
            state.Radius = radius;
            ApplyRoundedRegion(control, radius);
        }

        private static void ApplyRoundedRegion(Control control, int radius)
        {
            if (control.Width <= radius * 2 || control.Height <= radius * 2)
                return;
            using var path = RoundedRect(new Rectangle(0, 0, control.Width, control.Height), radius);
            var previous = control.Region;
            control.Region = new Region(path);
            previous?.Dispose();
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
        private static readonly List<WeakReference<Control>> StyledInputRefs = new();

        private static void RestyleInputs()
        {
            for (var i = StyledInputRefs.Count - 1; i >= 0; i--)
            {
                if (!StyledInputRefs[i].TryGetTarget(out var input) || input.IsDisposed)
                {
                    StyledInputRefs.RemoveAt(i);
                    continue;
                }
                input.ForeColor = Text;
                input.BackColor = input.Focused ? Blend(Surface, Selection, 0.55) : Surface;
            }
        }

        public static void StyleInput(Control input)
        {
            input.BackColor = input.Focused ? Blend(Surface, Selection, 0.55) : Surface;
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
            StyledInputRefs.Add(new WeakReference<Control>(input));
            input.Enter += (s, e) => input.BackColor = Blend(Surface, Selection, 0.55);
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
                // One typeface everywhere: keep the control's size/style,
                // swap any non-brand family (Segoe UI defaults) for
                // Pyidaungsu so Myanmar glyphs never fall back to boxes.
                if (control is not DataGridView &&
                    !string.Equals(control.Font.FontFamily.Name, FontFamily, StringComparison.OrdinalIgnoreCase))
                {
                    control.Font = new Font(FontFamily, control.Font.Size, control.Font.Style);
                }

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
                            label.Font = SmallStrongFont;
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
            label.Font = SmallStrongFont;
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
        /// muted caption, large value and a trend/context line under it.
        /// The caller keeps the value/trend labels and may recolor them
        /// for warning/danger states.
        /// </summary>
        public static CardPanel CreateKpiCard(string title, Color accent, out NativeLabel valueLabel) =>
            CreateKpiCard(title, accent, out valueLabel, out _);

        public static CardPanel CreateKpiCard(
            string title, Color accent, out NativeLabel valueLabel, out NativeLabel trendLabel,
            bool showSparkline = false)
        {
            var card = new CardPanel
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(6, 4, 6, 4),
                Padding = new Padding(18, 12, 18, 10),
                AccentColor = accent
            };

            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = showSparkline ? 5 : 4,
                Margin = Padding.Empty,
                Padding = Padding.Empty,
                BackColor = Surface
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 6));   // accent rule
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));  // caption
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));  // value
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));  // trend / context
            if (showSparkline)
                layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));

            layout.Controls.Add(new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = accent,
                Margin = Padding.Empty
            }, 0, 0);

            layout.Controls.Add(new NativeLabel
            {
                Text = title,
                Font = BodyStrongFont,
                ForeColor = MutedText,
                BackColor = Surface,
                Dock = DockStyle.Fill,
                Padding = new Padding(0, 6, 0, 0),
                AutoEllipsis = true,
                AutoSizeMode = NativeLabelAutoSizeMode.None
            }, 0, 1);

            valueLabel = new NativeLabel
            {
                Text = "-",
                Font = KpiValueFont,
                ForeColor = Text,
                BackColor = Surface,
                Dock = DockStyle.Fill,
                AutoEllipsis = true,
                AutoSizeMode = NativeLabelAutoSizeMode.None
            };
            layout.Controls.Add(valueLabel, 0, 2);

            trendLabel = new NativeLabel
            {
                Text = string.Empty,
                Font = CaptionStrongFont,
                ForeColor = MutedText,
                BackColor = Surface,
                Dock = DockStyle.Fill,
                AutoEllipsis = true,
                AutoSizeMode = NativeLabelAutoSizeMode.None
            };
            layout.Controls.Add(trendLabel, 0, 3);

            if (showSparkline)
            {
                card.Sparkline = new SparklinePanel
                {
                    Dock = DockStyle.Fill,
                    Margin = new Padding(0, 2, 0, 0),
                    AccentColor = accent
                };
                layout.Controls.Add(card.Sparkline, 0, 4);
            }

            card.Controls.Add(layout);
            return card;
        }

        /// <summary>Apply brand styling to a list/dashboard grid in place.</summary>
        public static void StyleGrid(DataGridView grid)
        {
            grid.BackgroundColor = Surface;
            grid.BorderStyle = BorderStyle.None;
            grid.GridColor = Blend(Border, Surface, 0.35);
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
                Font = BodyStrongFont,
                Alignment = DataGridViewContentAlignment.MiddleLeft,
                Padding = new Padding(10, 0, 10, 0)
            };
            grid.DefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = Surface,
                ForeColor = Text,
                SelectionBackColor = ThemeManager.Current.Selection,
                SelectionForeColor = Text,
                Padding = new Padding(10, 0, 10, 0)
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
    /// Rounded surface card with a palette border and a layered soft
    /// shadow (elevation). Give it padding so children stay clear of
    /// the corners; the corners show the parent's background, so host
    /// it on a solid palette background (Cream / BackgroundAlt).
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

        /// <summary>Accent used by KPI cards (rule + sparkline).</summary>
        public Color AccentColor { get; set; } = BrandTheme.Primary;

        /// <summary>Sparkline hosted by this card, when created with one.</summary>
        public SparklinePanel? Sparkline { get; internal set; }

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
            var bounds = new Rectangle(0, 0, Width - 1, Height - 4);

            // Layered elevation shadow: wide faint halo + tighter core.
            foreach (var (offset, alpha) in new[] { (4, 26), (2, 44) })
            {
                var shadowBounds = new Rectangle(
                    offset / 2, offset, Width - offset - 1, Height - offset - 1);
                using var shadowPath = BrandTheme.RoundedRect(shadowBounds, CornerRadius);
                using var shadowBrush = new SolidBrush(Color.FromArgb(alpha, BrandTheme.PrimaryDark));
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
    /// Tiny bar sparkline (e.g. last 7 days of sales on a KPI card).
    /// Bars are palette-tinted, the latest bar carries the accent;
    /// values are display-only, never computed here.
    /// </summary>
    public class SparklinePanel : Panel
    {
        private IReadOnlyList<decimal> _values = Array.Empty<decimal>();

        public SparklinePanel()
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

        public Color AccentColor { get; set; } = BrandTheme.Primary;

        public IReadOnlyList<decimal> Values
        {
            get => _values;
            set
            {
                _values = value ?? Array.Empty<decimal>();
                Invalidate();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);
            if (_values.Count == 0 || Width < 20 || Height < 10)
                return;

            var max = Math.Max(1m, _values.Max());
            var slot = (float)Width / _values.Count;
            var barWidth = Math.Max(3f, slot * 0.58f);
            using var baseline = new Pen(BrandTheme.Border);
            g.DrawLine(baseline, 0, Height - 1, Width, Height - 1);

            for (var i = 0; i < _values.Count; i++)
            {
                var ratio = (float)(Math.Max(0m, _values[i]) / max);
                var barHeight = Math.Max(3f, (Height - 4) * ratio);
                var x = i * slot + (slot - barWidth) / 2f;
                var y = Height - 1 - barHeight;
                var color = i == _values.Count - 1
                    ? AccentColor
                    : BrandTheme.Blend(AccentColor, BrandTheme.Surface, 0.55);
                using var brush = new SolidBrush(color);
                using var path = BrandTheme.RoundedRect(
                    new Rectangle((int)x, (int)y, (int)barWidth, (int)barHeight), 3);
                g.FillPath(brush, path);
            }
        }
    }

    /// <summary>
    /// Friendly empty state: a simple owner-drawn tray/magnifier
    /// illustration over the (localized) message label, shown when a
    /// list or section has no rows.
    /// </summary>
    public class EmptyStatePanel : Panel
    {
        public EmptyStatePanel(string message)
        {
            BackColor = BrandTheme.Surface;
            DoubleBuffered = true;
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw |
                ControlStyles.UserPaint,
                true);

            var label = new NativeLabel
            {
                Text = message,
                Font = BrandTheme.BodyFont,
                BackColor = BrandTheme.Surface,
                ForeColor = BrandTheme.MutedText,
                Dock = DockStyle.Bottom,
                Height = 64,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Appearance =
                {
                    TextOptions =
                    {
                        HAlignment = NativeHorzAlignment.Center,
                        VAlignment = NativeVertAlignment.Top
                    }
                }
            };
            Controls.Add(label);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);
            if (Width < 120 || Height < 140)
                return;

            // Inbox tray with a magnifier, centered above the message.
            var cx = Width / 2;
            var cy = Math.Max(64, Height / 2 - 44);
            var tray = new Rectangle(cx - 52, cy - 30, 104, 62);
            using (var trayPath = BrandTheme.RoundedRect(tray, 12))
            using (var trayFill = new SolidBrush(BrandTheme.Blend(BrandTheme.Selection, BrandTheme.Surface, 0.35)))
            using (var trayPen = new Pen(BrandTheme.Blend(BrandTheme.Primary, BrandTheme.Surface, 0.35), 2f))
            {
                g.FillPath(trayFill, trayPath);
                g.DrawPath(trayPen, trayPath);
            }
            using (var slotPen = new Pen(BrandTheme.Blend(BrandTheme.Primary, BrandTheme.Surface, 0.35), 3f))
            {
                g.DrawLine(slotPen, cx - 30, cy + 12, cx - 12, cy + 12);
                g.DrawLine(slotPen, cx + 12, cy + 12, cx + 30, cy + 12);
            }
            var lens = new Rectangle(cx - 17, cy - 48, 34, 34);
            using (var lensFill = new SolidBrush(Color.FromArgb(90, BrandTheme.Accent)))
            using (var lensPen = new Pen(BrandTheme.PrimaryText, 3f))
            {
                g.FillEllipse(lensFill, lens);
                g.DrawEllipse(lensPen, lens);
                g.DrawLine(lensPen, cx + 12, cy - 18, cx + 26, cy - 4);
            }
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
            g.FillRectangle(accent, 0, Height - 4, Width, 4);
        }
    }
}
