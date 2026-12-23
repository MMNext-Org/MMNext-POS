using System;
using System.Collections.Generic;
using System.Drawing;
using System.Media;
using System.Threading.Tasks;
using System.Windows.Forms;
using MMNextPOS.Application.Services;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// Devices page: barcode-scanner preferences (with a test-scan box
    /// that shows whether a scan burst is detected) and thermal-printer
    /// routing status with test-print / cash-drawer-kick actions.
    /// Printer configurations themselves live in Printer Settings;
    /// this page shows which one each document type routes to.
    /// </summary>
    public sealed class DeviceSettingsPage : AsyncFormBase
    {
        private readonly IScannerSettingsService _scannerSettings;
        private readonly IReceiptPrintRouter _printRouter;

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
                Height = 72,
                Padding = new Padding(16, 10, 16, 12)
            };
            header.Controls.Add(new Label
            {
                Text = "Devices — Scanner & Thermal Printer",
                Font = BrandTheme.TitleFont,
                ForeColor = Color.White,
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
                RowCount = 2,
                Padding = new Padding(16, 14, 16, 14)
            };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 72));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 28));

            root.Controls.Add(BuildScannerCard(), 0, 0);
            root.Controls.Add(BuildPrinterCard(), 1, 0);
            var testCard = BuildTestScanCard();
            root.Controls.Add(testCard, 0, 1);
            root.SetColumnSpan(testCard, 2);

            Controls.Add(root);
            Controls.Add(header);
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
            AddRow(layout, "Prefix:", _prefixEdit);

            _suffixEdit = new NativeTextEdit
            {
                Dock = DockStyle.Fill,
                Properties = { MaxLength = 16, NullValuePrompt = "optional" }
            };
            AddRow(layout, "Suffix:", _suffixEdit);

            _terminatorCombo = new NativeComboBoxEdit { Dock = DockStyle.Fill };
            _terminatorCombo.Properties.Items.AddRange(new[] { "Enter", "Tab", "None" });
            _terminatorCombo.SelectedIndex = 0;
            AddRow(layout, "Terminator:", _terminatorCombo);

            _minLengthEdit = new NativeSpinEdit
            {
                Dock = DockStyle.Fill,
                Properties = { MinValue = 1, MaxValue = 64 }
            };
            AddRow(layout, "Min code length:", _minLengthEdit);

            _intervalEdit = new NativeSpinEdit
            {
                Dock = DockStyle.Fill,
                Properties = { MinValue = 5, MaxValue = 500 }
            };
            AddRow(layout, "Max key interval (ms):", _intervalEdit);

            _beepCheck = new NativeCheckEdit { Dock = DockStyle.Fill, Text = "Beep on scan" };
            AddRow(layout, "Sound:", _beepCheck);

            var saveButton = new NativeButton
            {
                Text = "Save Scanner Settings",
                Dock = DockStyle.Fill,
                Height = 38,
                Font = new Font(BrandTheme.FontFamily, 10.5F, FontStyle.Bold)
            };
            BrandTheme.StylePrimaryButton(saveButton);
            saveButton.Click += async (s, e) => await SaveScannerAsync().ConfigureAwait(true);
            AddRow(layout, string.Empty, saveButton, 48);

            _scannerStatus = StatusLabel();
            AddRow(layout, string.Empty, _scannerStatus, 30);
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
            _documentTypeCombo.SelectedIndexChanged += async (s, e) =>
                await RefreshRoutingAsync().ConfigureAwait(true);
            AddRow(layout, "Document type:", _documentTypeCombo);

            _routedPrinterLabel = new NativeLabel
            {
                Dock = DockStyle.Fill,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Font = new Font(BrandTheme.FontFamily, 10.5F, FontStyle.Bold),
                ForeColor = BrandTheme.Primary,
                Text = "Checking…"
            };
            AddRow(layout, "Routes to:", _routedPrinterLabel, 52);

            var testButton = new NativeButton
            {
                Text = "Print Test Page",
                Dock = DockStyle.Fill,
                Height = 38
            };
            BrandTheme.StyleSecondaryButton(testButton);
            testButton.Click += async (s, e) => await PrintTestAsync().ConfigureAwait(true);
            AddRow(layout, string.Empty, testButton, 48);

            var drawerButton = new NativeButton
            {
                Text = "Open Cash Drawer",
                Dock = DockStyle.Fill,
                Height = 38,
                Font = new Font(BrandTheme.FontFamily, 10.5F, FontStyle.Bold)
            };
            BrandTheme.StylePrimaryButton(drawerButton);
            drawerButton.Click += async (s, e) => await KickDrawerAsync().ConfigureAwait(true);
            AddRow(layout, string.Empty, drawerButton, 48);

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
            AddRow(layout, string.Empty, _printerStatus, 30);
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
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            card.Controls.Add(layout);

            var title = new NativeLabel
            {
                Text = "Test Scan:",
                Dock = DockStyle.Fill,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Font = new Font(BrandTheme.FontFamily, 10F, FontStyle.Bold),
                ForeColor = BrandTheme.Text
            };
            layout.Controls.Add(title, 0, 0);

            _testScanBox = new TextBox
            {
                Dock = DockStyle.Fill,
                Font = new Font(BrandTheme.FontFamily, 12F),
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
            Font = BrandTheme.SmallFont,
            ForeColor = BrandTheme.MutedText
        };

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
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
            layout.Controls.Add(label, 0, layout.RowCount - 1);
            layout.SetColumnSpan(label, 2);
        }

        private static void AddRow(
            TableLayoutPanel layout, string caption, Control control, int height = 42)
        {
            var label = new NativeLabel
            {
                Text = caption,
                Dock = DockStyle.Fill,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Font = new Font(BrandTheme.FontFamily, 10F, FontStyle.Bold),
                ForeColor = BrandTheme.Text,
                TextAlign = ContentAlignment.MiddleLeft
            };
            layout.RowCount++;
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
            layout.Controls.Add(label, 0, layout.RowCount - 1);
            layout.Controls.Add(control, 1, layout.RowCount - 1);
        }

        private ScannerSettings ReadScannerSettings() => new ScannerSettings
        {
            Enabled = _enabledCheck.Checked,
            Prefix = _prefixEdit.Text?.Trim() ?? string.Empty,
            Suffix = _suffixEdit.Text?.Trim() ?? string.Empty,
            Terminator = _terminatorCombo.Text,
            MinLength = (int)_minLengthEdit.Value,
            MaxAverageKeyIntervalMs = (int)_intervalEdit.Value,
            BeepOnScan = _beepCheck.Checked
        }.Normalized();

        private async Task LoadAsync()
        {
            try
            {
                var settings = await _scannerSettings.GetAsync(CancellationToken)
                    .ConfigureAwait(true);
                _enabledCheck.Checked = settings.Enabled;
                _prefixEdit.Text = settings.Prefix;
                _suffixEdit.Text = settings.Suffix;
                _terminatorCombo.Text = settings.Terminator;
                _minLengthEdit.Value = settings.MinLength;
                _intervalEdit.Value = settings.MaxAverageKeyIntervalMs;
                _beepCheck.Checked = settings.BeepOnScan;
            }
            catch (Exception ex)
            {
                _scannerStatus.Text = $"Could not load scanner settings: {ex.Message}";
                _scannerStatus.ForeColor = BrandTheme.Danger;
            }
            await RefreshRoutingAsync().ConfigureAwait(true);
        }

        private async Task SaveScannerAsync()
        {
            try
            {
                SetWaitCursor(true);
                await _scannerSettings.SaveAsync(ReadScannerSettings(), CancellationToken)
                    .ConfigureAwait(true);
                _scannerStatus.Text = "Scanner settings saved.";
                _scannerStatus.ForeColor = BrandTheme.Primary;
            }
            catch (Exception ex)
            {
                _scannerStatus.Text = $"Save failed: {ex.Message}";
                _scannerStatus.ForeColor = BrandTheme.Danger;
            }
            finally
            {
                SetWaitCursor(false);
            }
        }

        private string DocumentType =>
            string.IsNullOrWhiteSpace(_documentTypeCombo.Text) ? "Receipt" : _documentTypeCombo.Text;

        private async Task RefreshRoutingAsync()
        {
            try
            {
                var setting = await _printRouter.ResolvePrinterAsync(
                    DocumentType, CancellationToken).ConfigureAwait(true);
                _routedPrinterLabel.Text = setting == null
                    ? "No printer configured (PDF fallback)"
                    : $"{setting.PrinterName}\n{setting.PaperSize}, {setting.CharactersPerLine} chars/line, " +
                      $"{setting.Copies} cop{(setting.Copies == 1 ? "y" : "ies")}" +
                      (setting.AutoCut ? ", auto-cut" : string.Empty) +
                      (setting.OpenCashDrawer ? ", drawer kick" : string.Empty);
                _routedPrinterLabel.ForeColor =
                    setting == null ? BrandTheme.Warning : BrandTheme.Primary;
            }
            catch (Exception ex)
            {
                _routedPrinterLabel.Text = $"Routing check failed: {ex.Message}";
                _routedPrinterLabel.ForeColor = BrandTheme.Danger;
            }
        }

        private async Task PrintTestAsync()
        {
            var result = await _printRouter.PrintTestPageAsync(DocumentType, CancellationToken)
                .ConfigureAwait(true);
            ShowPrintResult(result, "Test page sent");
        }

        private async Task KickDrawerAsync()
        {
            var result = await _printRouter.KickCashDrawerAsync(DocumentType, CancellationToken)
                .ConfigureAwait(true);
            ShowPrintResult(result, "Cash drawer kick sent");
        }

        private void ShowPrintResult(PrintRouteResult result, string successText)
        {
            _printerStatus.Text = result.Status switch
            {
                PrintRouteStatus.Sent => $"{successText} to {result.PrinterName}.",
                PrintRouteStatus.NoPrinterConfigured =>
                    "No printer configured for this document type. Add one in Printer Settings.",
                _ => $"Failed: {result.Error}"
            };
            _printerStatus.ForeColor = result.Sent ? BrandTheme.Primary : BrandTheme.Danger;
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
                    _testScanResult.Text = $"Scan detected: {code}";
                    _testScanResult.ForeColor = BrandTheme.Primary;
                    if (settings.BeepOnScan)
                        SystemSounds.Beep.Play();
                }
                else
                {
                    _testScanResult.Text =
                        "Not detected as a scan (typed too slowly, too short, or prefix/suffix mismatch).";
                    _testScanResult.ForeColor = BrandTheme.Warning;
                }
                return;
            }

            if (!char.IsControl(e.KeyChar))
                _keystrokes.Add(new ScannerKeystroke(e.KeyChar, Environment.TickCount64));
        }
    }
}
