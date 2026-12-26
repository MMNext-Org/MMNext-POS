using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using MMNextPOS.WinForms.Services;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// Shared commercial-POS building blocks for the list pages (Sale
    /// Drafts, Sales Returns, Customers, Outstanding, Sale Price History),
    /// matching the Sales / Cash Shift pages: KPI summary strip, filter
    /// bar with touch-size combos, and coloured status badges. All colours
    /// come from <see cref="BrandTheme"/> so the 5 themes keep working,
    /// and every caption is an English dictionary key that
    /// <see cref="FormLocalizer"/> translates to Myanmar.
    /// </summary>
    internal static class CommercialListUi
    {
        public const int TouchHeight = 48;

        public static string Money(decimal value) => $"{value:#,##0} Ks";

        public static string Count(int value) => value.ToString("#,##0");

        /// <summary>
        /// Appends a KPI strip (one card per title/accent pair) on its own
        /// toolbar row and returns the value labels in the same order.
        /// </summary>
        public static NativeLabel[] AttachKpiStrip(Panel toolbar, params (string Title, Color Accent)[] cards)
        {
            var flow = toolbar.Controls.OfType<FlowLayoutPanel>().First();
            var strip = new TableLayoutPanel
            {
                Width = 1120,
                Height = 104,
                ColumnCount = cards.Length,
                RowCount = 1,
                BackColor = BrandTheme.Surface,
                Margin = new Padding(4, 2, 4, 4),
                Padding = new Padding(2)
            };
            for (var i = 0; i < cards.Length; i++)
                strip.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / cards.Length));

            var values = new NativeLabel[cards.Length];
            for (var i = 0; i < cards.Length; i++)
            {
                var card = BrandTheme.CreateKpiCard(cards[i].Title, cards[i].Accent, out var valueLabel);
                valueLabel.Font = new Font(BrandTheme.FontFamily, 16F, FontStyle.Bold);
                valueLabel.Text = "—";
                values[i] = valueLabel;
                strip.Controls.Add(card, i, 0);
            }

            flow.Controls.Add(strip);
            flow.SetFlowBreak(strip, true);
            return values;
        }

        /// <summary>Appends an empty filter bar row to the toolbar.</summary>
        public static FlowLayoutPanel AttachFilterBar(Panel toolbar, int height = 58)
        {
            var flow = toolbar.Controls.OfType<FlowLayoutPanel>().First();
            var bar = new FlowLayoutPanel
            {
                Width = 1120,
                Height = height,
                WrapContents = true,
                FlowDirection = FlowDirection.LeftToRight,
                Padding = new Padding(4, 6, 4, 2),
                BackColor = BrandTheme.Surface,
                Margin = new Padding(4, 2, 4, 2)
            };
            flow.Controls.Add(bar);
            flow.SetFlowBreak(bar, true);
            return bar;
        }

        /// <summary>Adds a labelled touch-size filter combo to a filter bar.</summary>
        public static NativeComboBoxEdit AddFilterCombo(
            FlowLayoutPanel bar, string label, int width, params string[] items)
        {
            bar.Controls.Add(new NativeLabel
            {
                Text = label + ":",
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Size = new Size(110, TouchHeight),
                Font = new Font(BrandTheme.FontFamily, 10F, FontStyle.Bold),
                ForeColor = BrandTheme.Text,
                BackColor = BrandTheme.Surface,
                TextAlign = ContentAlignment.MiddleRight,
                Margin = new Padding(8, 2, 2, 2)
            });
            var combo = new NativeComboBoxEdit
            {
                Width = width,
                Height = TouchHeight,
                Margin = new Padding(2, 2, 8, 2),
                Properties = { TextEditStyle = NativeTextEditStyle.DisableTextEditor }
            };
            BrandTheme.StyleInput(combo);
            if (items.Length > 0)
            {
                combo.Properties.Items.AddRange(items);
                combo.SelectedIndex = 0;
            }
            bar.Controls.Add(combo);
            return combo;
        }

        /// <summary>Coloured badge cell: tinted background, bold centred text.</summary>
        public static void Badge(DataGridViewCellStyle? style, Color accent, Color? foreColor = null)
        {
            if (style == null) return;
            style.BackColor = BrandTheme.Blend(accent, BrandTheme.Surface, 0.80);
            style.ForeColor = foreColor ?? BrandTheme.Text;
            style.Font = new Font(BrandTheme.FontFamily, 10.5F, FontStyle.Bold);
            style.Alignment = DataGridViewContentAlignment.MiddleCenter;
        }

        /// <summary>Standard status badge colours shared across pages.</summary>
        public static void StatusBadge(DataGridViewCellStyle? style, string? status)
        {
            switch (status)
            {
                case "Completed":
                case "Active":
                case "Paid":
                case "Closed":
                case "Balanced":
                    Badge(style, BrandTheme.Primary, BrandTheme.PrimaryDark);
                    break;
                case "Voided":
                case "Cancelled":
                case "Overdue":
                case "Inactive":
                    Badge(style, BrandTheme.Danger, BrandTheme.Danger);
                    break;
                case "Draft":
                case "Hold":
                case "Open":
                case "Returned":
                case "PartiallyReturned":
                case "Stale":
                    Badge(style, BrandTheme.Warning);
                    break;
                default:
                    Badge(style, BrandTheme.CreamAlt, BrandTheme.MutedText);
                    break;
            }
        }

        /// <summary>Right-aligned money column.</summary>
        public static DataGridViewTextBoxColumn MoneyColumn(string property, string header, int width) =>
            new()
            {
                DataPropertyName = property,
                HeaderText = header,
                Width = width,
                DefaultCellStyle =
                {
                    Format = "#,##0",
                    Alignment = DataGridViewContentAlignment.MiddleRight
                }
            };

        public static DataGridViewTextBoxColumn TextColumn(string property, string header, int width) =>
            new() { DataPropertyName = property, HeaderText = header, Width = width };
    }
}
