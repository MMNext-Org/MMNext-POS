using System;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.WinForms.Services;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// Appearance page: pick one of the built-in themes. Each card previews
    /// the palette (sidebar / primary / accent / background swatches);
    /// clicking applies it to the whole app immediately and persists the
    /// choice (device file via ThemeManager, mirrored to the SystemSetting
    /// "UI.Theme" row when reachable). The active theme is marked with a
    /// thick accent border, a check badge and a filled "✓ Selected" footer.
    /// </summary>
    public sealed class ThemePickerPage : AsyncFormBase
    {
        private readonly ISystemSettingService? _settings;
        private readonly FlowLayoutPanel _cards = new();
        private Panel _statusPanel = null!;
        private Label _statusCaption = null!;
        private Label _statusName = null!;
        private int _applyVersion;

        public ThemePickerPage(ISystemSettingService? settings = null)
        {
            _settings = settings;
            InitializeComponent();
            ThemeManager.ThemeChanged += OnThemeChanged;
            // Disposed, not only FormClosed: this page is embedded in
            // the shell and may be disposed without ever closing as a
            // top-level form, which leaked the static subscription.
            Disposed += (_, _) => ThemeManager.ThemeChanged -= OnThemeChanged;
        }

        private void InitializeComponent()
        {
            Text = "Appearance";
            BackColor = BrandTheme.Cream;
            Font = BrandTheme.BodyFont;

            var header = new GradientHeaderPanel
            {
                Dock = DockStyle.Top,
                Height = 92,
                Padding = new Padding(20, 14, 20, 16)
            };
            var title = new Label
            {
                Text = "🎨 Choose Theme",
                Dock = DockStyle.Top,
                Height = 38,
                Font = BrandTheme.TitleFont,
                ForeColor = BrandTheme.OnPrimary,
                BackColor = Color.Transparent
            };
            var subtitle = new Label
            {
                Text = "Tap a theme to apply it to the whole app instantly",
                Dock = DockStyle.Fill,
                Font = BrandTheme.SmallFont,
                ForeColor = BrandTheme.Accent,
                BackColor = Color.Transparent
            };
            header.Controls.Add(subtitle);
            header.Controls.Add(title);

            _cards.Dock = DockStyle.Fill;
            _cards.AutoScroll = true;
            _cards.Padding = new Padding(20);
            _cards.BackColor = BrandTheme.Cream;
            foreach (var palette in ThemeManager.Palettes)
                _cards.Controls.Add(CreateCard(palette));

            // Status bar: static caption (dictionary key, localizes) plus
            // the current theme name (proper noun, updated on change).
            _statusPanel = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 52,
                BackColor = BrandTheme.Surface,
                Padding = new Padding(20, 0, 20, 0)
            };
            _statusName = new Label
            {
                Text = ThemeManager.Current.Name,
                Dock = DockStyle.Fill,
                Font = BrandTheme.TouchButtonFont,
                ForeColor = BrandTheme.PrimaryText,
                BackColor = BrandTheme.Surface,
                TextAlign = ContentAlignment.MiddleLeft
            };
            _statusCaption = new Label
            {
                Text = "Current Theme:",
                Dock = DockStyle.Left,
                AutoSize = true,
                Font = BrandTheme.BodyStrongFont,
                ForeColor = BrandTheme.MutedText,
                BackColor = BrandTheme.Surface,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(0, 0, 8, 0)
            };
            _statusPanel.Controls.Add(_statusName);
            _statusPanel.Controls.Add(_statusCaption);

            Controls.Add(_cards);
            Controls.Add(_statusPanel);
            Controls.Add(header);

            // Re-assert the dynamic status name when shown again
            // (localization restores captured control text).
            VisibleChanged += (_, _) =>
            {
                if (Visible) _statusName.Text = ThemeManager.Current.Name;
            };
        }

        private void OnThemeChanged(ThemePalette palette)
        {
            if (IsDisposed) return;
            if (InvokeRequired)
            {
                BeginInvoke(new Action(() => OnThemeChanged(palette)));
                return;
            }
            _statusName.Text = palette.Name;
            _statusName.ForeColor = palette.PrimaryDark;
            _statusName.BackColor = palette.Surface;
            _statusCaption.ForeColor = palette.MutedText;
            _statusCaption.BackColor = palette.Surface;
            _statusPanel.BackColor = palette.Surface;
            BackColor = palette.Background;
            _cards.BackColor = palette.Background;
            // Rebuild: ThemeManager's recolor pass remaps exact palette
            // colors, which would corrupt each card's own preview.
            _cards.SuspendLayout();
            try
            {
                while (_cards.Controls.Count > 0)
                {
                    var old = _cards.Controls[0];
                    _cards.Controls.RemoveAt(0);
                    old.Dispose();
                }
                foreach (var item in ThemeManager.Palettes)
                    _cards.Controls.Add(CreateCard(item));
            }
            finally
            {
                _cards.ResumeLayout();
            }
            // Fresh cards carry English captions; localize them now.
            // Status name is set again after: Localize restores the
            // originally captured text of existing controls.
            FormLocalizer.Localize(this);
            _statusName.Text = palette.Name;
        }

        private Panel CreateCard(ThemePalette palette)
        {
            var selected = ThemeManager.Current.Code == palette.Code;
            var card = new Panel
            {
                Width = 320,
                Height = 258,
                Margin = new Padding(0, 0, 16, 16),
                BackColor = palette.Surface,
                Cursor = Cursors.Hand
            };
            var hovered = false;
            card.Paint += (_, e) =>
            {
                e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using var path = BrandTheme.RoundedRect(
                    new Rectangle(2, 2, card.Width - 5, card.Height - 5), 14);
                using var pen = new Pen(
                    selected ? palette.Accent : hovered ? palette.Primary : palette.Border,
                    selected ? 4 : hovered ? 3 : 1);
                e.Graphics.DrawPath(pen, path);

                if (selected)
                {
                    // Filled check badge overlapping the preview corner.
                    var badge = new Rectangle(card.Width - 52, 14, 38, 38);
                    using var fill = new SolidBrush(palette.Accent);
                    e.Graphics.FillEllipse(fill, badge);
                    using var ring = new Pen(palette.Surface, 3);
                    e.Graphics.DrawEllipse(ring, badge);
                    using var checkFont = BrandTheme.HeadingLargeFont;
                    using var checkBrush = new SolidBrush(BrandTheme.OnPrimary);
                    using var format = new StringFormat
                    {
                        Alignment = StringAlignment.Center,
                        LineAlignment = StringAlignment.Center
                    };
                    e.Graphics.DrawString("✓", checkFont, checkBrush, badge, format);
                }
            };

            // Mini shell preview: sidebar strip + content area + header bar.
            var preview = new Panel
            {
                Dock = DockStyle.Top,
                Height = 104,
                BackColor = palette.Background
            };
            var sidebar = new Panel
            {
                Dock = DockStyle.Left,
                Width = 72,
                BackColor = palette.Sidebar,
                Padding = new Padding(0, 30, 0, 0)
            };
            var selectedItem = new Panel
            {
                Dock = DockStyle.Top,
                Height = 24,
                BackColor = palette.SidebarSelected
            };
            var accentBar = new Panel
            {
                Dock = DockStyle.Left,
                Width = 5,
                BackColor = palette.Accent
            };
            selectedItem.Controls.Add(accentBar);
            var menuRow1 = new Panel
            {
                Dock = DockStyle.Top,
                Height = 24,
                BackColor = BrandTheme.Blend(palette.Sidebar, palette.SidebarText, 0.16)
            };
            var menuRow2 = new Panel
            {
                Dock = DockStyle.Top,
                Height = 24,
                BackColor = BrandTheme.Blend(palette.Sidebar, palette.SidebarText, 0.08)
            };
            sidebar.Controls.Add(menuRow2);
            sidebar.Controls.Add(menuRow1);
            sidebar.Controls.Add(selectedItem);

            var headerBar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 26,
                BackColor = palette.Primary
            };
            var sampleCard = new Panel
            {
                Width = 150,
                Height = 38,
                Left = 88,
                Top = 38,
                BackColor = palette.Surface
            };
            var sampleLine1 = new Panel
            {
                Width = 96,
                Height = 8,
                Left = 12,
                Top = 10,
                BackColor = BrandTheme.Blend(palette.Surface, palette.Text, 0.45)
            };
            var sampleLine2 = new Panel
            {
                Width = 64,
                Height = 8,
                Left = 12,
                Top = 23,
                BackColor = palette.Accent
            };
            sampleCard.Controls.Add(sampleLine1);
            sampleCard.Controls.Add(sampleLine2);
            BrandTheme.ApplyRoundedCorners(sampleCard, 7);

            var sampleButton = new Panel
            {
                Width = 104,
                Height = 28,
                Left = 88,
                Top = 66,
                BackColor = palette.ButtonPrimary
            };
            var sampleButtonText = new Label
            {
                Text = "PAY",
                Dock = DockStyle.Fill,
                Font = BrandTheme.CaptionStrongFont,
                ForeColor = BrandTheme.OnPrimary,
                BackColor = Color.Transparent,
                TextAlign = ContentAlignment.MiddleCenter
            };
            sampleButton.Controls.Add(sampleButtonText);
            BrandTheme.ApplyRoundedCorners(sampleButton, 7);

            preview.Controls.Add(sampleButton);
            preview.Controls.Add(sampleCard);
            preview.Controls.Add(headerBar);
            preview.Controls.Add(sidebar);

            var name = new Label
            {
                Text = (selected ? "✓ " : string.Empty) + palette.Name,
                Dock = DockStyle.Top,
                Height = 34,
                Font = BrandTheme.SubtitleFont,
                ForeColor = selected ? palette.PrimaryDark : palette.Text,
                BackColor = palette.Surface,
                Padding = new Padding(14, 8, 0, 0)
            };
            var description = new Label
            {
                Text = palette.Description,
                Dock = DockStyle.Top,
                Height = 42,
                Font = BrandTheme.CaptionFont,
                ForeColor = palette.MutedText,
                BackColor = palette.Surface,
                Padding = new Padding(14, 0, 10, 0)
            };
            var swatches = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 30,
                BackColor = palette.Surface,
                Padding = new Padding(14, 3, 0, 0)
            };
            foreach (var color in new[]
                     {
                         palette.Primary, palette.Accent, palette.Sidebar,
                         palette.Background, palette.GridHeader
                     })
            {
                var swatch = new Panel
                {
                    Width = 36,
                    Height = 22,
                    Margin = new Padding(0, 0, 7, 0),
                    BackColor = color
                };
                BrandTheme.ApplyRoundedCorners(swatch, 6);
                swatches.Controls.Add(swatch);
            }

            // Touch-size footer: filled accent when this theme is active.
            var footer = new Label
            {
                Text = selected ? "✓ Selected" : "Tap to Apply",
                Dock = DockStyle.Bottom,
                Height = CommercialListUi.TouchHeight,
                Font = BrandTheme.BodyStrongFont,
                ForeColor = selected ? palette.PrimaryDark : palette.MutedText,
                BackColor = selected ? palette.Accent : palette.BackgroundAlt,
                TextAlign = ContentAlignment.MiddleCenter,
                Cursor = Cursors.Hand
            };

            card.Controls.Add(footer);
            card.Controls.Add(swatches);
            card.Controls.Add(description);
            card.Controls.Add(name);
            card.Controls.Add(preview);

            void Apply(object? sender, EventArgs e) => _ = ApplyAsync(palette);
            WireCard(card, Apply,
                () => { hovered = true; card.Invalidate(); },
                () =>
                {
                    // Only clear hover once the pointer leaves the card
                    // bounds (moving onto a child is not leaving).
                    if (!card.ClientRectangle.Contains(card.PointToClient(Cursor.Position)))
                    {
                        hovered = false;
                        card.Invalidate();
                    }
                });
            return card;
        }

        /// <summary>
        /// Wires click + hover on the card and every nested preview
        /// control, so tapping anywhere on the card applies the theme.
        /// </summary>
        private static void WireCard(Control control, EventHandler apply, Action enter, Action leave)
        {
            control.Click += apply;
            control.MouseEnter += (_, _) => enter();
            control.MouseLeave += (_, _) => leave();
            foreach (Control child in control.Controls)
                WireCard(child, apply, enter, leave);
        }

        private async Task ApplyAsync(ThemePalette palette)
        {
            // Rapid taps race the database mirror: only the latest
            // tap may write, otherwise an older write finishing last
            // resurrects the previous theme on next start.
            var version = ++_applyVersion;
            ThemeManager.SetTheme(palette);
            if (_settings == null) return;
            try
            {
                var existing = await _settings.GetByKeyAsync(
                    ThemeManager.SettingKey, CancellationToken);
                if (version != _applyVersion ||
                    ThemeManager.Current.Code != palette.Code)
                    return;
                if (existing == null)
                {
                    await _settings.AddAsync(new SystemSetting
                    {
                        Key = ThemeManager.SettingKey,
                        Value = palette.Code,
                        Category = "Theme",
                        Description = "Selected UI theme palette code"
                    }, CancellationToken);
                }
                else if (existing.Value != palette.Code)
                {
                    existing.Value = palette.Code;
                    await _settings.UpdateAsync(existing, CancellationToken);
                }
            }
            catch (OperationCanceledException)
            {
                // Page closing; device file already saved the choice.
            }
            catch
            {
                // Device-file persistence already saved the choice; the
                // database mirror is best-effort.
            }
        }
    }
}
