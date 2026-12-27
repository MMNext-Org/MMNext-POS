using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using MMNextPOS.Application.Services;
using MMNextPOS.WinForms.Services;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// Split-tender dialog (POS standard): pay one bill with several
    /// methods — e.g. KBZPay part + cash part. Rules come from
    /// SplitPaymentService (change only from cash, non-cash never overpays,
    /// shortfall is credit only for a registered customer) and are shown
    /// live: applied / change / remaining.
    /// </summary>
    public sealed class SplitTenderDialog : AsyncFormBase
    {
        public static readonly string[] Methods =
            { "Cash", "Card", "Bank Transfer", "QR", "KBZPay", "WavePay", "Credit" };

        private readonly ISplitPaymentService _splitService;
        private readonly decimal _totalDue;
        private readonly bool _allowCredit;
        private readonly FlowLayoutPanel _rowsPanel;
        private readonly NativeLabel _summaryLabel;
        private readonly NativeLabel _errorLabel;
        private readonly NativeButton _okButton;
        private readonly List<TenderRow> _rows = new();

        /// <summary>Tenders chosen by the cashier (valid when DialogResult is OK).</summary>
        public IReadOnlyList<Tender> Tenders { get; private set; } = Array.Empty<Tender>();

        /// <summary>Evaluated split result (change / remaining / breakdown).</summary>
        public SplitPaymentResult? Result { get; private set; }

        private sealed class TenderRow
        {
            public required Panel Panel { get; init; }
            public required NativeComboBoxEdit MethodCombo { get; init; }
            public required NativeSpinEdit AmountEdit { get; init; }
            public required NativeTextEdit ReferenceEdit { get; init; }
        }

        public SplitTenderDialog(
            ISplitPaymentService splitService,
            decimal totalDue,
            bool allowCredit,
            IEnumerable<Tender>? existing = null)
        {
            _splitService = splitService ?? throw new ArgumentNullException(nameof(splitService));
            _totalDue = totalDue;
            _allowCredit = allowCredit;

            Text = "Split Payment";
            Size = new Size(640, 520);
            MinimumSize = new Size(580, 440);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = false;
            MinimizeBox = false;
            BackColor = BrandTheme.Cream;

            var card = new CardPanel { Dock = DockStyle.Fill, Margin = new Padding(14), Padding = new Padding(18) };
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 6 };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));  // title + total
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 8));   // accent
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));  // column captions
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));  // tender rows
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 74));  // summary + error
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));  // buttons

            var title = new NativeLabel
            {
                Text = $"Split Payment — Total due: {_totalDue:N2} Ks",
                Dock = DockStyle.Fill,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                BackColor = BrandTheme.Surface,
                Appearance = { ForeColor = BrandTheme.PrimaryText },
                Font = BrandTheme.HeadingFont
            };
            layout.Controls.Add(title, 0, 0);
            layout.Controls.Add(BrandTheme.CreateAccentBar(), 0, 1);
            layout.Controls.Add(new NativeLabel
            {
                Text = "Method                    Amount (Ks)              Reference (optional)",
                Dock = DockStyle.Fill,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                BackColor = BrandTheme.Surface,
                Appearance = { ForeColor = BrandTheme.MutedText },
                Font = new Font(BrandTheme.FontFamily, 9F, FontStyle.Bold)
            }, 0, 2);

            _rowsPanel = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoScroll = true,
                BackColor = BrandTheme.Surface
            };
            layout.Controls.Add(_rowsPanel, 0, 3);

            var summaryPanel = new Panel { Dock = DockStyle.Fill, BackColor = BrandTheme.Surface };
            _summaryLabel = new NativeLabel
            {
                Text = string.Empty,
                Dock = DockStyle.Top,
                Height = 44,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                BackColor = BrandTheme.Surface,
                Appearance = { ForeColor = BrandTheme.PrimaryText },
                Font = new Font(BrandTheme.FontFamily, 12F, FontStyle.Bold)
            };
            _errorLabel = new NativeLabel
            {
                Text = string.Empty,
                Dock = DockStyle.Fill,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                BackColor = BrandTheme.Surface,
                Appearance = { ForeColor = BrandTheme.DangerText },
                Font = BrandTheme.SmallFont
            };
            summaryPanel.Controls.Add(_errorLabel);
            summaryPanel.Controls.Add(_summaryLabel);
            layout.Controls.Add(summaryPanel, 0, 4);

            var buttons = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1 };
            buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
            buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 230));
            var addButton = new NativeButton
            {
                Text = "+ Add Tender",
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 6, 8, 0)
            };
            BrandTheme.StyleSecondaryButton(addButton);
            addButton.Click += (s, e) => AddRow("Cash", RemainingHint());
            buttons.Controls.Add(addButton, 0, 0);

            var okCancel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
            okCancel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55F));
            okCancel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45F));
            _okButton = new NativeButton
            {
                Text = "Use Split Payment",
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 6, 6, 0),
                Font = new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold)
            };
            BrandTheme.StylePrimaryButton(_okButton);
            _okButton.Click += (s, e) =>
            {
                Tenders = CollectTenders();
                DialogResult = DialogResult.OK;
            };
            var cancel = new NativeButton
            {
                Text = "Cancel",
                Dock = DockStyle.Fill,
                Margin = new Padding(6, 6, 0, 0)
            };
            BrandTheme.StyleGhostButton(cancel);
            cancel.Click += (s, e) => DialogResult = DialogResult.Cancel;
            okCancel.Controls.Add(_okButton, 0, 0);
            okCancel.Controls.Add(cancel, 1, 0);
            buttons.Controls.Add(okCancel, 2, 0);
            layout.Controls.Add(buttons, 0, 5);

            card.Controls.Add(layout);
            Controls.Add(card);

            var initial = existing?.Where(t => t.Amount > 0).ToList();
            if (initial != null && initial.Count > 0)
            {
                foreach (var tender in initial)
                    AddRow(tender.Method, tender.Amount, tender.ReferenceNo);
            }
            else
            {
                AddRow("Cash", _totalDue);
            }
            RefreshSummary();
        }

        private decimal RemainingHint()
        {
            var result = Evaluate();
            return result?.RemainingAmount > 0 ? result.RemainingAmount : 0m;
        }

        private void AddRow(string method, decimal amount, string? reference = null)
        {
            var panel = new Panel
            {
                Width = 540,
                Height = 44,
                Margin = new Padding(0, 0, 0, 4),
                BackColor = BrandTheme.Surface
            };
            var methodCombo = new NativeComboBoxEdit
            {
                Location = new Point(0, 6),
                Width = 150,
                Height = 32,
                Properties = { TextEditStyle = NativeTextEditStyle.DisableTextEditor }
            };
            methodCombo.Properties.Items.AddRange(Methods);
            methodCombo.Text = Methods.Contains(method, StringComparer.OrdinalIgnoreCase)
                ? Methods.First(m => string.Equals(m, method, StringComparison.OrdinalIgnoreCase))
                : "Cash";
            BrandTheme.StyleInput(methodCombo);

            var amountEdit = new NativeSpinEdit
            {
                Location = new Point(158, 6),
                Width = 150,
                Height = 32,
                Properties = { MinValue = 0, MaxValue = 999999999, Increment = 100, IsFloatValue = true }
            };
            amountEdit.Value = Math.Max(0m, amount);
            BrandTheme.StyleInput(amountEdit);

            var referenceEdit = new NativeTextEdit
            {
                Location = new Point(316, 6),
                Width = 130,
                Height = 32,
                Text = reference ?? string.Empty,
                Properties = { NullValuePrompt = "Ref no.", NullValuePromptShowForEmptyValue = true }
            };
            BrandTheme.StyleInput(referenceEdit);

            var row = new TenderRow
            {
                Panel = panel,
                MethodCombo = methodCombo,
                AmountEdit = amountEdit,
                ReferenceEdit = referenceEdit
            };

            var exactButton = new NativeButton
            {
                Text = "Exact",
                Location = new Point(452, 6),
                Width = 52,
                Height = 48,
                ToolTip = "Fill the remaining balance"
            };
            BrandTheme.StyleGhostButton(exactButton);
            exactButton.Click += (s, e) =>
            {
                var others = CollectTenders(except: row).Sum(t => t.Amount);
                amountEdit.Value = Math.Max(0m, _totalDue - others);
                RefreshSummary();
            };

            var removeButton = new NativeButton
            {
                Text = "✕",
                Location = new Point(508, 6),
                Width = 32,
                Height = 48,
                ToolTip = "Remove this tender"
            };
            BrandTheme.StyleDangerOutlineButton(removeButton);
            removeButton.Click += (s, e) =>
            {
                if (_rows.Count <= 1) return;
                _rows.Remove(row);
                _rowsPanel.Controls.Remove(panel);
                panel.Dispose();
                RefreshSummary();
            };

            methodCombo.SelectedIndexChanged += (s, e) => RefreshSummary();
            amountEdit.EditValueChanged += (s, e) => RefreshSummary();

            panel.Controls.Add(methodCombo);
            panel.Controls.Add(amountEdit);
            panel.Controls.Add(referenceEdit);
            panel.Controls.Add(exactButton);
            panel.Controls.Add(removeButton);
            _rows.Add(row);
            _rowsPanel.Controls.Add(panel);
            RefreshSummary();
        }

        private IReadOnlyList<Tender> CollectTenders(TenderRow? except = null)
            => _rows
                .Where(r => !ReferenceEquals(r, except) && r.AmountEdit.Value > 0)
                .Select(r => new Tender(
                    r.MethodCombo.Text?.Trim() ?? "Cash",
                    r.AmountEdit.Value,
                    string.IsNullOrWhiteSpace(r.ReferenceEdit.Text) ? null : r.ReferenceEdit.Text.Trim()))
                .ToList();

        private SplitPaymentResult? Evaluate()
        {
            var tenders = CollectTenders();
            if (tenders.Count == 0) return null;
            return _splitService.Evaluate(_totalDue, tenders, _allowCredit);
        }

        private void RefreshSummary()
        {
            if (_summaryLabel == null || _okButton == null) return;
            Result = Evaluate();
            if (Result == null)
            {
                _summaryLabel.Text = $"Remaining: {_totalDue:N2} Ks";
                _errorLabel.Text = FormLocalizer.TranslateMessage("Add at least one tender.");
                _okButton.Enabled = false;
                return;
            }
            _summaryLabel.Text =
                $"Applied: {Result.AppliedTotal:N2}   Change: {Result.ChangeAmount:N2}   Remaining: {Result.RemainingAmount:N2} Ks";
            _summaryLabel.Appearance.ForeColor = Result.RemainingAmount > 0
                ? BrandTheme.Danger : BrandTheme.Primary;
            _errorLabel.Text = Result.Errors.Count > 0
                ? string.Join(" ", Result.Errors)
                : Result.RemainingAmount > 0
                    ? "Remaining balance will stay as customer outstanding (credit)."
                    : string.Empty;
            _okButton.Enabled = Result.IsValid;
        }
    }
}
