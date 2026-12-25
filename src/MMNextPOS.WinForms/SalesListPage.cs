using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Extensions.DependencyInjection;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.WinForms.Services;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// List page for Sales entity using the generic ListPage base class.
    /// </summary>
    public partial class SalesListPage : ListPage<Sale, ISalesService>
    {
        private readonly ISaleTempService _saleTempService;
        private NativeButton _resumeDraftButton = null!;
        private NativeButton _voidSaleButton = null!;
        private NativeButton _printReceiptButton = null!;

        public SalesListPage(
            ISalesService service,
            ISaleTempService saleTempService,
            IServiceProvider serviceProvider)
            : base(service, serviceProvider)
        {
            _saleTempService = saleTempService ?? throw new ArgumentNullException(nameof(saleTempService));
        }

        protected override string GetPageTitle() => "Sales";

        // Base New/Edit/Delete were no-ops here; the real actions are the
        // New Sale / Hold Sale / Void Sale / Print Receipt toolbar buttons.
        protected override bool ShowNewButton => false;
        protected override bool ShowEditButton => false;
        protected override bool ShowDeleteButton => false;

        protected override void InitializeComponent()
        {
            base.InitializeComponent();

            // Add custom toolbar buttons using AppendToolbarButton (base class method)
            // This properly adds buttons to the FlowLayoutPanel inside the toolbar
            _resumeDraftButton = AppendToolbarButton("Resume Draft", async (s, e) => await OnResumeDraftAsync(), 110);
            _resumeDraftButton.ToolTip = "Resume a saved draft";

            _voidSaleButton = AppendToolbarButton("Void Sale", async (s, e) => await OnVoidSaleAsync(), 100);
            _voidSaleButton.ToolTip = "Void a completed sale";

            _printReceiptButton = AppendToolbarButton("Print Receipt", async (s, e) => await OnPrintReceiptAsync(), 110);
            _printReceiptButton.ToolTip = "Print receipt for the selected sale";
            _printReceiptButton.Enabled = false; // disabled until a sale is selected

            _grid.SelectionChanged += PrintReceiptButton_SelectionChanged;
        }

        protected override void ConfigureColumns(DataGridView view)
        {
            view.Columns.Clear();
            view.Columns.AddRange(new[]
            {
                new DataGridViewTextBoxColumn { DataPropertyName = "Id", HeaderText = "Sale #", Width = 80, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "CustomerName", HeaderText = "Customer", Width = 200, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "SaleDate", HeaderText = "Date", Width = 150, Visible = true },
                new DataGridViewTextBoxColumn { DataPropertyName = "TotalAmount", HeaderText = "Total", Width = 120, Visible = true, DefaultCellStyle = { Format = "c2" } },
                new DataGridViewTextBoxColumn { DataPropertyName = "Status", HeaderText = "Status", Width = 120, Visible = true }
            });
        }

        protected override async Task<IEnumerable<Sale>> GetItemsAsync(CancellationToken cancellationToken)
        {
            var sales = await _service.GetAllAsync();

            // Apply date from filter. _filterDateFrom is null when the NativeDateEdit shows
            // NullDate (DateTime.MinValue / no date picked), so no filter is applied.
            if (_filterDateFrom.HasValue)
            {
                sales = sales.Where(s => s.SaleDate >= _filterDateFrom.Value).ToList();
            }

            // Apply date to filter. _filterDateTo is null when the NativeDateEdit shows
            // NullDate (DateTime.MinValue / no date picked), so no filter is applied.
            if (_filterDateTo.HasValue)
            {
                var toDate = _filterDateTo.Value;
                sales = sales.Where(s => s.SaleDate < toDate.Date.AddDays(1)).ToList();
            }

            // Apply status filter. "All" means no filter, consistent with ListPage base
            // class convention (EditValueChanged maps "All" -> empty). Filtering on
            // status == "All" would otherwise return zero rows.
            var status = _statusFilter?.EditValue?.ToString();
            if (!string.IsNullOrWhiteSpace(status) && status != "All")
            {
                sales = sales.Where(s => s.Status == status).ToList();
            }

            // Return most recent 100 after filtering
            return sales.OrderByDescending(s => s.SaleDate).Take(100);
        }

        protected override Task OnEditAsync(Sale entity)
        {
            // Edit handled by derived forms
            return Task.CompletedTask;
        }

        protected override Task DeleteAsync(int id, CancellationToken cancellationToken)
        {
            // Delete handled by derived forms
            return Task.CompletedTask;
        }

        private async Task OnResumeDraftAsync()
        {
            try
            {
                SetWaitCursor(true);

                // Load all drafts
                var drafts = await _saleTempService.GetAllAsync(CancellationToken);
                var draftList = drafts.Where(d => d.Status == "Draft").ToList();

                if (!draftList.Any())
                {
                    ShowInfo("No drafts available to resume.");
                    return;
                }

                // Show draft selection dialog
                using var selector = new DraftSelectorForm(draftList);
                if (selector.ShowDialog(this) != DialogResult.OK || selector.SelectedDraft == null)
                    return;

                // Open NewSaleForm with selected draft
                var newSaleForm = _serviceProvider.GetRequiredService<NewSaleForm>();
                newSaleForm.SetDraft(selector.SelectedDraft);
                if (newSaleForm.ShowDialog(this) == DialogResult.OK)
                {
                    // Refresh the list after completing the sale
                    await LoadAsync();
                }
            }
            catch (Exception ex)
            {
                ShowError($"Failed to resume draft: {ex.Message}");
            }
            finally
            {
                SetWaitCursor(false);
            }
        }

        private async Task OnVoidSaleAsync()
        {
            try
            {
                SetWaitCursor(true);

                // Get selected sale
                var sale = SelectedEntity;
                if (sale == null)
                {
                    ShowInfo("Please select a sale to void.");
                    return;
                }

                // Check if sale can be voided
                if (sale.Status == "Voided")
                {
                    ShowInfo("This sale is already voided.");
                    return;
                }

                if (sale.Status == "Returned" || sale.Status == "PartiallyReturned")
                {
                    ShowInfo($"Cannot void a {sale.Status?.ToLower() ?? "returned"} sale. Process a return reversal instead.");
                    return;
                }

                var reason = ShowInputBox(
                    "Enter reason for voiding this sale:",
                    "Void Sale",
                    "Customer request");

                if (string.IsNullOrWhiteSpace(reason))
                {
                    ShowInfo("Void cancelled - no reason provided.");
                    return;
                }

                if (!ShowConfirm($"Are you sure you want to void sale #{sale.Id}?\n\nReason: {reason}"))
                {
                    return;
                }

                // POS standard: cashiers cannot void; a manager must approve
                // with password/PIN unless the signed-in role holds sale.void.
                var (voidAllowed, _) = await PosUiGuard.EnsurePermissionAsync(
                    this, _serviceProvider, PosPermissions.SaleVoid,
                    $"Void sale #{sale.Id} ({sale.TotalAmount:N0} Ks) — {reason}");
                if (!voidAllowed)
                {
                    ShowInfo("Void cancelled — manager approval is required.");
                    return;
                }

                try
                {
                    SetWaitCursor(true);

                    // Call the void service
                    var voidedSale = await _service.VoidSaleAsync(sale.Id, reason, CancellationToken);

                    ShowInfo($"Sale #{voidedSale.Id} voided successfully.");

                    // Refresh the list
                    await LoadAsync();
                }
                catch (Exception ex)
                {
                    ShowError($"Failed to void sale: {ex.Message}");
                }
                finally
                {
                    SetWaitCursor(false);
                }
            }
            catch (Exception ex)
            {
                ShowError($"Failed to void sale: {ex.Message}");
            }
            finally
            {
                SetWaitCursor(false);
            }
        }

        private async Task ApplyFilterAsync()
        {
            try
            {
                SetWaitCursor(true);
                await LoadAsync();
            }
            catch (Exception ex)
            {
                ShowError($"Failed to apply filter: {ex.Message}");
            }
            finally
            {
                SetWaitCursor(false);
            }
        }

        private async Task ExportSalesAsync()
        {
            try
            {
                SetWaitCursor(true);

                var sales = await _service.GetAllAsync();

                // Apply filters
                if (_dateFromEdit.EditValue != null)
                {
                    var fromDate = (DateTime)_dateFromEdit.EditValue;
                    sales = sales.Where(s => s.SaleDate >= fromDate).ToList();
                }

                if (_dateToEdit.EditValue != null)
                {
                    var toDate = (DateTime)_dateToEdit.EditValue;
                    sales = sales.Where(s => s.SaleDate < toDate.Date.AddDays(1)).ToList();
                }

                if (!string.IsNullOrWhiteSpace(_statusFilter.EditValue?.ToString()))
                {
                    var status = _statusFilter.EditValue.ToString();
                    if (status != "All")
                    {
                        sales = sales.Where(s => s.Status == status).ToList();
                    }
                }

                // Generate CSV
                var csv = new System.Text.StringBuilder();
                csv.AppendLine("Sale #,Date,Customer,Total,Status");

                foreach (var sale in sales.OrderByDescending(s => s.SaleDate))
                {
                    csv.AppendLine($"{sale.Id},{sale.SaleDate:yyyy-MM-dd HH:mm},{sale.CustomerName ?? "Walk-in"},{sale.TotalAmount:C2},{sale.Status}");
                }

                // Save to file
                var saveDialog = new SaveFileDialog
                {
                    Filter = "CSV Files|*.csv",
                    FileName = $"Sales_{DateTime.Now:yyyyMMdd_HHmmss}.csv"
                };

                if (saveDialog.ShowDialog(this) == DialogResult.OK)
                {
                    await System.IO.File.WriteAllTextAsync(saveDialog.FileName, csv.ToString());
                    ShowInfo($"Exported {sales.Count} sales to {saveDialog.FileName}");
                }
            }
            catch (Exception ex)
            {
                ShowError($"Failed to export: {ex.Message}");
            }
            finally
            {
                SetWaitCursor(false);
            }
        }

        private System.Drawing.Image? GetResumeDraftIcon()
        {
            return null;
        }

        private async Task OnPrintReceiptAsync()
        {
            // Validate that a sale is selected
            // Retrieve the selected sale
            var sale = SelectedEntity;
            if (sale == null)
            {
                ShowInfo("Please select a sale to print.");
                return;
            }

            try
            {
                // Get sale details to compute total (optional but helpful)
                var details = await _service.GetSaleDetailsAsync(sale.Id, CancellationToken);

                // Generate receipt PDF using the report service
                var reportService = _serviceProvider.GetRequiredService<IReportService>();
                byte[] pdfBytes = await reportService.GenerateSaleReceiptAsync(sale.Id, CancellationToken);

                // Show SaveFileDialog for user to choose save location
                using var saveDialog = new SaveFileDialog
                {
                    Filter = "PDF Files (*.pdf)|*.pdf",
                    FileName = $"Receipt_Sale{sale.Id}.pdf",
                    Title = "Save Receipt PDF"
                };

                if (saveDialog.ShowDialog(this) != DialogResult.OK)
                {
                    // User cancelled
                    return;
                }

                // Save PDF to the selected location
                await File.WriteAllBytesAsync(saveDialog.FileName, pdfBytes, CancellationToken);
            }
            catch (Exception ex)
            {
                ShowError($"Failed to print receipt: {ex.Message}");
            }
            finally
            {
                // Re‑enable the button after the operation completes (whether success or failure)
                _printReceiptButton.Enabled = true;
            }
        }

        private void PrintReceiptButton_SelectionChanged(object? sender, EventArgs e)
        {
            _printReceiptButton.Enabled = SelectedEntity != null;
        }
    }

    /// <summary>
    /// Dialog for selecting a draft to resume.
    /// </summary>
    public class DraftSelectorForm : Form
    {
        public SaleTemp? SelectedDraft { get; private set; }

        private readonly DataGridView _grid = NativeGridHelper.CreateListGrid();
        private readonly NativeButton _okButton = new();
        private readonly NativeButton _cancelButton = new();

        public DraftSelectorForm(IEnumerable<SaleTemp> drafts)
        {
            this.Text = "Select Draft to Resume";
            this.Size = new Size(600, 400);
            this.StartPosition = FormStartPosition.CenterParent;
            this.FormBorderStyle = FormBorderStyle.Sizable;

            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2,
                Padding = new Padding(10)
            };
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));

            _grid.Columns.AddRange(new DataGridViewColumn[]
            {
                NativeGridHelper.TextColumn("Id", "Draft #", 80),
                NativeGridHelper.TextColumn("CustomerName", "Customer", 200),
                NativeGridHelper.TextColumn("SaleDate", "Date", 150),
                NativeGridHelper.TextColumn("TotalAmount", "Total", 120, "c2"),
                NativeGridHelper.TextColumn("Status", "Status", 100)
            });
            NativeGridHelper.FinalizeColumns<SaleTemp>(_grid);
            _grid.DataSource = new SortableBindingList<SaleTemp>(drafts);
            _grid.DoubleClick += (s, e) => { if (_grid.CurrentRow != null) AcceptSelection(); };

            var buttonPanel = new NativePanel { Dock = DockStyle.Fill, BorderStyle = BorderStyle.None };
            _okButton.Text = "Resume";
            _okButton.Location = new Point(10, 10);
            _okButton.Width = 100;
            _okButton.Height = 30;
            _okButton.Click += (s, e) => AcceptSelection();

            _cancelButton.Text = "Cancel";
            _cancelButton.Location = new Point(120, 10);
            _cancelButton.Width = 100;
            _cancelButton.Height = 30;
            _cancelButton.Click += (s, e) => this.DialogResult = DialogResult.Cancel;

            buttonPanel.Controls.Add(_okButton);
            buttonPanel.Controls.Add(_cancelButton);

            layout.Controls.Add(_grid, 0, 0);
            layout.Controls.Add(buttonPanel, 0, 1);
            this.Controls.Add(layout);
        }

        private void AcceptSelection()
        {
            var row = _grid.CurrentRow?.DataBoundItem as SaleTemp;
            if (row != null)
            {
                SelectedDraft = row;
                this.DialogResult = DialogResult.OK;
            }
        }
    }
}
