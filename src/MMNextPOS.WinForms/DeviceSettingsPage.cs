using System;
using System.Collections.Generic;
using System.Drawing;
using System.Media;
using System.Threading.Tasks;
using System.Windows.Forms;
using MMNextPOS.Application.Services;
using MMNextPOS.WinForms.Services;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// Devices page, commercial POS standard: KPI status strip
    /// (barcode scanner / thermal printer / cash drawer), scanner
    /// preferences card (with a test-scan box that shows whether a
    /// scan burst is detected) and thermal-printer routing card with
    /// test-print / cash-drawer-kick actions. Touch-size (48px+)
    /// rows and buttons throughout; all colours come from
    /// <see cref="BrandTheme"/> so the 5 themes keep working.
    /// Printer configurations themselves live in Printer Settings;
    /// this page shows which one each document type routes to.
    /// </summary>
    public sealed class DeviceSettingsPage : AsyncFormBase
    {
        private readonly IScannerSettingsService _scannerSettings;
        private readonly IReceiptPrintRouter _printRouter;

        private NativeLabel _kpiScanner = null!;
        private NativeLabel _kpiPrinter = null!;
        private NativeLabel _kpiDrawer = null!;

        private NativeCheckEdit _enabledCheck = null!;
        private NativeTextEdit _prefixEdit = null!;
        private NativeTextEdit _suffixEdit = null!;
        private NativeComboBoxEdit _terminatorCombo = null!;
        private NativeSpinEdit _minLengthEdit = null!;
        private NativeSpinEdit _intervalEdit = null!;
        private NativeCheckEdit _beepCheck = null!;
        private NativeLabel _scannerStatus = null!;

        private NativeComboBoxEdit _documentTypeCombo = null!;
        private NativeLabel _routedPrinterLabel = null!;
        private NativeLabel _printerStatus = null!;

        private TextBox _testScanBox = null!;
        private NativeLabel _testScanResult = null!;
        private readonly List<ScannerKeystroke> _keystrokes = new();

        private NativeButton _saveButton = null!;
        private NativeButton _testButton = null!;
        private NativeButton _drawerButton = null!;
        private bool _busy;
        private int _routingVersion;

        public DeviceSettingsPage(
            IScannerSettingsService scannerSettings,
            IReceiptPrintRouter printRouter)
        {
            _scannerSettings = scannerSettings ?? throw new ArgumentNullException(nameof(scannerSettings));
            _printRouter = printRouter ?? throw new ArgumentNullException(nameof(printRouter));
            InitializeComponent();
            Load += async (s, e) => await LoadAsync().ConfigureAwait(true);
        }

        private void InitializeComponent()
        {
            Text = "Devices";
            BackColor = BrandTheme.Cream;
            ForeColor = BrandTheme.Text;

            var header = new GradientHeaderPanel
            {
                Dock = DockStyle.Top,
                Height = 88,
                Padding = new Padding(16, 12, 16, 12)
            };
            header.Controls.Add(new Label
            {
                Text = "Devices — Scanner & Thermal Printer",
                Font = BrandTheme.TitleFont,
                ForeColor = BrandTheme.OnPrimary,
                BackColor = Color.Transparent,
                Dock = DockStyle.Top,
                AutoSize = true
            });
            header.Controls.Add(new Label
            {
                Text = "Barcode scanner settings, ESC/POS receipt routing and cash drawer",
                Font = BrandTheme.SmallFont,
                ForeColor = BrandTheme.Accent,
                BackColor = Color.Transparent,
                Dock = DockStyle.Bottom,
                AutoSize = true
            });

            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 3,
                Padding = new Padding(16, 14, 16, 14),
                AutoScroll = true
            };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 112));
            // Absolute heights (scanner card needs ~512px at 48px rows);
            // the root scrolls on shorter windows instead of clipping.
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 512));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 160));

            var kpiRow = BuildKpiRow();
            root.Controls.Add(kpiRow, 0, 0);
            root.SetColumnSpan(kpiRow, 2);
            root.Controls.Add(BuildScannerCard(), 0, 1);
            root.Controls.Add(BuildPrinterCard(), 1, 1);
            var testCard = BuildTestScanCard();
            root.Controls.Add(testCard, 0, 2);
            root.SetColumnSpan(testCard, 2);

            Controls.Add(root);
            Controls.Add(header);
        }

        private TableLayoutPanel BuildKpiRow()
        {
            var row = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 3,
                RowCount = 1,
                Margin = new Padding(0, 0, 0, 8)
            };
            for (var i = 0; i < 3; i++)
                row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / 3));

            row.Controls.Add(StatusKpiCard("Barcode Scanner", BrandTheme.Primary, out _kpiScanner), 0, 0);
            row.Controls.Add(StatusKpiCard("Thermal Printer", BrandTheme.Accent, out _kpiPrinter), 1, 0);
            row.Controls.Add(StatusKpiCard("Cash Drawer", BrandTheme.Warning, out _kpiDrawer), 2, 0);
            return row;
        }

        private static CardPanel StatusKpiCard(string title, Color accent, out NativeLabel valueLabel)
        {
            var card = BrandTheme.CreateKpiCard(title, accent, out valueLabel);
            valueLabel.Font = BrandTheme.HeadingLargeFont;
            valueLabel.Text = "—";
            return card;
        }

        /// <summary>KPI status value with a tinted badge colour.</summary>
        private static void SetKpiStatus(NativeLabel label, string caption, Color accent)
        {
            label.Text = FormLocalizer.Translate(caption);
            label.ForeColor = accent;
        }

        private CardPanel BuildScannerCard()
        {
            var card = new CardPanel
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 0, 8, 8),
                Padding = new Padding(18, 14, 18, 14)
            };
            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 0
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 190));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            card.Controls.Add(layout);

            AddTitle(layout, "Barcode Scanner");
            _enabledCheck = new NativeCheckEdit { Dock = DockStyle.Fill, Text = "Enabled" };
            AddRow(layout, "Scanner:", _enabledCheck);

            _prefixEdit = new NativeTextEdit
            {
                Dock = DockStyle.Fill,
                Properties = { MaxLength = 16, NullValuePrompt = "optional" }
            };
            BrandTheme.StyleInput(_prefixEdit);
            AddRow(layout, "Prefix:", _prefixEdit);

            _suffixEdit = new NativeTextEdit
            {
                Dock = DockStyle.Fill,
                Properties = { MaxLength = 16, NullValuePrompt = "optional" }
            };
            BrandTheme.StyleInput(_suffixEdit);
            AddRow(layout, "Suffix:", _suffixEdit);

            _terminatorCombo = new NativeComboBoxEdit { Dock = DockStyle.Fill };
            _terminatorCombo.Properties.Items.AddRange(new[] { "Enter", "Tab", "None" });
            _terminatorCombo.SelectedIndex = 0;
            BrandTheme.StyleInput(_terminatorCombo);
            AddRow(layout, "Terminator:", _terminatorCombo);

            _minLengthEdit = new NativeSpinEdit
            {
                Dock = DockStyle.Fill,
                Properties = { MinValue = 1, MaxValue = 64 }
            };
            BrandTheme.StyleInput(_minLengthEdit);
            AddRow(layout, "Min code length:", _minLengthEdit);

            _intervalEdit = new NativeSpinEdit
            {
                Dock = DockStyle.Fill,
                Properties = { MinValue = 5, MaxValue = 500 }
            };
            BrandTheme.StyleInput(_intervalEdit);
            AddRow(layout, "Max key interval (ms):", _intervalEdit);

            _beepCheck = new NativeCheckEdit { Dock = DockStyle.Fill, Text = "Beep on scan" };
            AddRow(layout, "Sound:", _beepCheck);

            _saveButton = new NativeButton
            {
                Text = "Save Scanner Settings",
                Dock = DockStyle.Fill,
                Height = 52,
                Font = BrandTheme.SmallStrongFont
            };
            BrandTheme.StylePrimaryButton(_saveButton);
            _saveButton.Click += async (s, e) => await SaveScannerAsync().ConfigureAwait(true);
            AddRow(layout, string.Empty, _saveButton, 52);

            _scannerStatus = StatusLabel();
            AddRow(layout, string.Empty, _scannerStatus, 38);
            return card;
        }

        private CardPanel BuildPrinterCard()
        {
            var card = new CardPanel
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(8, 0, 0, 8),
                Padding = new Padding(18, 14, 18, 14)
            };
            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 0
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 190));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            card.Controls.Add(layout);

            AddTitle(layout, "Thermal Printer Routing");

            _documentTypeCombo = new NativeComboBoxEdit { Dock = DockStyle.Fill };
            _documentTypeCombo.Properties.Items.AddRange(
                new[] { "Receipt", "Invoice", "Voucher", "Label", "Report" });
            _documentTypeCombo.SelectedIndex = 0;
            BrandTheme.StyleInput(_documentTypeCombo);
            _documentTypeCombo.SelectedIndexChanged += async (s, e) =>
                await RefreshRoutingAsync().ConfigureAwait(true);
            AddRow(layout, "Document type:", _documentTypeCombo);

            _routedPrinterLabel = new NativeLabel
            {
                Dock = DockStyle.Fill,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Font = BrandTheme.SmallStrongFont,
                ForeColor = BrandTheme.PrimaryText,
                BackColor = BrandTheme.Blend(BrandTheme.Primary, BrandTheme.Surface, 0.85),
                Padding = new Padding(10, 4, 10, 4),
                Text = "Checking…"
            };
            AddRow(layout, "Routes to:", _routedPrinterLabel, 56);

            _testButton = new NativeButton
            {
                Text = "Print Test Page",
                Dock = DockStyle.Fill,
                Height = 52
            };
            BrandTheme.StyleSecondaryButton(_testButton);
            _testButton.Click += async (s, e) => await PrintTestAsync().ConfigureAwait(true);
            AddRow(layout, string.Empty, _testButton, 52);

            _drawerButton = new NativeButton
            {
                Text = "Open Cash Drawer",
                Dock = DockStyle.Fill,
                Height = 52,
                Font = BrandTheme.SmallStrongFont
            };
            BrandTheme.StylePrimaryButton(_drawerButton);
            _drawerButton.Click += async (s, e) => await KickDrawerAsync().ConfigureAwait(true);
            AddRow(layout, string.Empty, _drawerButton, 52);

            var note = new NativeLabel
            {
                Dock = DockStyle.Fill,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Font = BrandTheme.SmallFont,
                ForeColor = BrandTheme.MutedText,
                Text = "Printer name, paper width, copies, auto-cut and drawer " +
                       "options are configured in Printer Settings. With no " +
                       "printer configured, receipts fall back to PDF."
            };
            AddRow(layout, string.Empty, note, 58);

            _printerStatus = StatusLabel();
            AddRow(layout, string.Empty, _printerStatus, 38);
            return card;
        }

        private CardPanel BuildTestScanCard()
        {
            var card = new CardPanel
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 8, 0, 0),
                Padding = new Padding(18, 12, 18, 12)
            };
            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 2
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 190));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            card.Controls.Add(layout);

            var title = new NativeLabel
            {
                Text = "Test Scan:",
                Dock = DockStyle.Fill,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Font = BrandTheme.CaptionStrongFont,
                ForeColor = BrandTheme.Text
            };
            layout.Controls.Add(title, 0, 0);

            _testScanBox = new TextBox
            {
                Dock = DockStyle.Fill,
                Font = BrandTheme.InputFont,
                PlaceholderText = "Click here, then scan a barcode…"
            };
            BrandTheme.StyleInput(_testScanBox);
            _testScanBox.KeyPress += OnTestScanKeyPress;
            layout.Controls.Add(_testScanBox, 1, 0);

            _testScanResult = StatusLabel();
            layout.Controls.Add(_testScanResult, 1, 1);
            return card;
        }

        private static NativeLabel StatusLabel() => new()
        {
            Dock = DockStyle.Fill,
            AutoSizeMode = NativeLabelAutoSizeMode.None,
            Font = BrandTheme.CaptionStrongFont,
            ForeColor = BrandTheme.MutedText,
            BackColor = BrandTheme.Blend(BrandTheme.CreamAlt, BrandTheme.Surface, 0.5),
            Padding = new Padding(10, 4, 10, 4)
        };

        /// <summary>Status line as a tinted badge (success / warning / danger).</summary>
        private static void SetStatus(NativeLabel label, string text, Color accent)
        {
            label.Text = FormLocalizer.TranslateMessage(text);
            label.ForeColor = accent;
            label.BackColor = BrandTheme.Blend(accent, BrandTheme.Surface, 0.85);
        }

        private void SetBusy(bool busy)
        {
            _busy = busy;
            if (IsDisposed) return;
            _saveButton.Enabled = !busy;
            _testButton.Enabled = !busy;
            _drawerButton.Enabled = !busy;
            SetWaitCursor(busy);
        }

        private static void AddTitle(TableLayoutPanel layout, string text)
        {
            var label = new NativeLabel
            {
                Text = text,
                Dock = DockStyle.Fill,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Font = BrandTheme.HeadingFont,
                ForeColor = BrandTheme.Text
            };
            layout.RowCount++;
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
            layout.Controls.Add(label, 0, layout.RowCount - 1);
            layout.SetColumnSpan(label, 2);
            var bar = BrandTheme.CreateAccentBar();
            layout.RowCount++;
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 10));
            layout.Controls.Add(bar, 0, layout.RowCount - 1);
            layout.SetColumnSpan(bar, 2);
        }

        private static void AddRow(
            TableLayoutPanel layout, string caption, Control control, int height = 48)
        {
            var label = new NativeLabel
            {
                Text = caption,
                Dock = DockStyle.Fill,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Font = BrandTheme.CaptionStrongFont,
                ForeColor = BrandTheme.Text,
                TextAlign = ContentAlignment.MiddleLeft
            };
            control.Margin = new Padding(0, 3, 0, 3);
            layout.RowCount++;
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
            layout.Controls.Add(label, 0, layout.RowCount - 1);
            layout.Controls.Add(control, 1, layout.RowCount - 1);
        }

        private ScannerSettings ReadScannerSettings() => new ScannerSettings
        {
            Enabled = _enabledCheck.Checked,
            // No Trim: a scanner prefix/suffix may legitimately be a
            // space or other whitespace character.
            Prefix = _prefixEdit.Text ?? string.Empty,
            Suffix = _suffixEdit.Text ?? string.Empty,
            Terminator = _terminatorCombo.SelectedItem?.ToString() ?? "Enter",
            MinLength = (int)_minLengthEdit.Value,
            MaxAverageKeyIntervalMs = (int)_intervalEdit.Value,
            BeepOnScan = _beepCheck.Checked
        }.Normalized();

        private void UpdateScannerKpi(bool enabled) =>
            SetKpiStatus(
                _kpiScanner,
                enabled ? "● Enabled" : "● Disabled",
                enabled ? BrandTheme.PrimaryText : BrandTheme.MutedText);

        private async Task LoadAsync()
        {
            try
            {
                var settings = await _scannerSettings.GetAsync(CancellationToken)
                    .ConfigureAwait(true);
                if (IsDisposed) return;
                _enabledCheck.Checked = settings.Enabled;
                _prefixEdit.Text = settings.Prefix ?? string.Empty;
                _suffixEdit.Text = settings.Suffix ?? string.Empty;
                _terminatorCombo.SelectedIndex = settings.Terminator switch
                {
                    "Tab" => 1,
                    "None" => 2,
                    _ => 0
                };
                _minLengthEdit.Value = settings.MinLength;
                _intervalEdit.Value = settings.MaxAverageKeyIntervalMs;
                _beepCheck.Checked = settings.BeepOnScan;
                UpdateScannerKpi(settings.Enabled);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex)
            {
                if (IsDisposed) return;
                SetStatus(
                    _scannerStatus,
                    $"Could not load scanner settings: {ex.Message}",
                    BrandTheme.DangerText);
                SetKpiStatus(_kpiScanner, "● Failed", BrandTheme.DangerText);
            }
            await RefreshRoutingAsync().ConfigureAwait(true);
        }

        private async Task SaveScannerAsync()
        {
            if (_busy) return;
            SetBusy(true);
            try
            {
                var settings = ReadScannerSettings();
                await _scannerSettings.SaveAsync(settings, CancellationToken)
                    .ConfigureAwait(true);
                if (IsDisposed) return;
                SetStatus(_scannerStatus, "Scanner settings saved.", BrandTheme.PrimaryText);
                UpdateScannerKpi(settings.Enabled);
            }
            catch (OperationCanceledException)
            {
                // Page closing; nothing to show.
            }
            catch (Exception ex)
            {
                if (!IsDisposed)
                    SetStatus(_scannerStatus, $"Save failed: {ex.Message}", BrandTheme.DangerText);
            }
            finally
            {
                SetBusy(false);
            }
        }

        private string DocumentType =>
            _documentTypeCombo.SelectedItem?.ToString() ?? "Receipt";

        private async Task RefreshRoutingAsync()
        {
            // Rapid document-type changes race: only the latest
            // request may update the routing display.
            var version = ++_routingVersion;
            var documentType = DocumentType;
            try
            {
                var setting = await _printRouter.ResolvePrinterAsync(
                    documentType, CancellationToken).ConfigureAwait(true);
                if (IsDisposed || version != _routingVersion) return;
                _routedPrinterLabel.Text = setting == null
                    ? "No printer configured (PDF fallback)"
                    : $"{setting.PrinterName}\n{setting.PaperSize}, {setting.CharactersPerLine} chars/line, " +
                      $"{setting.Copies} cop{(setting.Copies == 1 ? "y" : "ies")}" +
                      (setting.AutoCut ? ", auto-cut" : string.Empty) +
                      (setting.OpenCashDrawer ? ", drawer kick" : string.Empty);
                _routedPrinterLabel.ForeColor =
                    setting == null ? BrandTheme.WarningText : BrandTheme.PrimaryText;
                _routedPrinterLabel.BackColor = BrandTheme.Blend(
                    setting == null ? BrandTheme.Warning : BrandTheme.Primary,
                    BrandTheme.Surface, 0.85);
                SetKpiStatus(
                    _kpiPrinter,
                    setting == null ? "● PDF Fallback" : "● Configured",
                    setting == null ? BrandTheme.WarningText : BrandTheme.PrimaryText);
                SetKpiStatus(
                    _kpiDrawer,
                    setting == null
                        ? "● Not Configured"
                        : setting.OpenCashDrawer ? "● Enabled" : "● Disabled",
                    setting == null
                        ? BrandTheme.WarningText
                        : setting.OpenCashDrawer ? BrandTheme.PrimaryText : BrandTheme.MutedText);
            }
            catch (OperationCanceledException)
            {
                // Page closing; nothing to show.
            }
            catch (Exception ex)
            {
                if (IsDisposed || version != _routingVersion) return;
                _routedPrinterLabel.Text = FormLocalizer.TranslateMessage($"Routing check failed: {ex.Message}");
                _routedPrinterLabel.ForeColor = BrandTheme.DangerText;
                _routedPrinterLabel.BackColor =
                    BrandTheme.Blend(BrandTheme.Danger, BrandTheme.Surface, 0.85);
                SetKpiStatus(_kpiPrinter, "● Failed", BrandTheme.DangerText);
                SetKpiStatus(_kpiDrawer, "● Failed", BrandTheme.DangerText);
            }
        }

        private async Task PrintTestAsync()
        {
            if (_busy) return;
            SetBusy(true);
            try
            {
                var result = await _printRouter.PrintTestPageAsync(DocumentType, CancellationToken)
                    .ConfigureAwait(true);
                if (!IsDisposed)
                    ShowPrintResult(result, "Test page sent");
            }
            catch (OperationCanceledException)
            {
                // Page closing; nothing to show.
            }
            catch (Exception ex)
            {
                // Previously unhandled: a throwing router crashed the
                // async-void click handler.
                if (!IsDisposed)
                    SetStatus(_printerStatus, $"Failed: {ex.Message}", BrandTheme.DangerText);
            }
            finally
            {
                SetBusy(false);
            }
        }

        private async Task KickDrawerAsync()
        {
            if (_busy) return;
            if (!ShowConfirm("Open the cash drawer now?", "Open Cash Drawer"))
                return;
            SetBusy(true);
            try
            {
                var result = await _printRouter.KickCashDrawerAsync(DocumentType, CancellationToken)
                    .ConfigureAwait(true);
                if (!IsDisposed)
                    ShowPrintResult(result, "Cash drawer kick sent");
            }
            catch (OperationCanceledException)
            {
                // Page closing; nothing to show.
            }
            catch (Exception ex)
            {
                if (!IsDisposed)
                    SetStatus(_printerStatus, $"Failed: {ex.Message}", BrandTheme.DangerText);
            }
            finally
            {
                SetBusy(false);
            }
        }

        private void ShowPrintResult(PrintRouteResult result, string successText)
        {
            var text = result.Status switch
            {
                PrintRouteStatus.Sent => $"{successText} to {result.PrinterName}.",
                PrintRouteStatus.NoPrinterConfigured =>
                    "No printer configured for this document type. Add one in Printer Settings.",
                _ => $"Failed: {result.Error}"
            };
            SetStatus(
                _printerStatus, text,
                result.Sent ? BrandTheme.PrimaryText : BrandTheme.DangerText);
        }

        private void OnTestScanKeyPress(object? sender, KeyPressEventArgs e)
        {
            var settings = ReadScannerSettings();
            var isTerminator =
                (settings.Terminator == "Enter" && e.KeyChar == '\r') ||
                (settings.Terminator == "Tab" && e.KeyChar == '\t');
            if (isTerminator)
            {
                e.Handled = true;
                var code = BarcodeScannerInput.TryExtractCode(_keystrokes, settings);
                _keystrokes.Clear();
                _testScanBox.Clear();
                if (code != null)
                {
                    SetStatus(_testScanResult, $"Scan detected: {code}", BrandTheme.PrimaryText);
                    if (settings.BeepOnScan)
                        SystemSounds.Beep.Play();
                }
                else
                {
                    SetStatus(
                        _testScanResult,
                        "Not detected as a scan (typed too slowly, too short, or prefix/suffix mismatch).",
                        BrandTheme.WarningText);
                }
                return;
            }

            if (e.KeyChar == '\b')
            {
                // Keep the burst in sync with the visible text.
                if (_keystrokes.Count > 0)
                    _keystrokes.RemoveAt(_keystrokes.Count - 1);
                return;
            }
            if (!char.IsControl(e.KeyChar))
            {
                var now = Environment.TickCount64;
                // A long pause starts a new burst, and the buffer is
                // capped so typing without a terminator cannot grow
                // it (or merge two scans) without bound.
                if (_keystrokes.Count > 0 && now - _keystrokes[^1].TimestampMs > 2000)
                    _keystrokes.Clear();
                if (_keystrokes.Count >= 256)
                    _keystrokes.RemoveAt(0);
                _keystrokes.Add(new ScannerKeystroke(e.KeyChar, now));
            }
        }
    }
}
