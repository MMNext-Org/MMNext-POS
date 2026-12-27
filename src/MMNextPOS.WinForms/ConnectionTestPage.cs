using System;
using System.Drawing;
using System.Windows.Forms;
using MMNextPOS.Application.Services;
using MMNextPOS.WinForms.Services;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// Admin page to verify the MySQL connection and inspect server
    /// metadata, commercial POS standard: gradient header, large
    /// connection-status badge (Not Tested / Testing / Connected /
    /// Failed), KPI strip (latency / server version / table count /
    /// database size), touch-size (48px+) actions and a details card.
    /// Uses IConnectionTestService; results are audit-logged by the
    /// service. All colours come from <see cref="BrandTheme"/> so the
    /// 5 themes keep working.
    /// </summary>
    // AsyncFormBase (not UserControl) so the page localizes like
    // every other settings page and its async work is cancelled
    // when the page is disposed.
    public class ConnectionTestPage : AsyncFormBase
    {
        private readonly IConnectionTestService _connectionTestService;
        private bool _busy;
        private bool _connected;

        private NativeButton _testButton = null!;
        private NativeButton _serverInfoButton = null!;
        private NativeLabel _statusBadge = null!;
        private NativeLabel _resultLabel = null!;
        private NativeMemoEdit _detailsMemo = null!;
        private NativeLabel _kpiLatency = null!;
        private NativeLabel _kpiServerVersion = null!;
        private NativeLabel _kpiTableCount = null!;
        private NativeLabel _kpiDatabaseSize = null!;

        public ConnectionTestPage(IConnectionTestService connectionTestService)
        {
            _connectionTestService = connectionTestService ?? throw new ArgumentNullException(nameof(connectionTestService));
            InitializeComponent();
        }

        private void InitializeComponent()
        {
            Text = "DB Connection Test";
            Dock = DockStyle.Fill;
            BackColor = BrandTheme.Cream;
            ForeColor = BrandTheme.Text;
            Font = BrandTheme.BodyFont;

            var header = new GradientHeaderPanel
            {
                Dock = DockStyle.Top,
                Height = 88,
                Padding = new Padding(16, 12, 16, 12)
            };
            header.Controls.Add(new Label
            {
                Text = "Database Connection Test",
                Font = BrandTheme.TitleFont,
                ForeColor = BrandTheme.OnPrimary,
                BackColor = Color.Transparent,
                Dock = DockStyle.Top,
                AutoSize = true
            });
            header.Controls.Add(new Label
            {
                Text = "Verify the MySQL connection and inspect server metadata",
                Font = BrandTheme.SmallFont,
                ForeColor = BrandTheme.Accent,
                BackColor = Color.Transparent,
                Dock = DockStyle.Bottom,
                AutoSize = true
            });

            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 4,
                Padding = new Padding(16, 14, 16, 14),
                BackColor = BrandTheme.Cream
            };
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 76));   // status badge
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 112));  // KPI strip
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 68));   // actions
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));   // details

            _statusBadge = new NativeLabel
            {
                Text = "● Not Tested",
                Dock = DockStyle.Fill,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                TextAlign = ContentAlignment.MiddleCenter,
                Font = BrandTheme.TitleFont,
                ForeColor = BrandTheme.MutedText,
                BackColor = BrandTheme.Blend(BrandTheme.CreamAlt, BrandTheme.Surface, 0.4),
                Margin = new Padding(0, 0, 0, 8)
            };
            root.Controls.Add(_statusBadge, 0, 0);

            var kpiRow = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 4,
                RowCount = 1,
                Margin = new Padding(0, 0, 0, 8)
            };
            for (var i = 0; i < 4; i++)
                kpiRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
            kpiRow.Controls.Add(KpiCard("Latency", BrandTheme.Primary, out _kpiLatency), 0, 0);
            kpiRow.Controls.Add(KpiCard("Server Version", BrandTheme.Accent, out _kpiServerVersion), 1, 0);
            kpiRow.Controls.Add(KpiCard("Table Count", BrandTheme.Warning, out _kpiTableCount), 2, 0);
            kpiRow.Controls.Add(KpiCard("Database Size", BrandTheme.PrimaryDark, out _kpiDatabaseSize), 3, 0);
            root.Controls.Add(kpiRow, 0, 1);

            var actions = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = true,
                Padding = new Padding(0, 6, 0, 6),
                BackColor = BrandTheme.Cream
            };
            _testButton = new NativeButton
            {
                Text = "Test Connection",
                Width = 220,
                Height = 52,
                Font = BrandTheme.TouchButtonFont,
                Margin = new Padding(0, 0, 10, 0)
            };
            BrandTheme.StylePrimaryButton(_testButton);
            _testButton.Click += async (s, e) => await TestConnectionAsync();

            _serverInfoButton = new NativeButton
            {
                Text = "Get Server Info",
                Width = 220,
                Height = 52,
                Font = BrandTheme.TouchButtonFont,
                Margin = new Padding(0, 0, 10, 0),
                Enabled = false
            };
            BrandTheme.StyleSecondaryButton(_serverInfoButton);
            _serverInfoButton.Click += async (s, e) => await LoadServerInfoAsync();

            actions.Controls.Add(_testButton);
            actions.Controls.Add(_serverInfoButton);
            root.Controls.Add(actions, 0, 2);

            var detailsCard = new CardPanel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(18, 14, 18, 14)
            };
            var detailsLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 3,
                BackColor = BrandTheme.Surface
            };
            detailsLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
            detailsLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 14));
            detailsLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            detailsLayout.Controls.Add(new NativeLabel
            {
                Text = "Server Details",
                Dock = DockStyle.Fill,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Font = BrandTheme.HeadingFont,
                ForeColor = BrandTheme.Text,
                BackColor = BrandTheme.Surface
            }, 0, 0);
            var bar = BrandTheme.CreateAccentBar();
            bar.Margin = new Padding(0, 2, 0, 8);
            detailsLayout.Controls.Add(bar, 0, 1);

            var resultLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2,
                BackColor = BrandTheme.Surface
            };
            resultLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            resultLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            _resultLabel = new NativeLabel
            {
                Text = "Press \"Test Connection\" to verify the database connection.",
                Dock = DockStyle.Fill,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Font = BrandTheme.BodyStrongFont,
                ForeColor = BrandTheme.MutedText,
                BackColor = BrandTheme.Surface
            };

            _detailsMemo = new NativeMemoEdit
            {
                Dock = DockStyle.Fill,
                Font = BrandTheme.BodyFont,
                Properties = { ReadOnly = true }
            };
            BrandTheme.StyleInput(_detailsMemo);

            resultLayout.Controls.Add(_resultLabel, 0, 0);
            resultLayout.Controls.Add(_detailsMemo, 0, 1);
            detailsLayout.Controls.Add(resultLayout, 0, 2);
            detailsCard.Controls.Add(detailsLayout);
            root.Controls.Add(detailsCard, 0, 3);

            Controls.Add(root);
            Controls.Add(header);
        }

        private static CardPanel KpiCard(string title, Color accent, out NativeLabel valueLabel)
        {
            var card = BrandTheme.CreateKpiCard(title, accent, out valueLabel);
            valueLabel.Font = BrandTheme.KpiStripFont;
            valueLabel.Text = "—";
            return card;
        }

        /// <summary>Large connection-status badge (tinted by state).</summary>
        private void SetBadge(string caption, Color accent, Color? foreColor = null)
        {
            _statusBadge.Text = "● " + FormLocalizer.Translate(caption);
            _statusBadge.ForeColor = foreColor ?? accent;
            _statusBadge.BackColor = BrandTheme.Blend(accent, BrandTheme.Surface, 0.75);
        }

        private void SetBusy(bool busy)
        {
            _busy = busy;
            if (IsDisposed) return;
            _testButton.Enabled = !busy;
            _serverInfoButton.Enabled = !busy && _connected;
            SetWaitCursor(busy);
        }

        private async System.Threading.Tasks.Task TestConnectionAsync()
        {
            if (_busy) return;
            SetBusy(true);
            try
            {
                _resultLabel.Text = FormLocalizer.TranslateMessage("Testing connection...");
                _resultLabel.ForeColor = BrandTheme.MutedText;
                SetBadge("Testing", BrandTheme.Warning, BrandTheme.WarningText);

                var result = await _connectionTestService.TestConnectionAsync(CancellationToken);
                if (IsDisposed) return;

                if (result != null && result.Success)
                {
                    _connected = true;
                    _kpiLatency.Text = $"{result.LatencyMs:#,##0} ms";
                    _resultLabel.Text = FormLocalizer.TranslateMessage($"SUCCESS - Connected in {result.LatencyMs}ms. Server version: {result.ServerVersion}");
                    _resultLabel.ForeColor = BrandTheme.PrimaryText;
                    SetBadge("Connected", BrandTheme.Primary, BrandTheme.PrimaryText);
                    _kpiServerVersion.Text = result.ServerVersion ?? "—";
                    _detailsMemo.Text = $"Latency: {result.LatencyMs} ms\r\nServer version: {result.ServerVersion}";
                }
                else
                {
                    _connected = false;
                    // Clear stale KPIs from an earlier successful test.
                    _kpiLatency.Text = result == null ? "—" : $"{result.LatencyMs:#,##0} ms";
                    _kpiServerVersion.Text = "—";
                    _kpiTableCount.Text = "—";
                    _kpiDatabaseSize.Text = "—";
                    _resultLabel.Text = FormLocalizer.TranslateMessage(
                        $"FAILED - {result?.ErrorMessage ?? "Unknown error"}");
                    _resultLabel.ForeColor = BrandTheme.DangerText;
                    SetBadge("Failed", BrandTheme.Danger, BrandTheme.DangerText);
                    _detailsMemo.Text = $"Error: {result?.ErrorMessage}\r\nLatency: {result?.LatencyMs} ms";
                }
            }
            catch (OperationCanceledException)
            {
                // Page closing; nothing to show.
            }
            catch (Exception ex)
            {
                if (IsDisposed) return;
                _connected = false;
                _resultLabel.Text = FormLocalizer.TranslateMessage($"FAILED - {ex.Message}");
                _resultLabel.ForeColor = BrandTheme.DangerText;
                SetBadge("Failed", BrandTheme.Danger, BrandTheme.DangerText);
                // Message only: a full stack trace can leak connection
                // details into a screenshot-able details box.
                _detailsMemo.Text = $"Error: {ex.Message}";
            }
            finally
            {
                SetBusy(false);
            }
        }

        private async System.Threading.Tasks.Task LoadServerInfoAsync()
        {
            if (_busy) return;
            SetBusy(true);
            try
            {
                var info = await _connectionTestService.GetServerInfoAsync(CancellationToken);
                var sizeBytes = await _connectionTestService.GetDatabaseSizeBytesAsync(CancellationToken);
                if (IsDisposed) return;
                if (info == null)
                    throw new InvalidOperationException("Server info is not available.");

                _kpiServerVersion.Text = info.Version;
                _kpiTableCount.Text = CommercialListUi.Count(info.TableCount);
                _kpiDatabaseSize.Text = $"{sizeBytes / (1024.0 * 1024.0):F2} MB";
                _detailsMemo.Text =
                    $"Server version : {info.Version}\r\n" +
                    $"Database       : {info.Database}\r\n" +
                    $"Table count    : {info.TableCount}\r\n" +
                    $"Database size  : {sizeBytes / (1024.0 * 1024.0):F2} MB\r\n" +
                    $"Server time    : {info.ServerTime:yyyy-MM-dd HH:mm:ss} UTC";
            }
            catch (OperationCanceledException)
            {
                // Page closing; nothing to show.
            }
            catch (Exception ex)
            {
                if (IsDisposed) return;
                _resultLabel.Text = FormLocalizer.TranslateMessage($"Failed to read server info: {ex.Message}");
                _resultLabel.ForeColor = BrandTheme.DangerText;
            }
            finally
            {
                SetBusy(false);
            }
        }
    }
}
