using System;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using DevExpress.XtraEditors;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// Displays a bounded, location-scoped summary of recent posted sales.
    /// </summary>
    public sealed class DashboardPage : XtraUserControl
    {
        private const int MaxRecentSales = 20;
        private readonly IDashboardService _dashboardService;
        private readonly SemaphoreSlim _loadGate = new(1, 1);
        private readonly CancellationTokenSource _disposeCancellation = new();
        private readonly DataGridView _salesGrid = new()
        {
            Name = "DashboardRecentSalesGrid",
            Dock = DockStyle.Fill,
            ReadOnly = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AllowUserToOrderColumns = true,
            MultiSelect = false,
            RowHeadersVisible = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            BackgroundColor = Color.White,
            BorderStyle = BorderStyle.None,
            EnableHeadersVisualStyles = false
        };
        private readonly LabelControl _emptyStateLabel = new()
        {
            Name = "DashboardRecentSalesEmptyState",
            Text = "Select Refresh to load recent sales.",
            Dock = DockStyle.Fill,
            AutoSizeMode = LabelAutoSizeMode.None,
            Appearance = { ForeColor = Color.FromArgb(100, 108, 120), TextOptions = { HAlignment = DevExpress.Utils.HorzAlignment.Center, VAlignment = DevExpress.Utils.VertAlignment.Center } }
        };
        private readonly LabelControl _statusLabel = new()
        {
            Name = "DashboardRecentSalesStatus",
            Text = "Ready",
            Dock = DockStyle.Fill,
            AutoSizeMode = LabelAutoSizeMode.None,
            Appearance = { ForeColor = Color.FromArgb(90, 98, 110) }
        };
        private readonly SimpleButton _refreshButton = new()
        {
            Name = "DashboardRefreshButton",
            Text = "Refresh",
            Dock = DockStyle.Fill,
            Height = 34
        };
        private int? _locationId;
        private bool _disposed;

        public DashboardPage(IDashboardService dashboardService)
        {
            _dashboardService = dashboardService ?? throw new ArgumentNullException(nameof(dashboardService));
            Name = nameof(DashboardPage);
            Dock = DockStyle.Fill;
            BuildLayout();
        }

        public async Task LoadAsync(int? locationId, CancellationToken cancellationToken = default)
        {
            _locationId = locationId;
            if (_disposed || IsDisposed || Disposing)
            {
                return;
            }

            using var linkedCancellation = CancellationTokenSource.CreateLinkedTokenSource(
                cancellationToken,
                _disposeCancellation.Token);
            var token = linkedCancellation.Token;
            var loadGateEntered = false;

            try
            {
                await _loadGate.WaitAsync(token);
                loadGateEntered = true;
                if (_disposed || IsDisposed || Disposing)
                {
                    return;
                }

                _refreshButton.Enabled = false;
                _refreshButton.Text = "Refreshing...";
                _statusLabel.Text = "Loading recent sales...";
                ShowEmptyState("Loading recent sales...");

                var sales = await _dashboardService.GetRecentSalesAsync(MaxRecentSales, locationId, token);
                token.ThrowIfCancellationRequested();
                if (_disposed || IsDisposed || Disposing)
                {
                    return;
                }

                BindSales(sales);
                _statusLabel.Text = $"Updated {DateTime.Now.ToString("g", CultureInfo.CurrentCulture)}";
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                // Closing the dashboard or cancelling its caller stops the in-flight read.
            }
            catch (UnauthorizedAccessException failure)
            {
                if (!_disposed && !IsDisposed && !Disposing)
                {
                    ShowEmptyState("Recent sales access denied.");
                    _statusLabel.Text = $"Access/location restriction: {failure.Message}";
                }
            }
            catch (Exception)
            {
                if (!_disposed && !IsDisposed && !Disposing)
                {
                    ShowEmptyState("Unable to load recent sales.");
                    _statusLabel.Text = "Could not load recent sales. Check the connection and refresh.";
                }
            }
            finally
            {
                if (loadGateEntered)
                {
                    _loadGate.Release();
                }

                if (!_disposed && !IsDisposed && !Disposing)
                {
                    _refreshButton.Enabled = true;
                    _refreshButton.Text = "Refresh";
                }
            }
        }

        private void BuildLayout()
        {
            _salesGrid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "InvoiceNo",
                HeaderText = "Invoice",
                DataPropertyName = nameof(RecentSaleRow.InvoiceNo),
                FillWeight = 21,
                MinimumWidth = 130
            });
            _salesGrid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "SaleDate",
                HeaderText = "Date and time",
                DataPropertyName = nameof(RecentSaleRow.SaleDate),
                FillWeight = 22,
                MinimumWidth = 130
            });
            _salesGrid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "Customer",
                HeaderText = "Customer",
                DataPropertyName = nameof(RecentSaleRow.Customer),
                FillWeight = 22,
                MinimumWidth = 120
            });
            _salesGrid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "TotalAmount",
                HeaderText = "Total",
                DataPropertyName = nameof(RecentSaleRow.TotalAmount),
                FillWeight = 15,
                MinimumWidth = 95,
                DefaultCellStyle = { Alignment = DataGridViewContentAlignment.MiddleRight, Format = "N2" }
            });
            _salesGrid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "Status",
                HeaderText = "Status",
                DataPropertyName = nameof(RecentSaleRow.Status),
                FillWeight = 15,
                MinimumWidth = 105
            });
            _salesGrid.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(237, 242, 247);
            _salesGrid.ColumnHeadersDefaultCellStyle.ForeColor = Color.FromArgb(47, 59, 74);
            _salesGrid.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point);
            _salesGrid.DefaultCellStyle.Font = new Font("Segoe UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
            _salesGrid.DefaultCellStyle.SelectionBackColor = Color.FromArgb(218, 236, 249);
            _salesGrid.DefaultCellStyle.SelectionForeColor = Color.FromArgb(35, 48, 66);
            _salesGrid.RowTemplate.Height = 30;

            _refreshButton.Click += async (_, _) => await LoadAsync(_locationId);

            var layout = new TableLayoutPanel
            {
                Name = "DashboardLayout",
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 4,
                Padding = new Padding(18),
                BackColor = Color.FromArgb(246, 248, 251)
            };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 54));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));

            var header = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                Margin = new Padding(0)
            };
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120));
            header.Controls.Add(new LabelControl
            {
                Text = "Dashboard",
                Dock = DockStyle.Fill,
                AutoSizeMode = LabelAutoSizeMode.None,
                Font = new Font("Segoe UI", 20F, FontStyle.Bold, GraphicsUnit.Point),
                Appearance = { ForeColor = Color.FromArgb(35, 48, 66) }
            }, 0, 0);
            header.Controls.Add(_refreshButton, 1, 0);
            layout.Controls.Add(header, 0, 0);

            var summary = new LabelControl
            {
                Text = "Recent sales: latest 20 posted invoices. Managers see their assigned location; Admins may view one or all locations.",
                Dock = DockStyle.Fill,
                AutoSizeMode = LabelAutoSizeMode.None,
                Appearance = { ForeColor = Color.FromArgb(90, 98, 110) }
            };
            layout.Controls.Add(summary, 0, 1);

            var gridHost = new PanelControl
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0),
                Padding = new Padding(8),
                BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.Simple
            };
            gridHost.Controls.Add(_salesGrid);
            gridHost.Controls.Add(_emptyStateLabel);
            _emptyStateLabel.BringToFront();
            _emptyStateLabel.Visible = true;
            layout.Controls.Add(gridHost, 0, 2);
            layout.Controls.Add(_statusLabel, 0, 3);

            Controls.Add(layout);
        }

        private void BindSales(System.Collections.Generic.IReadOnlyList<Sale> sales)
        {
            ArgumentNullException.ThrowIfNull(sales);
            var rows = sales
                .Take(MaxRecentSales)
                .Select(sale => new RecentSaleRow(
                    string.IsNullOrWhiteSpace(sale.InvoiceNo) ? $"Sale #{sale.Id}" : sale.InvoiceNo,
                    sale.SaleDate.ToString("g", CultureInfo.CurrentCulture),
                    sale.CustomerName ?? (sale.CustomerId.HasValue ? $"Customer #{sale.CustomerId.Value}" : "Walk-in"),
                    sale.TotalAmount,
                    sale.Status ?? "Unknown"))
                .ToList();

            _salesGrid.DataSource = rows;
            _emptyStateLabel.Visible = rows.Count == 0;
            if (rows.Count == 0)
            {
                _emptyStateLabel.Text = "No recent sales found.";
                _emptyStateLabel.BringToFront();
            }
        }

        private void ShowEmptyState(string message)
        {
            _salesGrid.DataSource = null;
            _emptyStateLabel.Text = message;
            _emptyStateLabel.Visible = true;
            _emptyStateLabel.BringToFront();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !_disposed)
            {
                _disposed = true;
                _disposeCancellation.Cancel();
                _disposeCancellation.Dispose();
            }

            base.Dispose(disposing);
        }

        private sealed record RecentSaleRow(
            string InvoiceNo,
            string SaleDate,
            string Customer,
            decimal TotalAmount,
            string Status);
    }
}
