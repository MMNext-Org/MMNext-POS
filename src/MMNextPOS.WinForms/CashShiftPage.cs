using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Extensions.DependencyInjection;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure.Repositories;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// Cash shift screen (POS standard): open shift with opening float,
    /// cash in/out with reason, Myanmar denomination counting, X-report
    /// (mid-shift read) and Z-report (close + variance). Expected cash is
    /// always derived by CashShiftService from drawer activity — cash
    /// sales/refunds land on the shift automatically at checkout/void.
    /// </summary>
    public sealed class CashShiftPage : AsyncFormBase
    {
        private readonly ICashShiftRepository _shiftRepo;
        private readonly ICashMovementRepository _movementRepo;
        private readonly ICashShiftService _shiftService;
        private readonly IUserSession _userSession;
        private readonly IServiceProvider _serviceProvider;

        private CashShift? _openShift;
        private bool _loaded;

        private NativeLabel _statusLabel = null!;
        private NativeSpinEdit _floatEdit = null!;
        private NativeButton _openButton = null!;
        private NativeComboBoxEdit _movementTypeCombo = null!;
        private NativeSpinEdit _movementAmountEdit = null!;
        private NativeTextEdit _movementReasonEdit = null!;
        private NativeButton _movementButton = null!;
        private NativeTextEdit _closeNotesEdit = null!;
        private NativeButton _xButton = null!;
        private NativeButton _zButton = null!;
        private NativeLabel _countedLabel = null!;
        private TextBox _reportBox = null!;
        private readonly Dictionary<decimal, NativeSpinEdit> _denominationEdits = new();
        private readonly Dictionary<decimal, NativeLabel> _denominationSubtotals = new();

        public CashShiftPage(
            ICashShiftRepository shiftRepo,
            ICashMovementRepository movementRepo,
            ICashShiftService shiftService,
            IUserSession userSession,
            IServiceProvider serviceProvider)
        {
            _shiftRepo = shiftRepo ?? throw new ArgumentNullException(nameof(shiftRepo));
            _movementRepo = movementRepo ?? throw new ArgumentNullException(nameof(movementRepo));
            _shiftService = shiftService ?? throw new ArgumentNullException(nameof(shiftService));
            _userSession = userSession ?? throw new ArgumentNullException(nameof(userSession));
            _serviceProvider = serviceProvider ?? throw new ArgumentNullException(nameof(serviceProvider));

            InitializeComponent();
            Load += async (s, e) => await RefreshShiftAsync();
            VisibleChanged += async (s, e) =>
            {
                if (Visible && _loaded) await RefreshShiftAsync();
            };
        }

        private void InitializeComponent()
        {
            Text = "Cash Shift";
            BackColor = BrandTheme.Cream;
            ForeColor = BrandTheme.Text;

            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 3,
                Padding = new Padding(16, 14, 16, 10)
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55F));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 76));   // header/status
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));   // work area
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 54));   // X/Z buttons

            // Header
            var header = new CardPanel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 8), Padding = new Padding(16, 8, 16, 8) };
            var headerLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
            headerLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
            headerLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 6));
            headerLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            headerLayout.Controls.Add(new NativeLabel
            {
                Text = "Cash Shift — ငွေသိမ်းအလှည့် (X / Z Report)",
                Dock = DockStyle.Fill,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                BackColor = BrandTheme.Surface,
                Appearance = { ForeColor = BrandTheme.PrimaryDark },
                Font = BrandTheme.HeadingFont
            }, 0, 0);
            headerLayout.Controls.Add(BrandTheme.CreateAccentBar(), 0, 1);
            _statusLabel = new NativeLabel
            {
                Text = "Loading shift…",
                Dock = DockStyle.Fill,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                BackColor = BrandTheme.Surface,
                Appearance = { ForeColor = BrandTheme.MutedText },
                Font = BrandTheme.BodyFont
            };
            headerLayout.Controls.Add(_statusLabel, 0, 2);
            header.Controls.Add(headerLayout);
            layout.Controls.Add(header, 0, 0);
            layout.SetColumnSpan(header, 2);

            // Left: open shift + cash movement + report
            var left = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Margin = new Padding(0, 0, 8, 0) };
            left.RowStyles.Add(new RowStyle(SizeType.Absolute, 104));
            left.RowStyles.Add(new RowStyle(SizeType.Absolute, 150));
            left.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            left.Controls.Add(BuildOpenShiftCard(), 0, 0);
            left.Controls.Add(BuildMovementCard(), 0, 1);
            left.Controls.Add(BuildReportCard(), 0, 2);
            layout.Controls.Add(left, 0, 1);

            // Right: denomination count
            layout.Controls.Add(BuildDenominationCard(), 1, 1);

            // Bottom: X / Z
            var bottom = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1 };
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 34F));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 34F));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 32F));
            _xButton = new NativeButton
            {
                Text = "X Report (Read)",
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 8, 8, 0),
                Font = new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold)
            };
            BrandTheme.StyleSecondaryButton(_xButton);
            _xButton.Click += (s, e) => ShowReport("X");
            _zButton = new NativeButton
            {
                Text = "Z Report — Close Shift",
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 8, 8, 0),
                Font = new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold)
            };
            BrandTheme.StylePrimaryButton(_zButton);
            _zButton.Click += async (s, e) => await CloseShiftAsync();
            var refresh = new NativeButton
            {
                Text = "Refresh",
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 8, 0, 0)
            };
            BrandTheme.StyleGhostButton(refresh);
            refresh.Click += async (s, e) => await RefreshShiftAsync();
            bottom.Controls.Add(_xButton, 0, 0);
            bottom.Controls.Add(_zButton, 1, 0);
            bottom.Controls.Add(refresh, 2, 0);
            layout.Controls.Add(bottom, 0, 2);
            layout.SetColumnSpan(bottom, 2);

            Controls.Add(layout);
        }

        private CardPanel BuildOpenShiftCard()
        {
            var card = new CardPanel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 8), Padding = new Padding(16, 10, 16, 10) };
            var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 2 };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 170));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 170));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            grid.Controls.Add(Caption("Open Shift — Opening Float (Ks)"), 0, 0);
            grid.SetColumnSpan(grid.Controls[0], 3);
            grid.Controls.Add(FieldLabel("Float:"), 0, 1);
            _floatEdit = MoneyEdit();
            grid.Controls.Add(_floatEdit, 1, 1);
            _openButton = new NativeButton
            {
                Text = "Open Shift",
                Dock = DockStyle.Fill,
                Margin = new Padding(8, 2, 0, 2),
                Font = new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold)
            };
            BrandTheme.StylePrimaryButton(_openButton);
            _openButton.Click += async (s, e) => await OpenShiftAsync();
            grid.Controls.Add(_openButton, 2, 1);
            card.Controls.Add(grid);
            return card;
        }

        private CardPanel BuildMovementCard()
        {
            var card = new CardPanel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 8), Padding = new Padding(16, 10, 16, 10) };
            var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 3 };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 90));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 38F));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 38F));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            grid.Controls.Add(Caption("Cash In / Out (reason required when cash leaves the drawer)"), 0, 0);
            grid.SetColumnSpan(grid.Controls[0], 4);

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
            _movementButton = new NativeButton
            {
                Text = "Record Movement",
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 4, 0, 4)
            };
            BrandTheme.StyleSecondaryButton(_movementButton);
            _movementButton.Click += async (s, e) => await RecordMovementAsync();
            grid.Controls.Add(_movementButton, 3, 1);

            grid.Controls.Add(FieldLabel("Reason:"), 0, 2);
            _movementReasonEdit = new NativeTextEdit
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 4, 8, 4),
                Properties = { NullValuePrompt = "e.g. supplier payout, safe drop…", NullValuePromptShowForEmptyValue = true }
            };
            BrandTheme.StyleInput(_movementReasonEdit);
            grid.Controls.Add(_movementReasonEdit, 1, 2);
            grid.SetColumnSpan(_movementReasonEdit, 3);
            card.Controls.Add(grid);
            return card;
        }

        private CardPanel BuildReportCard()
        {
            var card = new CardPanel { Dock = DockStyle.Fill, Padding = new Padding(16, 10, 16, 10) };
            var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 3 };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 90));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            grid.Controls.Add(Caption("Shift Report"), 0, 0);
            grid.SetColumnSpan(grid.Controls[0], 2);
            grid.Controls.Add(FieldLabel("Close note:"), 0, 1);
            _closeNotesEdit = new NativeTextEdit
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 4, 0, 4),
                Properties = { NullValuePrompt = "Optional note saved on Z-report close", NullValuePromptShowForEmptyValue = true }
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
                Font = new Font("Consolas", 10F),
                BorderStyle = BorderStyle.FixedSingle
            };
            grid.Controls.Add(_reportBox, 0, 2);
            grid.SetColumnSpan(_reportBox, 2);
            card.Controls.Add(grid);
            return card;
        }

        private CardPanel BuildDenominationCard()
        {
            var card = new CardPanel { Dock = DockStyle.Fill, Padding = new Padding(16, 10, 16, 10) };
            var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 12 };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 34F));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 30F));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 36F));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
            for (var i = 0; i < CashShiftService.MyanmarDenominations.Length; i++)
                grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            grid.Controls.Add(Caption("Denomination Count — ငွေရေတွက်ရန်"), 0, 0);
            grid.SetColumnSpan(grid.Controls[0], 3);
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
                    Font = new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold),
                    Padding = new Padding(0, 0, 10, 0)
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
                    Font = BrandTheme.BodyFont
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
                Appearance = { ForeColor = BrandTheme.Primary },
                Font = new Font(BrandTheme.FontFamily, 13F, FontStyle.Bold)
            };
            grid.Controls.Add(_countedLabel, 0, row);
            grid.SetColumnSpan(_countedLabel, 3);
            row++;

            var useAsFloat = new NativeButton
            {
                Text = "Use counted total as Opening Float",
                Dock = DockStyle.Top,
                Height = 48,
                Margin = new Padding(0, 6, 0, 0)
            };
            BrandTheme.StyleGhostButton(useAsFloat);
            useAsFloat.Click += (s, e) => _floatEdit.Value = CountedTotal();
            grid.Controls.Add(useAsFloat, 0, row);
            grid.SetColumnSpan(useAsFloat, 3);

            card.Controls.Add(grid);
            return card;
        }

        private static NativeLabel Caption(string text) => new()
        {
            Text = text,
            Dock = DockStyle.Fill,
            AutoSizeMode = NativeLabelAutoSizeMode.None,
            BackColor = BrandTheme.Surface,
            Appearance = { ForeColor = BrandTheme.PrimaryDark },
            Font = new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold)
        };

        private static NativeLabel FieldLabel(string text) => new()
        {
            Text = text,
            Dock = DockStyle.Fill,
            AutoSizeMode = NativeLabelAutoSizeMode.None,
            BackColor = BrandTheme.Surface,
            Font = new Font(BrandTheme.FontFamily, 10F, FontStyle.Bold)
        };

        private static NativeSpinEdit MoneyEdit()
        {
            var edit = new NativeSpinEdit
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 2, 0, 2),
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

        private void RefreshCountedTotal()
        {
            foreach (var (denomination, edit) in _denominationEdits)
                _denominationSubtotals[denomination].Text = (denomination * (int)edit.Value).ToString("N0");
            _countedLabel.Text = $"Counted total: {CountedTotal():N0} Ks";
        }

        private async Task RefreshShiftAsync()
        {
            try
            {
                var user = _userSession.CurrentUser;
                if (user == null)
                {
                    _statusLabel.Text = "Sign in to manage a cash shift.";
                    SetShiftControlsEnabled(false);
                    return;
                }
                _openShift = await _shiftRepo.GetOpenShiftAsync(user.Id, user.LocationId, CancellationToken);
                _loaded = true;
                if (_openShift == null)
                {
                    _statusLabel.Text = $"No open shift for {user.FullName}. Enter the opening float and open a shift before selling.";
                    _reportBox.Text = string.Empty;
                }
                else
                {
                    _statusLabel.Text =
                        $"Shift #{_openShift.Id} OPEN since {_openShift.OpenedAt.ToLocalTime():yyyy-MM-dd HH:mm} · " +
                        $"Float {_openShift.OpeningFloat:N0} · Cash sales {_openShift.CashSales:N0} · " +
                        $"Refunds {_openShift.CashRefunds:N0} · In {_openShift.CashIn:N0} · Out {_openShift.CashOut:N0} Ks";
                }
                SetShiftControlsEnabled(true);
            }
            catch (Exception ex)
            {
                _statusLabel.Text = $"Failed to load shift: {ex.Message}";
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
                _reportBox.Text = FormatReport(report, _openShift);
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
                _reportBox.Text = FormatReport(report, shift);
                ShowInfo($"Shift #{shift.Id} closed.\nExpected {report.ExpectedCash:N0} Ks · Counted {counted:N0} Ks · " +
                         $"Variance {report.Variance:N0} Ks ({report.VarianceStatus})");
                _openShift = null;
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

        private static string FormatReport(ShiftReport report, CashShift shift)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"===== {report.ReportType}-REPORT · Shift #{shift.Id} =====");
            sb.AppendLine($"Cashier user id : {shift.UserId}");
            sb.AppendLine($"Opened          : {shift.OpenedAt.ToLocalTime():yyyy-MM-dd HH:mm}");
            if (shift.ClosedAt.HasValue)
                sb.AppendLine($"Closed          : {shift.ClosedAt.Value.ToLocalTime():yyyy-MM-dd HH:mm}");
            sb.AppendLine($"Opening float   : {report.OpeningFloat,14:N0} Ks");
            sb.AppendLine($"Cash sales      : {report.CashSales,14:N0} Ks");
            sb.AppendLine($"Cash refunds    : {-report.CashRefunds,14:N0} Ks");
            sb.AppendLine($"Cash in         : {report.CashIn,14:N0} Ks");
            sb.AppendLine($"Cash out        : {-report.CashOut,14:N0} Ks");
            sb.AppendLine($"Expected cash   : {report.ExpectedCash,14:N0} Ks");
            if (report.CountedCash.HasValue)
            {
                sb.AppendLine($"Counted cash    : {report.CountedCash.Value,14:N0} Ks");
                sb.AppendLine($"Variance        : {report.Variance ?? 0,14:N0} Ks  ({report.VarianceStatus})");
            }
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
