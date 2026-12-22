using System;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// Appearance page: pick one of the built-in themes. Each card previews
    /// the palette (sidebar / primary / accent / background swatches);
    /// clicking applies it to the whole app immediately and persists the
    /// choice (device file via ThemeManager, mirrored to the SystemSetting
    /// "UI.Theme" row when reachable).
    /// </summary>
    public sealed class ThemePickerPage : AsyncFormBase
    {
        private readonly ISystemSettingService? _settings;
        private readonly FlowLayoutPanel _cards = new();
        private Label _status = null!;

        public ThemePickerPage(ISystemSettingService? settings = null)
        {
            _settings = settings;
            InitializeComponent();
            ThemeManager.ThemeChanged += OnThemeChanged;
            FormClosed += (_, _) => ThemeManager.ThemeChanged -= OnThemeChanged;
        }

        private void InitializeComponent()
        {
            Text = "Appearance";
            BackColor = BrandTheme.Cream;
            Font = BrandTheme.BodyFont;

            var header = new Panel
            {
                Dock = DockStyle.Top,
                Height = 76,
                BackColor = BrandTheme.Primary,
                Padding = new Padding(BrandTheme.Spacing, 10, BrandTheme.Spacing, 10)
            };
            var title = new Label
            {
                Text = "🎨 Theme ရွေးချယ်ရန်",
                Dock = DockStyle.Top,
                Height = 34,
                Font = BrandTheme.TitleFont,
                ForeColor = Color.White
            };
            var subtitle = new Label
            {
                Text = "Theme တစ်ခုကို နှိပ်လိုက်တာနဲ့ app တစ်ခုလုံး ချက်ချင်း ပြောင်းသွားမယ်",
                Dock = DockStyle.Fill,
                Font = BrandTheme.SmallFont,
                ForeColor = BrandTheme.SidebarText
            };
            header.Controls.Add(subtitle);
            header.Controls.Add(title);

            _cards.Dock = DockStyle.Fill;
            _cards.AutoScroll = true;
            _cards.Padding = new Padding(BrandTheme.Spacing);
            _cards.BackColor = BrandTheme.Cream;
            foreach (var palette in ThemeManager.Palettes)
                _cards.Controls.Add(CreateCard(palette));

            _status = new Label
            {
                Dock = DockStyle.Bottom,
                Height = 30,
                Font = BrandTheme.SmallFont,
                ForeColor = BrandTheme.MutedText,
                Padding = new Padding(BrandTheme.Spacing, 6, 0, 0),
                Text = StatusText()
            };

            Controls.Add(_cards);
            Controls.Add(_status);
            Controls.Add(header);
        }

        private string StatusText() =>
            $"လက်ရှိ theme: {ThemeManager.Current.Name}";

        private void OnThemeChanged(ThemePalette palette)
        {
            if (IsDisposed) return;
            _status.Text = StatusText();
            _cards.BackColor = palette.Background;
            foreach (Control card in _cards.Controls)
                card.Invalidate();
        }

        private Panel CreateCard(ThemePalette palette)
        {
            var card = new Panel
            {
                Width = 300,
                Height = 190,
                Margin = new Padding(0, 0, BrandTheme.Spacing, BrandTheme.Spacing),
                BackColor = palette.Surface,
                Cursor = Cursors.Hand
            };
            card.Paint += (_, e) =>
            {
                var selected = ThemeManager.Current.Code == palette.Code;
                using var pen = new Pen(
                    selected ? palette.Accent : palette.Border, selected ? 3 : 1);
                e.Graphics.DrawRectangle(pen, 1, 1, card.Width - 3, card.Height - 3);
            };

            // Mini shell preview: sidebar strip + content area + header bar.
            var preview = new Panel
            {
                Dock = DockStyle.Top,
                Height = 92,
                BackColor = palette.Background,
                Margin = new Padding(10)
            };
            var sidebar = new Panel
            {
                Dock = DockStyle.Left,
                Width = 64,
                BackColor = palette.Sidebar
            };
            var selectedItem = new Panel
            {
                Dock = DockStyle.Top,
                Height = 22,
                BackColor = palette.SidebarSelected
            };
            var accentBar = new Panel
            {
                Dock = DockStyle.Left,
                Width = 4,
                BackColor = palette.Accent
            };
            selectedItem.Controls.Add(accentBar);
            sidebar.Controls.Add(selectedItem);
            var headerBar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 24,
                BackColor = palette.Primary
            };
            var sampleButton = new Panel
            {
                Width = 92,
                Height = 26,
                Left = 78,
                Top = 52,
                BackColor = palette.ButtonPrimary
            };
            var sampleCard = new Panel
            {
                Width = 120,
                Height = 34,
                Left = 78,
                Top = 30,
                BackColor = palette.Surface
            };
            preview.Controls.Add(sampleButton);
            preview.Controls.Add(sampleCard);
            preview.Controls.Add(headerBar);
            preview.Controls.Add(sidebar);

            var name = new Label
            {
                Text = palette.Name,
                Dock = DockStyle.Top,
                Height = 28,
                Font = BrandTheme.HeadingFont,
                ForeColor = palette.Text,
                Padding = new Padding(12, 6, 0, 0)
            };
            var description = new Label
            {
                Text = palette.Description,
                Dock = DockStyle.Top,
                Height = 42,
                Font = BrandTheme.SmallFont,
                ForeColor = palette.MutedText,
                Padding = new Padding(12, 0, 8, 0)
            };
            var swatches = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 26,
                Padding = new Padding(12, 2, 0, 0)
            };
            foreach (var color in new[]
                     {
                         palette.Primary, palette.Accent, palette.Sidebar,
                         palette.Background, palette.GridHeader
                     })
            {
                swatches.Controls.Add(new Panel
                {
                    Width = 26,
                    Height = 18,
                    Margin = new Padding(0, 0, 6, 0),
                    BackColor = color,
                    BorderStyle = BorderStyle.FixedSingle
                });
            }

            card.Controls.Add(swatches);
            card.Controls.Add(description);
            card.Controls.Add(name);
            card.Controls.Add(preview);

            void Apply(object? sender, EventArgs e) => _ = ApplyAsync(palette);
            card.Click += Apply;
            foreach (Control child in card.Controls)
                child.Click += Apply;
            preview.Click += Apply;
            return card;
        }

        private async Task ApplyAsync(ThemePalette palette)
        {
            ThemeManager.SetTheme(palette);
            if (_settings == null) return;
            try
            {
                var existing = await _settings.GetByKeyAsync(
                    ThemeManager.SettingKey, CancellationToken);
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
            catch
            {
                // Device-file persistence already saved the choice; the
                // database mirror is best-effort.
            }
        }
    }
}
