using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Extensions.DependencyInjection;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure.Repositories;
using MMNextPOS.WinForms.Reports.Engine;
using MMNextPOS.WinForms.Services;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// Cash shift screen to commercial POS standard: shift status header
    /// (cashier / terminal / opened / live duration / float), live KPI
    /// summary (cash sales, card/QR sales, refunds, cash in/out, expected
    /// cash), Myanmar denomination counting with live variance
    /// (Over/Short/Balanced, reason mandatory when variance != 0), cash
    /// in/out with mandatory reason + manager approval for money out and
    /// a movement history, X-report (mid-shift read) / Z-report (close
    /// once) with thermal print preview + PDF export, and a shift history
    /// list filtered by date/cashier. Expected cash is always derived by
    /// CashShiftService from drawer activity — never typed.
    /// </summary>
    public sealed class CashShiftPage : AsyncFormBase
    {
        private readonly ICashShiftRepository _shiftRepo;
        private readonly ICashMovementRepository _movementRepo;
        private readonly ICashShiftService _shiftService;
        private readonly ISaleRepository _saleRepo;
        private readonly IPaymentRepository _paymentRepo;
        private readonly IUserRepository _userRepo;
        private readonly IUserSession _userSession;
        private readonly IServiceProvider _serviceProvider;

        private CashShift? _openShift;
        private decimal _cardQrSales;
        private bool _loaded;
        private bool _refreshing;
        private readonly System.Windows.Forms.Timer _clockTimer = new() { Interval = 1000 };
        private readonly System.Windows.Forms.Timer _liveTimer = new() { Interval = 30000 };

        private NativeLabel _statusLabel = null!;
        private NativeLabel _badgeLabel = null!;
        private NativeLabel _kpiCashSales = null!;
        private NativeLabel _kpiCardQr = null!;
        private NativeLabel _kpiRefunds = null!;
        private NativeLabel _kpiCashIn = null!;
        private NativeLabel _kpiCashOut = null!;
        private NativeLabel _kpiExpected = null!;
        private NativeSpinEdit _floatEdit = null!;
        private NativeButton _openButton = null!;
        private NativeComboBoxEdit _movementTypeCombo = null!;
        private NativeSpinEdit _movementAmountEdit = null!;
        private NativeTextEdit _movementReasonEdit = null!;
        private NativeButton _movementButton = null!;
        private DataGridView _movementGrid = null!;
        private NativeTextEdit _closeNotesEdit = null!;
        private NativeButton _xButton = null!;
        private NativeButton _zButton = null!;
        private NativeButton _printButton = null!;
        private NativeButton _pdfButton = null!;
        private NativeLabel _countedLabel = null!;
        private NativeLabel _varianceLabel = null!;
        private TextBox _reportBox = null!;
        private DateTimePicker _historyFrom = null!;
        private DateTimePicker _historyTo = null!;
        private ComboBox _historyCashier = null!;
        private DataGridView _historyGrid = null!;
        private readonly Dictionary<decimal, NativeSpinEdit> _denominationEdits = new();
        private readonly Dictionary<decimal, NativeLabel> _denominationSubtotals = new();
        private Dictionary<int, string> _userNames = new();
        private ShiftReport? _lastReport;
        private CashShift? _lastReportShift;

        private sealed record MovementRow(string Time, string Type, decimal Amount, string Reason);
        private sealed record HistoryRow(
            int Id, string Cashier, string Opened, string Closed, decimal Float,
            decimal CashSales, decimal Expected, string Counted, string Variance, string Status);

        public CashShiftPage(
            ICashShiftRepository shiftRepo,
            ICashMovementRepository movementRepo,
            ICashShiftService shiftService,
            ISaleRepository saleRepo,
            IPaymentRepository paymentRepo,
            IUserRepository userRepo,
            IUserSession userSession,
            IServiceProvider serviceProvider)
        {
            _shiftRepo = shiftRepo ?? throw new ArgumentNullException(nameof(shiftRepo));
            _movementRepo = movementRepo ?? throw new ArgumentNullException(nameof(movementRepo));
            _shiftService = shiftService ?? throw new ArgumentNullException(nameof(shiftService));
            _saleRepo = saleRepo ?? throw new ArgumentNullException(nameof(saleRepo));
            _paymentRepo = paymentRepo ?? throw new ArgumentNullException(nameof(paymentRepo));
            _userRepo = userRepo ?? throw new ArgumentNullException(nameof(userRepo));
            _userSession = userSession ?? throw new ArgumentNullException(nameof(userSession));
            _serviceProvider = serviceProvider ?? throw new ArgumentNullException(nameof(serviceProvider));

            InitializeComponent();
            Load += async (s, e) => await RefreshShiftAsync();
            VisibleChanged += async (s, e) =>
            {
                if (Visible && _loaded) await RefreshShiftAsync();
            };
            _clockTimer.Tick += (s, e) => UpdateStatusHeader();
            _clockTimer.Start();
            _liveTimer.Tick += async (s, e) =>
            {
                if (Visible && _openShift != null) await RefreshShiftAsync();
            };
            _liveTimer.Start();
            Disposed += (s, e) => { _clockTimer.Dispose(); _liveTimer.Dispose(); };
        }

        private void InitializeComponent()
        {
            Text = "Cash Shift";
            BackColor = BrandTheme.Cream;
            ForeColor = BrandTheme.Text;

            var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = BrandTheme.Cream };
            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                ColumnCount = 1,
                RowCount = 5,
                Padding = new Padding(16, 14, 16, 10)
            };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 96));    // header/status
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 122));   // KPI row
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 640));   // work area
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 360));   // shift history
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 66));    // X/Z/print/pdf

            layout.Controls.Add(BuildHeaderCard(), 0, 0);
            layout.Controls.Add(BuildKpiRow(), 0, 1);

            var work = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
            work.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 52F));
            work.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 48F));
            work.Controls.Add(BuildDenominationCard(), 0, 0);

            var right = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Margin = new Padding(8, 0, 0, 0) };
            right.RowStyles.Add(new RowStyle(SizeType.Absolute, 118));
            right.RowStyles.Add(new RowStyle(SizeType.Absolute, 196));
            right.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            right.Controls.Add(BuildOpenShiftCard(), 0, 0);
            right.Controls.Add(BuildMovementCard(), 0, 1);
            right.Controls.Add(BuildReportCard(), 0, 2);
            work.Controls.Add(right, 1, 0);
            layout.Controls.Add(work, 0, 2);

            layout.Controls.Add(BuildHistoryCard(), 0, 3);
            layout.Controls.Add(BuildBottomBar(), 0, 4);

            scroll.Controls.Add(layout);
            Controls.Add(scroll);
        }

        private CardPanel BuildHeaderCard()
        {
            var header = new CardPanel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 8), Padding = new Padding(16, 8, 16, 8) };
            var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 3 };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 170));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 6));
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            grid.Controls.Add(new NativeLabel
            {
                Text = "Cash Shift — ငွေသိမ်းအလှည့် (X / Z Report)",
                Dock = DockStyle.Fill,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                BackColor = BrandTheme.Surface,
                Appearance = { ForeColor = BrandTheme.PrimaryText },
                Font = BrandTheme.HeadingFont
            }, 0, 0);
            _badgeLabel = new NativeLabel
            {
                Text = "NO SHIFT",
                Dock = DockStyle.Fill,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                TextAlign = ContentAlignment.MiddleCenter,
                BackColor = BrandTheme.Warning,
                Appearance = { ForeColor = Color.White },
                Font = new Font(BrandTheme.FontFamily, 12F, FontStyle.Bold)
            };
            grid.Controls.Add(_badgeLabel, 1, 0);
            var bar = BrandTheme.CreateAccentBar();
            grid.Controls.Add(bar, 0, 1);
            grid.SetColumnSpan(bar, 2);
            _statusLabel = new NativeLabel
            {
                Text = "Loading shift…",
                Dock = DockStyle.Fill,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                BackColor = BrandTheme.Surface,
                Appearance = { ForeColor = BrandTheme.MutedText },
                Font = new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold)
            };
            grid.Controls.Add(_statusLabel, 0, 2);
            grid.SetColumnSpan(_statusLabel, 2);
            header.Controls.Add(grid);
            return header;
        }

        private TableLayoutPanel BuildKpiRow()
        {
            var row = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 6, RowCount = 1, Margin = new Padding(0, 0, 0, 8) };
            for (var i = 0; i < 6; i++) row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F / 6));
            row.Controls.Add(BrandTheme.CreateKpiCard("Cash Sales", BrandTheme.Primary, out _kpiCashSales), 0, 0);
            row.Controls.Add(BrandTheme.CreateKpiCard("Card / QR Sales", BrandTheme.Accent, out _kpiCardQr), 1, 0);
            row.Controls.Add(BrandTheme.CreateKpiCard("Refunds", BrandTheme.Danger, out _kpiRefunds), 2, 0);
            row.Controls.Add(BrandTheme.CreateKpiCard("Cash In", BrandTheme.Primary, out _kpiCashIn), 3, 0);
            row.Controls.Add(BrandTheme.CreateKpiCard("Cash Out", BrandTheme.Warning, out _kpiCashOut), 4, 0);
            row.Controls.Add(BrandTheme.CreateKpiCard("Expected Cash", BrandTheme.PrimaryDark, out _kpiExpected), 5, 0);
            foreach (var label in new[] { _kpiCashSales, _kpiCardQr, _kpiRefunds, _kpiCashIn, _kpiCashOut, _kpiExpected })
                label.Font = new Font(BrandTheme.FontFamily, 17F, FontStyle.Bold);
            return row;
        }

        private CardPanel BuildOpenShiftCard()
        {
            var card = new CardPanel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 8), Padding = new Padding(16, 10, 16, 10) };
            var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 2 };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 90));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 190));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var caption = Caption("Open Shift — Opening Float (Ks)");
            grid.Controls.Add(caption, 0, 0);
            grid.SetColumnSpan(caption, 3);
            grid.Controls.Add(FieldLabel("Float:"), 0, 1);
            _floatEdit = MoneyEdit();
            grid.Controls.Add(_floatEdit, 1, 1);
            _openButton = TouchButton("▶ Open Shift", BrandTheme.StylePrimaryButton);
            _openButton.Margin = new Padding(8, 4, 0, 4);
            _openButton.Click += async (s, e) => await OpenShiftAsync();
            grid.Controls.Add(_openButton, 2, 1);
            card.Controls.Add(grid);
            return card;
        }

        private CardPanel BuildMovementCard()
        {
            var card = new CardPanel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 8), Padding = new Padding(16, 10, 16, 10) };
            var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 4 };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 90));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 38F));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 38F));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 180));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var caption = Caption("Cash In / Out (reason required)");
            grid.Controls.Add(caption, 0, 0);
            grid.SetColumnSpan(caption, 4);

            grid.Controls.Add(FieldLabel("Type:"), 0, 1);
            _movementTypeCombo = new NativeComboBoxEdit
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 4, 8, 4),
                Properties = { TextEditStyle = NativeTextEditStyle.DisableTextEditor }
            };
            _movementTypeCombo.Properties.Items.AddRange(new[] { "CashIn", "CashOut", "Payout", "SafeDrop" });
            _movementTypeCombo.SelectedIndex = 0;
            BrandTheme.StyleInput(_movementTypeCombo);
            grid.Controls.Add(_movementTypeCombo, 1, 1);
            _movementAmountEdit = MoneyEdit();
            _movementAmountEdit.Margin = new Padding(0, 4, 8, 4);
            grid.Controls.Add(_movementAmountEdit, 2, 1);
            _movementButton = TouchButton("Record Movement", BrandTheme.StyleSecondaryButton);
            _movementButton.Margin = new Padding(0, 4, 0, 4);
            _movementButton.Click += async (s, e) => await RecordMovementAsync();
            grid.Controls.Add(_movementButton, 3, 1);

            grid.Controls.Add(FieldLabel("Reason:"), 0, 2);
            _movementReasonEdit = new NativeTextEdit
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 4, 0, 4),
                Properties = { NullValuePrompt = "e.g. supplier payout, safe drop…", NullValuePromptShowForEmptyValue = true }
            };
            BrandTheme.StyleInput(_movementReasonEdit);
            grid.Controls.Add(_movementReasonEdit, 1, 2);
            grid.SetColumnSpan(_movementReasonEdit, 3);

            _movementGrid = MakeGrid();
            _movementGrid.Columns.AddRange(new DataGridViewColumn[]
            {
                new DataGridViewTextBoxColumn { DataPropertyName = "Time", HeaderText = "Time", Width = 110 },
                new DataGridViewTextBoxColumn { DataPropertyName = "Type", HeaderText = "Type", Width = 110 },
                new DataGridViewTextBoxColumn { DataPropertyName = "Amount", HeaderText = "Amount", Width = 120, DefaultCellStyle = { Format = "#,##0", Alignment = DataGridViewContentAlignment.MiddleRight } },
                new DataGridViewTextBoxColumn { DataPropertyName = "Reason", HeaderText = "Reason", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill }
            });
            grid.Controls.Add(_movementGrid, 0, 3);
            grid.SetColumnSpan(_movementGrid, 4);
            card.Controls.Add(grid);
            return card;
        }

        private CardPanel BuildReportCard()
        {
            var card = new CardPanel { Dock = DockStyle.Fill, Padding = new Padding(16, 10, 16, 10) };
            var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 3 };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var caption = Caption("Shift Report");
            grid.Controls.Add(caption, 0, 0);
            grid.SetColumnSpan(caption, 2);
            grid.Controls.Add(FieldLabel("Close note:"), 0, 1);
            _closeNotesEdit = new NativeTextEdit
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 4, 0, 4),
                Properties = { NullValuePrompt = "Required when variance is not zero", NullValuePromptShowForEmptyValue = true }
            };
            BrandTheme.StyleInput(_closeNotesEdit);
            grid.Controls.Add(_closeNotesEdit, 1, 1);
            _reportBox = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                BackColor = BrandTheme.Cream,
                ForeColor = BrandTheme.Text,
                Font = new Font(BrandTheme.FontFamily, 10.5F),
                BorderStyle = BorderStyle.FixedSingle
            };
            grid.Controls.Add(_reportBox, 0, 2);
            grid.SetColumnSpan(_reportBox, 2);
            card.Controls.Add(grid);
            return card;
        }

        private CardPanel BuildDenominationCard()
        {
            var card = new CardPanel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 8, 0), Padding = new Padding(16, 10, 16, 10) };
            var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 14 };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 34F));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 30F));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 36F));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
            for (var i = 0; i < CashShiftService.MyanmarDenominations.Length; i++)
                grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var caption = Caption("Denomination Count — ငွေရေတွက်ရန်");
            grid.Controls.Add(caption, 0, 0);
            grid.SetColumnSpan(caption, 3);
            grid.Controls.Add(FieldLabel("Note (Ks)"), 0, 1);
            grid.Controls.Add(FieldLabel("Count"), 1, 1);
            grid.Controls.Add(FieldLabel("Subtotal"), 2, 1);

            var row = 2;
            foreach (var denomination in CashShiftService.MyanmarDenominations)
            {
                grid.Controls.Add(new NativeLabel
                {
                    Text = denomination.ToString("N0"),
                    Dock = DockStyle.Fill,
                    AutoSizeMode = NativeLabelAutoSizeMode.None,
                    TextAlign = ContentAlignment.MiddleRight,
                    BackColor = BrandTheme.Surface,
                    Font = new Font(BrandTheme.FontFamily, 13F, FontStyle.Bold),
                    Padding = new Padding(0, 0, 12, 0)
                }, 0, row);
                var countEdit = new NativeSpinEdit
                {
                    Dock = DockStyle.Fill,
                    Margin = new Padding(0, 4, 8, 4),
                    Properties = { MinValue = 0, MaxValue = 100000, Increment = 1 }
                };
                BrandTheme.StyleInput(countEdit);
                countEdit.EditValueChanged += (s, e) => RefreshCountedTotal();
                _denominationEdits[denomination] = countEdit;
                grid.Controls.Add(countEdit, 1, row);
                var subtotal = new NativeLabel
                {
                    Text = "0",
                    Dock = DockStyle.Fill,
                    AutoSizeMode = NativeLabelAutoSizeMode.None,
                    TextAlign = ContentAlignment.MiddleRight,
                    BackColor = BrandTheme.Surface,
                    Appearance = { ForeColor = BrandTheme.MutedText },
                    Font = new Font(BrandTheme.FontFamily, 12F, FontStyle.Bold)
                };
                _denominationSubtotals[denomination] = subtotal;
                grid.Controls.Add(subtotal, 2, row);
                row++;
            }

            _countedLabel = new NativeLabel
            {
                Text = "Counted total: 0 Ks",
                Dock = DockStyle.Fill,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                TextAlign = ContentAlignment.MiddleRight,
                BackColor = BrandTheme.Surface,
                Appearance = { ForeColor = BrandTheme.PrimaryText },
                Font = new Font(BrandTheme.FontFamily, 20F, FontStyle.Bold)
            };
            grid.Controls.Add(_countedLabel, 0, row);
            grid.SetColumnSpan(_countedLabel, 3);
            row++;

            _varianceLabel = new NativeLabel
            {
                Text = "Variance: —",
                Dock = DockStyle.Fill,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                TextAlign = ContentAlignment.MiddleRight,
                BackColor = BrandTheme.Surface,
                Appearance = { ForeColor = BrandTheme.MutedText },
                Font = new Font(BrandTheme.FontFamily, 16F, FontStyle.Bold)
            };
            grid.Controls.Add(_varianceLabel, 0, row);
            grid.SetColumnSpan(_varianceLabel, 3);
            row++;

            var useAsFloat = TouchButton("Use counted total as Opening Float", BrandTheme.StyleGhostButton);
            useAsFloat.Dock = DockStyle.Top;
            useAsFloat.Height = 52;
            useAsFloat.Margin = new Padding(0, 6, 0, 0);
            useAsFloat.Click += (s, e) => _floatEdit.Value = CountedTotal();
            grid.Controls.Add(useAsFloat, 0, row);
            grid.SetColumnSpan(useAsFloat, 3);

            card.Controls.Add(grid);
            return card;
        }

        private CardPanel BuildHistoryCard()
        {
            var card = new CardPanel { Dock = DockStyle.Fill, Margin = new Padding(0, 8, 0, 0), Padding = new Padding(16, 10, 16, 10) };
            var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 7, RowCount = 3 };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 70));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 170));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 60));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 170));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 100));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 170));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 56));
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var caption = Caption("Shift History");
            grid.Controls.Add(caption, 0, 0);
            grid.SetColumnSpan(caption, 7);

            grid.Controls.Add(FieldLabel("From:"), 0, 1);
            _historyFrom = new DateTimePicker
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 6, 8, 6),
                Format = DateTimePickerFormat.Short,
                Value = DateTime.Today.AddDays(-30),
                Font = BrandTheme.BodyFont
            };
            grid.Controls.Add(_historyFrom, 1, 1);
            grid.Controls.Add(FieldLabel("To:"), 2, 1);
            _historyTo = new DateTimePicker
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 6, 8, 6),
                Format = DateTimePickerFormat.Short,
                Value = DateTime.Today,
                Font = BrandTheme.BodyFont
            };
            grid.Controls.Add(_historyTo, 3, 1);
            grid.Controls.Add(FieldLabel("Cashier:"), 4, 1);
            _historyCashier = new ComboBox
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 6, 8, 6),
                DropDownStyle = ComboBoxStyle.DropDownList,
                Font = BrandTheme.BodyFont
            };
            _historyCashier.Items.Add("All");
            _historyCashier.SelectedIndex = 0;
            grid.Controls.Add(_historyCashier, 5, 1);
            var search = TouchButton("Search", BrandTheme.StyleSecondaryButton);
            search.Margin = new Padding(0, 4, 0, 4);
            search.Click += async (s, e) => await LoadHistoryAsync();
            grid.Controls.Add(search, 6, 1);

            _historyGrid = MakeGrid();
            _historyGrid.Columns.AddRange(new DataGridViewColumn[]
            {
                new DataGridViewTextBoxColumn { DataPropertyName = "Id", HeaderText = "Shift #", Width = 80 },
                new DataGridViewTextBoxColumn { DataPropertyName = "Cashier", HeaderText = "Cashier", Width = 160 },
                new DataGridViewTextBoxColumn { DataPropertyName = "Opened", HeaderText = "Opened", Width = 150 },
                new DataGridViewTextBoxColumn { DataPropertyName = "Closed", HeaderText = "Closed", Width = 150 },
                new DataGridViewTextBoxColumn { DataPropertyName = "Float", HeaderText = "Opening Float", Width = 130, DefaultCellStyle = { Format = "#,##0", Alignment = DataGridViewContentAlignment.MiddleRight } },
                new DataGridViewTextBoxColumn { DataPropertyName = "CashSales", HeaderText = "Cash Sales", Width = 130, DefaultCellStyle = { Format = "#,##0", Alignment = DataGridViewContentAlignment.MiddleRight } },
                new DataGridViewTextBoxColumn { DataPropertyName = "Expected", HeaderText = "Expected Cash", Width = 140, DefaultCellStyle = { Format = "#,##0", Alignment = DataGridViewContentAlignment.MiddleRight } },
                new DataGridViewTextBoxColumn { DataPropertyName = "Counted", HeaderText = "Counted Cash", Width = 140, DefaultCellStyle = { Alignment = DataGridViewContentAlignment.MiddleRight } },
                new DataGridViewTextBoxColumn { DataPropertyName = "Variance", HeaderText = "Variance", Width = 170, DefaultCellStyle = { Alignment = DataGridViewContentAlignment.MiddleRight } },
                new DataGridViewTextBoxColumn { DataPropertyName = "Status", HeaderText = "Status", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill }
            });
            _historyGrid.CellFormatting += HistoryGrid_CellFormatting;
            grid.Controls.Add(_historyGrid, 0, 2);
            grid.SetColumnSpan(_historyGrid, 7);
            card.Controls.Add(grid);
            return card;
        }

        private TableLayoutPanel BuildBottomBar()
        {
            var bottom = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 5, RowCount = 1 };
            for (var i = 0; i < 5; i++) bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20F));
            _xButton = TouchButton("X Report (Read)", BrandTheme.StyleSecondaryButton);
            _xButton.Margin = new Padding(0, 8, 8, 0);
            _xButton.Click += (s, e) => ShowReport("X");
            _zButton = TouchButton("Z Report — Close Shift", BrandTheme.StylePrimaryButton);
            _zButton.Margin = new Padding(0, 8, 8, 0);
            _zButton.Click += async (s, e) => await CloseShiftAsync();
            _printButton = TouchButton("Print Report", BrandTheme.StyleGhostButton);
            _printButton.Margin = new Padding(0, 8, 8, 0);
            _printButton.Click += (s, e) => PrintReport();
            _pdfButton = TouchButton("Export PDF", BrandTheme.StyleGhostButton);
            _pdfButton.Margin = new Padding(0, 8, 8, 0);
            _pdfButton.Click += (s, e) => ExportPdf();
            var refresh = TouchButton("Refresh", BrandTheme.StyleGhostButton);
            refresh.Margin = new Padding(0, 8, 0, 0);
            refresh.Click += async (s, e) => await RefreshShiftAsync();
            bottom.Controls.Add(_xButton, 0, 0);
            bottom.Controls.Add(_zButton, 1, 0);
            bottom.Controls.Add(_printButton, 2, 0);
            bottom.Controls.Add(_pdfButton, 3, 0);
            bottom.Controls.Add(refresh, 4, 0);
            return bottom;
        }

        private static DataGridView MakeGrid()
        {
            var grid = NativeGridHelper.CreateListGrid();
            grid.Dock = DockStyle.Fill;
            grid.ReadOnly = true;
            grid.AllowUserToAddRows = false;
            grid.AllowUserToDeleteRows = false;
            grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            grid.RowTemplate.Height = BrandTheme.GridRowHeight;
            BrandTheme.StyleGrid(grid);
            return grid;
        }

        private static NativeButton TouchButton(string text, Action<Button> style)
        {
            var button = new NativeButton
            {
                Text = text,
                Dock = DockStyle.Fill,
                MinimumSize = new Size(0, 52),
                Font = BrandTheme.TouchButtonFont
            };
            style(button);
            return button;
        }

        private static NativeLabel Caption(string text) => new()
        {
            Text = text,
            Dock = DockStyle.Fill,
            AutoSizeMode = NativeLabelAutoSizeMode.None,
            BackColor = BrandTheme.Surface,
            Appearance = { ForeColor = BrandTheme.PrimaryText },
            Font = new Font(BrandTheme.FontFamily, 12F, FontStyle.Bold)
        };

        private static NativeLabel FieldLabel(string text) => new()
        {
            Text = text,
            Dock = DockStyle.Fill,
            AutoSizeMode = NativeLabelAutoSizeMode.None,
            BackColor = BrandTheme.Surface,
            Font = new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold)
        };

        private static NativeSpinEdit MoneyEdit()
        {
            var edit = new NativeSpinEdit
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 4, 0, 4),
                Properties = { MinValue = 0, MaxValue = 999999999, Increment = 1000, IsFloatValue = true }
            };
            BrandTheme.StyleInput(edit);
            return edit;
        }

        private decimal CountedTotal()
        {
            var counts = _denominationEdits.ToDictionary(kv => kv.Key, kv => (int)kv.Value.Value);
            return _shiftService.DenominationTotal(counts);
        }

        private decimal ExpectedCash() => _openShift == null ? 0m
            : _shiftService.ExpectedCash(_openShift.OpeningFloat, _openShift.CashSales,
                _openShift.CashRefunds, _openShift.CashIn, _openShift.CashOut);

        private void RefreshCountedTotal()
        {
            foreach (var (denomination, edit) in _denominationEdits)
                _denominationSubtotals[denomination].Text = (denomination * (int)edit.Value).ToString("N0");
            var counted = CountedTotal();
            _countedLabel.Text = $"{FormLocalizer.Translate("Counted total")}: {counted:N0} Ks";
            if (_openShift == null)
            {
                _varianceLabel.Text = $"{FormLocalizer.Translate("Variance")}: —";
                _varianceLabel.Appearance.ForeColor = BrandTheme.MutedText;
                return;
            }
            var variance = counted - ExpectedCash();
            var status = variance == 0 ? "Balanced" : variance > 0 ? "Over" : "Short";
            _varianceLabel.Text =
                $"{FormLocalizer.Translate("Variance")}: {variance:+#,##0;-#,##0;0} Ks ({FormLocalizer.Translate(status)})";
            _varianceLabel.Appearance.ForeColor = status switch
            {
                "Balanced" => BrandTheme.Primary,
                "Over" => BrandTheme.Primary,
                _ => BrandTheme.Danger
            };
        }

        private void UpdateStatusHeader()
        {
            var user = _userSession.CurrentUser;
            if (user == null)
            {
                _statusLabel.Text = FormLocalizer.Translate("Sign in to manage a cash shift.");
                _badgeLabel.Text = "NO SHIFT";
                _badgeLabel.BackColor = BrandTheme.Warning;
                return;
            }
            if (_openShift == null)
            {
                _statusLabel.Text =
                    $"{user.FullName} · {Environment.MachineName} · " +
                    FormLocalizer.Translate("No open shift. Enter the opening float and open a shift before selling.");
                _badgeLabel.Text = "NO SHIFT";
                _badgeLabel.BackColor = BrandTheme.Warning;
                return;
            }
            var elapsed = DateTime.UtcNow - _openShift.OpenedAt;
            if (elapsed < TimeSpan.Zero) elapsed = TimeSpan.Zero;
            _statusLabel.Text =
                $"Shift #{_openShift.Id} · {FormLocalizer.Translate("Cashier")}: {user.FullName} · " +
                $"{FormLocalizer.Translate("Terminal")}: {Environment.MachineName} · " +
                $"{FormLocalizer.Translate("Opened")}: {_openShift.OpenedAt.ToLocalTime():yyyy-MM-dd HH:mm} · " +
                $"{FormLocalizer.Translate("Duration")}: {(int)elapsed.TotalHours:00}:{elapsed.Minutes:00}:{elapsed.Seconds:00} · " +
                $"{FormLocalizer.Translate("Opening Float")}: {_openShift.OpeningFloat:N0} Ks";
            _badgeLabel.Text = "● OPEN";
            _badgeLabel.BackColor = BrandTheme.Primary;
        }

        private void RefreshKpis()
        {
            var s = _openShift;
            _kpiCashSales.Text = $"{s?.CashSales ?? 0:N0}";
            _kpiCardQr.Text = $"{_cardQrSales:N0}";
            _kpiRefunds.Text = $"{s?.CashRefunds ?? 0:N0}";
            _kpiCashIn.Text = $"{s?.CashIn ?? 0:N0}";
            _kpiCashOut.Text = $"{s?.CashOut ?? 0:N0}";
            _kpiExpected.Text = $"{ExpectedCash():N0}";
        }

        private async Task RefreshShiftAsync()
        {
            if (_refreshing) return;
            _refreshing = true;
            try
            {
                var user = _userSession.CurrentUser;
                if (user == null)
                {
                    SetShiftControlsEnabled(false);
                    UpdateStatusHeader();
                    RefreshKpis();
                    return;
                }
                _openShift = await _shiftRepo.GetOpenShiftAsync(user.Id, user.LocationId, CancellationToken);
                _loaded = true;

                // Card/QR sales on this shift from payment rows (split
                // tender included); cash tender stays in CashSales.
                _cardQrSales = 0m;
                if (_openShift != null)
                {
                    var sales = await _saleRepo.GetAllAsync(CancellationToken);
                    var shiftSaleIds = sales
                        .Where(sale => sale.CashShiftId == _openShift.Id)
                        .Select(sale => sale.Id)
                        .ToHashSet();
                    if (shiftSaleIds.Count > 0)
                    {
                        var payments = await _paymentRepo.GetAllAsync(CancellationToken);
                        _cardQrSales = payments
                            .Where(p => p.SaleId.HasValue && shiftSaleIds.Contains(p.SaleId.Value)
                                && !string.Equals(p.Method, "Cash", StringComparison.OrdinalIgnoreCase)
                                && !string.Equals(p.Status, "Cancelled", StringComparison.OrdinalIgnoreCase)
                                && !string.Equals(p.Status, "Bounced", StringComparison.OrdinalIgnoreCase))
                            .Sum(p => p.Amount);
                    }
                }

                await LoadMovementsAsync();
                await LoadHistoryAsync();
                UpdateStatusHeader();
                RefreshKpis();
                RefreshCountedTotal();
                SetShiftControlsEnabled(true);
            }
            catch (Exception ex)
            {
                _statusLabel.Text = FormLocalizer.TranslateMessage($"Failed to load shift: {ex.Message}");
            }
            finally
            {
                _refreshing = false;
            }
        }

        private async Task LoadMovementsAsync()
        {
            if (_openShift == null)
            {
                _movementGrid.DataSource = new List<MovementRow>();
                return;
            }
            var movements = await _movementRepo.GetAllAsync(CancellationToken);
            _movementGrid.DataSource = movements
                .Where(m => m.CashShiftId == _openShift.Id)
                .OrderByDescending(m => m.CreatedAt)
                .Select(m => new MovementRow(
                    m.CreatedAt.ToLocalTime().ToString("HH:mm"),
                    m.MovementType,
                    string.Equals(m.MovementType, "CashIn", StringComparison.OrdinalIgnoreCase) ? m.Amount : -m.Amount,
                    m.Reason ?? string.Empty))
                .ToList();
        }

        private async Task LoadHistoryAsync()
        {
            var user = _userSession.CurrentUser;
            if (user == null) return;
            var users = await _userRepo.GetAllAsync(CancellationToken);
            _userNames = users.ToDictionary(u => u.Id, u => u.FullName ?? u.Username ?? $"#{u.Id}");

            var selected = _historyCashier.SelectedItem as string;
            _historyCashier.Items.Clear();
            _historyCashier.Items.Add("All");
            foreach (var name in _userNames.Values.Distinct().OrderBy(n => n))
                _historyCashier.Items.Add(name);
            _historyCashier.SelectedItem = selected != null && _historyCashier.Items.Contains(selected)
                ? selected : "All";

            var cashierOnly = _userSession.HasRole("Cashier")
                && !_userSession.HasRole("Admin") && !_userSession.HasRole("Manager");
            var fromUtc = _historyFrom.Value.Date.ToUniversalTime();
            var toUtc = _historyTo.Value.Date.AddDays(1).ToUniversalTime();
            var cashierFilter = _historyCashier.SelectedItem as string;

            var shifts = await _shiftRepo.GetAllAsync(CancellationToken);
            _historyGrid.DataSource = shifts
                .Where(s => s.OpenedAt >= fromUtc && s.OpenedAt < toUtc)
                .Where(s => !cashierOnly || s.UserId == user.Id)
                .Where(s => cashierFilter == null || cashierFilter == "All"
                    || string.Equals(_userNames.GetValueOrDefault(s.UserId), cashierFilter, StringComparison.Ordinal))
                .OrderByDescending(s => s.OpenedAt)
                .Take(200)
                .Select(s => new HistoryRow(
                    s.Id,
                    _userNames.GetValueOrDefault(s.UserId) ?? $"#{s.UserId}",
                    s.OpenedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm"),
                    s.ClosedAt?.ToLocalTime().ToString("yyyy-MM-dd HH:mm") ?? "—",
                    s.OpeningFloat,
                    s.CashSales,
                    s.Status == "Closed" ? s.ExpectedCash
                        : _shiftService.ExpectedCash(s.OpeningFloat, s.CashSales, s.CashRefunds, s.CashIn, s.CashOut),
                    s.CountedCash?.ToString("N0") ?? "—",
                    s.Variance.HasValue
                        ? $"{s.Variance.Value:+#,##0;-#,##0;0} ({(s.Variance.Value == 0 ? "Balanced" : s.Variance.Value > 0 ? "Over" : "Short")})"
                        : "—",
                    s.Status))
                .ToList();
        }

        private void HistoryGrid_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.RowIndex < 0 || e.CellStyle == null || _historyGrid.Rows[e.RowIndex].DataBoundItem is not HistoryRow row) return;
            var column = _historyGrid.Columns[e.ColumnIndex].DataPropertyName;
            if (column == "Status")
            {
                e.CellStyle.ForeColor = row.Status == "Open" ? BrandTheme.PrimaryText : BrandTheme.MutedText;
                e.CellStyle.Font = new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold);
            }
            else if (column == "Variance" && row.Variance.Contains("(Short)"))
            {
                e.CellStyle.ForeColor = BrandTheme.DangerText;
                e.CellStyle.Font = new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold);
            }
            else if (column == "Variance" && (row.Variance.Contains("(Over)") || row.Variance.Contains("(Balanced)")))
            {
                e.CellStyle.ForeColor = BrandTheme.PrimaryText;
                e.CellStyle.Font = new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold);
            }
        }

        private void SetShiftControlsEnabled(bool signedIn)
        {
            var hasShift = signedIn && _openShift != null;
            _openButton.Enabled = signedIn && _openShift == null;
            _floatEdit.Enabled = signedIn && _openShift == null;
            _movementButton.Enabled = hasShift;
            _xButton.Enabled = hasShift;
            _zButton.Enabled = hasShift;
            _printButton.Enabled = hasShift || _lastReport != null;
            _pdfButton.Enabled = hasShift || _lastReport != null;
        }

        private async Task OpenShiftAsync()
        {
            var user = _userSession.CurrentUser;
            if (user == null || _openShift != null) return;
            try
            {
                SetWaitCursor(true);
                var shift = new CashShift
                {
                    UserId = user.Id,
                    LocationId = user.LocationId,
                    OpenedAt = DateTime.UtcNow,
                    OpeningFloat = _floatEdit.Value,
                    Status = "Open",
                    CreatedBy = user.Id
                };
                _openShift = await _shiftRepo.AddAsync(shift, CancellationToken);
                await AuditAsync("CashShift", _openShift.Id, "Open",
                    $"Shift #{_openShift.Id} opened with float {_openShift.OpeningFloat:N0} Ks");
                ShowInfo($"Shift #{_openShift.Id} opened. Opening float {_openShift.OpeningFloat:N0} Ks.");
                await RefreshShiftAsync();
            }
            catch (Exception ex)
            {
                ShowError($"Failed to open shift: {ex.Message}");
            }
            finally
            {
                SetWaitCursor(false);
            }
        }

        private async Task RecordMovementAsync()
        {
            if (_openShift == null) return;
            var movement = new CashMovement
            {
                CashShiftId = _openShift.Id,
                MovementType = _movementTypeCombo.Text?.Trim() ?? "CashIn",
                Amount = _movementAmountEdit.Value,
                Reason = string.IsNullOrWhiteSpace(_movementReasonEdit.Text) ? null : _movementReasonEdit.Text.Trim(),
                CreatedBy = _userSession.CurrentUser?.Id
            };
            var errors = _shiftService.ValidateMovement(movement);
            if (errors.Count > 0)
            {
                ShowError(string.Join("\n", errors));
                return;
            }

            // Cash leaving the drawer is a manager-controlled action.
            if (!string.Equals(movement.MovementType, "CashIn", StringComparison.OrdinalIgnoreCase))
            {
                var (allowed, approver) = await PosUiGuard.EnsurePermissionAsync(
                    this, _serviceProvider, PosPermissions.DrawerOpen,
                    $"Cash {movement.MovementType} {movement.Amount:N0} Ks — {movement.Reason}");
                if (!allowed) return;
                movement.ApprovedByUserId = approver?.Id ?? _userSession.CurrentUser?.Id;
            }

            try
            {
                SetWaitCursor(true);
                await _movementRepo.AddAsync(movement, CancellationToken);
                if (string.Equals(movement.MovementType, "CashIn", StringComparison.OrdinalIgnoreCase))
                    _openShift.CashIn += movement.Amount;
                else
                    _openShift.CashOut += movement.Amount;
                _openShift.UpdatedBy = _userSession.CurrentUser?.Id;
                await _shiftRepo.UpdateAsync(_openShift, CancellationToken);
                await AuditAsync("CashMovement", movement.Id, movement.MovementType,
                    $"{movement.MovementType} {movement.Amount:N0} Ks on shift #{_openShift.Id}: {movement.Reason}");
                _movementAmountEdit.Value = 0;
                _movementReasonEdit.Text = string.Empty;
                ShowInfo($"{movement.MovementType} {movement.Amount:N0} Ks recorded.");
                await RefreshShiftAsync();
            }
            catch (Exception ex)
            {
                ShowError($"Failed to record cash movement: {ex.Message}");
            }
            finally
            {
                SetWaitCursor(false);
            }
        }

        private void ShowReport(string reportType)
        {
            if (_openShift == null) return;
            try
            {
                var counted = CountedTotal();
                var report = _shiftService.BuildReport(_openShift, reportType,
                    counted > 0 ? counted : null);
                _lastReport = report;
                _lastReportShift = _openShift;
                _reportBox.Text = FormatReport(report, _openShift);
                SetShiftControlsEnabled(true);
            }
            catch (Exception ex)
            {
                ShowError(ex.Message);
            }
        }

        private async Task CloseShiftAsync()
        {
            if (_openShift == null) return;
            var counted = CountedTotal();
            var variance = counted - ExpectedCash();
            if (variance != 0 && string.IsNullOrWhiteSpace(_closeNotesEdit.Text))
            {
                ShowError(FormLocalizer.Translate(
                    "Variance is not zero. Enter a close note explaining the difference before closing the shift."));
                _closeNotesEdit.Focus();
                return;
            }
            if (counted <= 0 && !ShowConfirm(
                    "Denomination count is 0 Ks. Close the shift with counted cash = 0?",
                    "Z Report"))
                return;

            var (allowed, approver) = await PosUiGuard.EnsurePermissionAsync(
                this, _serviceProvider, PosPermissions.CashShiftClose,
                $"Close cash shift #{_openShift.Id} (Z-report)");
            if (!allowed) return;

            try
            {
                SetWaitCursor(true);
                var shift = _openShift;
                var report = _shiftService.BuildReport(shift, "Z", counted);
                shift.CloseNotes = string.IsNullOrWhiteSpace(_closeNotesEdit.Text)
                    ? null : _closeNotesEdit.Text.Trim();
                shift.UpdatedBy = approver?.Id ?? _userSession.CurrentUser?.Id;
                await _shiftRepo.UpdateAsync(shift, CancellationToken);
                await AuditAsync("CashShift", shift.Id, "ZReport",
                    $"Shift #{shift.Id} closed. Expected {report.ExpectedCash:N0}, counted {counted:N0}, " +
                    $"variance {report.Variance:N0} ({report.VarianceStatus})");
                _lastReport = report;
                _lastReportShift = shift;
                _reportBox.Text = FormatReport(report, shift);
                ShowInfo($"Shift #{shift.Id} closed.\nExpected {report.ExpectedCash:N0} Ks · Counted {counted:N0} Ks · " +
                         $"Variance {report.Variance:N0} Ks ({report.VarianceStatus})");
                _openShift = null;
                _closeNotesEdit.Text = string.Empty;
                foreach (var edit in _denominationEdits.Values) edit.Value = 0;
                RefreshCountedTotal();
                await RefreshShiftAsync();
            }
            catch (Exception ex)
            {
                ShowError($"Failed to close shift: {ex.Message}");
            }
            finally
            {
                SetWaitCursor(false);
            }
        }

        private VoucherReportDocument? BuildReportDocument()
        {
            var shift = _lastReportShift ?? _openShift;
            if (shift == null) return null;
            var report = _lastReport;
            if (report == null || !ReferenceEquals(_lastReportShift, shift))
            {
                var counted = CountedTotal();
                report = _shiftService.BuildReport(shift, "X", counted > 0 ? counted : null);
                _lastReport = report;
                _lastReportShift = shift;
                _reportBox.Text = FormatReport(report, shift);
            }
            var cashier = _userNames.GetValueOrDefault(shift.UserId)
                ?? _userSession.CurrentUser?.FullName ?? $"#{shift.UserId}";
            var meta = new List<string>
            {
                $"Shift #{shift.Id} · Cashier: {cashier}",
                $"Terminal: {Environment.MachineName}",
                $"Opened: {shift.OpenedAt.ToLocalTime():yyyy-MM-dd HH:mm}",
            };
            if (shift.ClosedAt.HasValue)
                meta.Add($"Closed: {shift.ClosedAt.Value.ToLocalTime():yyyy-MM-dd HH:mm}");
            var rows = new List<TableRow>
            {
                new(new string?[] { "Opening float", $"{report.OpeningFloat:N0}" }),
                new(new string?[] { "Cash sales", $"{report.CashSales:N0}" }),
                new(new string?[] { "Card / QR sales", $"{_cardQrSales:N0}" }),
                new(new string?[] { "Cash refunds", $"{-report.CashRefunds:N0}" }),
                new(new string?[] { "Cash in", $"{report.CashIn:N0}" }),
                new(new string?[] { "Cash out", $"{-report.CashOut:N0}" }),
                new(new string?[] { "Expected cash", $"{report.ExpectedCash:N0}" }, TableRowStyle.Total),
            };
            if (report.CountedCash.HasValue)
            {
                rows.Add(new TableRow(new string?[] { "Counted cash", $"{report.CountedCash.Value:N0}" }));
                rows.Add(new TableRow(new string?[]
                    { $"Variance ({report.VarianceStatus})", $"{report.Variance ?? 0:+#,##0;-#,##0;0}" }, TableRowStyle.Total));
            }
            var totals = new List<string>
            {
                report.ClosesShift ? "Shift CLOSED by this Z-report." : "X-report: shift stays open."
            };
            if (!string.IsNullOrWhiteSpace(shift.CloseNotes))
                totals.Add($"Note: {shift.CloseNotes}");
            return new VoucherReportDocument(
                new VoucherTemplate($"{report.ReportType}-REPORT — Cash Shift",
                    new[]
                    {
                        new TableColumn("Item", 2f),
                        new TableColumn("Ks", 1f, ReportTextAlign.Right)
                    },
                    VoucherPaper.Thermal80, ShowSignatures: true),
                meta, rows, totals);
        }

        private void PrintReport()
        {
            try
            {
                var document = BuildReportDocument();
                if (document == null) { ShowError("Open a shift or run an X/Z report first."); return; }
                ReportPrintHost.ShowPreview(this, document);
            }
            catch (Exception ex)
            {
                ShowError($"Print failed: {ex.Message}");
            }
        }

        private void ExportPdf()
        {
            try
            {
                var document = BuildReportDocument();
                if (document == null) { ShowError("Open a shift or run an X/Z report first."); return; }
                using var dialog = new SaveFileDialog
                {
                    Filter = "PDF (*.pdf)|*.pdf",
                    FileName = $"CashShift-{_lastReport?.ReportType ?? "X"}-{(_lastReportShift ?? _openShift)?.Id}-{DateTime.Now:yyyyMMdd_HHmmss}.pdf"
                };
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                File.WriteAllBytes(dialog.FileName, document.ToPdfBytes());
                ShowInfo($"Exported to {dialog.FileName}");
            }
            catch (Exception ex)
            {
                ShowError($"Export failed: {ex.Message}");
            }
        }

        private string FormatReport(ShiftReport report, CashShift shift)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"===== {report.ReportType}-REPORT · Shift #{shift.Id} =====");
            sb.AppendLine($"Cashier         : {_userNames.GetValueOrDefault(shift.UserId) ?? _userSession.CurrentUser?.FullName ?? shift.UserId.ToString()}");
            sb.AppendLine($"Terminal        : {Environment.MachineName}");
            sb.AppendLine($"Opened          : {shift.OpenedAt.ToLocalTime():yyyy-MM-dd HH:mm}");
            if (shift.ClosedAt.HasValue)
                sb.AppendLine($"Closed          : {shift.ClosedAt.Value.ToLocalTime():yyyy-MM-dd HH:mm}");
            sb.AppendLine($"Opening float   : {report.OpeningFloat,14:N0} Ks");
            sb.AppendLine($"Cash sales      : {report.CashSales,14:N0} Ks");
            sb.AppendLine($"Card / QR sales : {_cardQrSales,14:N0} Ks");
            sb.AppendLine($"Cash refunds    : {-report.CashRefunds,14:N0} Ks");
            sb.AppendLine($"Cash in         : {report.CashIn,14:N0} Ks");
            sb.AppendLine($"Cash out        : {-report.CashOut,14:N0} Ks");
            sb.AppendLine($"Expected cash   : {report.ExpectedCash,14:N0} Ks");
            if (report.CountedCash.HasValue)
            {
                sb.AppendLine($"Counted cash    : {report.CountedCash.Value,14:N0} Ks");
                sb.AppendLine($"Variance        : {report.Variance ?? 0,14:N0} Ks  ({report.VarianceStatus})");
            }
            if (!string.IsNullOrWhiteSpace(shift.CloseNotes))
                sb.AppendLine($"Close note      : {shift.CloseNotes}");
            sb.AppendLine(report.ClosesShift ? "Shift CLOSED by this Z-report." : "X-report: shift stays open.");
            return sb.ToString();
        }

        private async Task AuditAsync(string entity, int entityId, string action, string description)
        {
            try
            {
                var audit = _serviceProvider.GetService<IAuditService>();
                if (audit != null)
                {
                    await audit.LogAsync(entity, entityId, action, null, null,
                        _userSession.CurrentUser?.Id, _userSession.CurrentUser?.Username,
                        description, CancellationToken);
                }
            }
            catch
            {
                // Audit is best-effort on this screen; the shift write already succeeded.
            }
        }
    }
}
