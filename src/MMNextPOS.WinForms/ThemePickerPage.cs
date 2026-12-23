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

            var header = new GradientHeaderPanel
            {
                Dock = DockStyle.Top,
                Height = 84,
                Padding = new Padding(16, 12, 16, 14)
            };
            var title = new Label
            {
                Text = "🎨 Theme ရွေးချယ်ရန်",
                Dock = DockStyle.Top,
                Height = 34,
                Font = BrandTheme.TitleFont,
                ForeColor = Color.White,
                BackColor = Color.Transparent
            };
            var subtitle = new Label
            {
                Text = "Theme တစ်ခုကို နှိပ်လိုက်တာနဲ့ app တစ်ခုလုံး ချက်ချင်း ပြောင်းသွားမယ်",
                Dock = DockStyle.Fill,
                Font = FontHelper.CreateMyanmarFont(9.5F),
                ForeColor = BrandTheme.Accent,
                BackColor = Color.Transparent
            };
            header.Controls.Add(subtitle);
            header.Controls.Add(title);

            _cards.Dock = DockStyle.Fill;
            _cards.AutoScroll = true;
            _cards.Padding = new Padding(16);
            _cards.BackColor = BrandTheme.Cream;
            foreach (var palette in ThemeManager.Palettes)
                _cards.Controls.Add(CreateCard(palette));

            _status = new Label
            {
                Dock = DockStyle.Bottom,
                Height = 30,
                Font = FontHelper.CreateMyanmarFont(9.5F),
                ForeColor = BrandTheme.MutedText,
                Padding = new Padding(16, 6, 0, 0),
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
            _status.ForeColor = palette.MutedText;
            BackColor = palette.Background;
            _cards.BackColor = palette.Background;
            // Rebuild: ThemeManager's recolor pass remaps exact palette
            // colors, which would corrupt each card's own preview.
            _cards.SuspendLayout();
            while (_cards.Controls.Count > 0)
            {
                var old = _cards.Controls[0];
                _cards.Controls.RemoveAt(0);
                old.Dispose();
            }
            foreach (var item in ThemeManager.Palettes)
                _cards.Controls.Add(CreateCard(item));
            _cards.ResumeLayout();
        }

        private Panel CreateCard(ThemePalette palette)
        {
            var card = new Panel
            {
                Width = 304,
                Height = 196,
                Margin = new Padding(0, 0, 14, 14),
                BackColor = palette.Surface,
                Cursor = Cursors.Hand
            };
            var hovered = false;
            card.Paint += (_, e) =>
            {
                var selected = ThemeManager.Current.Code == palette.Code;
                e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using var path = BrandTheme.RoundedRect(
                    new Rectangle(1, 1, card.Width - 3, card.Height - 3), 12);
                using var pen = new Pen(
                    selected ? palette.Accent : hovered ? palette.Primary : palette.Border,
                    selected ? 3 : hovered ? 2 : 1);
                e.Graphics.DrawPath(pen, path);
            };
            card.MouseEnter += (_, _) => { hovered = true; card.Invalidate(); };
            card.MouseLeave += (_, _) => { hovered = false; card.Invalidate(); };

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
            BrandTheme.ApplyRoundedCorners(sampleButton, 7);
            preview.Controls.Add(sampleButton);
            preview.Controls.Add(sampleCard);
            preview.Controls.Add(headerBar);
            preview.Controls.Add(sidebar);

            var name = new Label
            {
                Text = (ThemeManager.Current.Code == palette.Code ? "✓ " : string.Empty) + palette.Name,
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
                Font = FontHelper.CreateMyanmarFont(9.5F),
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
                var swatch = new Panel
                {
                    Width = 28,
                    Height = 18,
                    Margin = new Padding(0, 0, 6, 0),
                    BackColor = color
                };
                BrandTheme.ApplyRoundedCorners(swatch, 5);
                swatches.Controls.Add(swatch);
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
