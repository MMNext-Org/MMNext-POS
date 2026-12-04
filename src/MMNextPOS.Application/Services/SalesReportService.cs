using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure.Repositories;

namespace MMNextPOS.Application.Services
{
    public class SalesReportService : ISalesReportService
    {
        private const string RequestedReportDateMeaning = "Requested report date only; it does not filter ledger rows.";
        private const string CurrentOutstandingBalanceBasis = "Current ledger values at report generation, including all active rows regardless of transaction date; not a historical snapshot as of the requested report date.";
        private const string PostedSalesRevenueBasis = "Sales.TotalAmount for Completed, PartiallyReturned, and Returned sales; gross sale amounts, including fully returned sales, with returns not deducted.";
        private const string ListedSalesAmountBasis = "Each listed row shows Sales.TotalAmount regardless of status; non-posted rows are excluded from TotalRevenue.";

        private static (DateTime FromDateUtc, DateTime ToDateUtc, DateTime ToDateExclusiveUtc) NormalizeUtcCalendarDateRange(
            DateTime fromDate,
            DateTime toDate)
        {
            // These inputs represent selected calendar dates, not instants. Preserve their date
            // components and interpret those dates as UTC regardless of DateTime.Kind.
            var fromDateUtc = new DateTime(fromDate.Year, fromDate.Month, fromDate.Day, 0, 0, 0, DateTimeKind.Utc);
            var toDateUtc = new DateTime(toDate.Year, toDate.Month, toDate.Day, 0, 0, 0, DateTimeKind.Utc);
            if (fromDateUtc > toDateUtc)
            {
                throw new ArgumentException("The start date must be on or before the end date.", nameof(toDate));
            }

            if (toDateUtc == DateTime.MaxValue.Date)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(toDate),
                    toDate,
                    "The end date must be earlier than the maximum supported date because the next day's UTC midnight cannot be represented.");
            }

            return (fromDateUtc, toDateUtc, toDateUtc.AddDays(1));
        }

        private readonly IReportMenusRepository _reportMenuRepo;
        private readonly ISaleRepository _saleRepo;
        private readonly ICustomerOutstandingRepository _customerOutstandingRepo;
        private readonly ISupplierOutstandingRepository _supplierOutstandingRepo;
        private readonly ISalesReturnRepository _salesReturnRepo;
        private readonly ISalesReturnDetailRepository _salesReturnDetailRepo;
        private readonly ISaleDetailRepository _saleDetailRepo;
        private readonly IPaymentRepository _paymentRepo;
        private readonly IAuditService _auditService;
        private readonly IUserSession _userSession;
        private readonly IMenuRoleService _menuRoleService;

        public SalesReportService(
            IReportMenusRepository reportMenuRepo,
            ISaleRepository saleRepo,
            ICustomerOutstandingRepository customerOutstandingRepo,
            ISupplierOutstandingRepository supplierOutstandingRepo,
            ISalesReturnRepository salesReturnRepo,
            ISalesReturnDetailRepository salesReturnDetailRepo,
            ISaleDetailRepository saleDetailRepo,
            IPaymentRepository paymentRepo,
            IAuditService auditService,
            IUserSession userSession,
            IMenuRoleService menuRoleService)
        {
            _reportMenuRepo = reportMenuRepo ?? throw new ArgumentNullException(nameof(reportMenuRepo));
            _saleRepo = saleRepo ?? throw new ArgumentNullException(nameof(saleRepo));
            _customerOutstandingRepo = customerOutstandingRepo ?? throw new ArgumentNullException(nameof(customerOutstandingRepo));
            _supplierOutstandingRepo = supplierOutstandingRepo ?? throw new ArgumentNullException(nameof(supplierOutstandingRepo));
            _salesReturnRepo = salesReturnRepo ?? throw new ArgumentNullException(nameof(salesReturnRepo));
            _salesReturnDetailRepo = salesReturnDetailRepo ?? throw new ArgumentNullException(nameof(salesReturnDetailRepo));
            _saleDetailRepo = saleDetailRepo ?? throw new ArgumentNullException(nameof(saleDetailRepo));
            _paymentRepo = paymentRepo ?? throw new ArgumentNullException(nameof(paymentRepo));
            _auditService = auditService ?? throw new ArgumentNullException(nameof(auditService));
            _userSession = userSession ?? throw new ArgumentNullException(nameof(userSession));
            _menuRoleService = menuRoleService ?? throw new ArgumentNullException(nameof(menuRoleService));
        }

        public async Task<byte[]> GenerateSalesInvoiceReportAsync(int saleId, CancellationToken cancellationToken = default)
        {
            await _auditService.LogAsync(nameof(SalesReportService), saleId, "GenerateSalesInvoiceReport", null, null, 1, "System", $"Generated sales invoice report for sale {saleId}", cancellationToken).ConfigureAwait(false);

            var sale = await _saleRepo.GetByIdAsync(saleId, cancellationToken).ConfigureAwait(false);
            if (sale == null)
            {
                throw new KeyNotFoundException($"Sale {saleId} not found");
            }

            var saleDetails = await _saleDetailRepo.GetBySaleIdAsync(sale.Id, cancellationToken).ConfigureAwait(false);
            var paymentHistory = await _paymentRepo.GetBySaleAsync(sale.Id, cancellationToken).ConfigureAwait(false);
            var financialSummary = SaleFinancialSummaryCalculator.Calculate(
                sale,
                Array.Empty<Invoice>(),
                Array.Empty<SalesReturn>(),
                paymentHistory);

            var reportData = new
            {
                ReportTitle = "Sales Invoice Report",
                InvoiceNo = sale.InvoiceNo,
                SaleDate = sale.SaleDate,
                CustomerId = sale.CustomerId,
                TotalAmount = sale.TotalAmount,
                DiscountAmount = saleDetails.Sum(detail => detail.DiscountAmount),
                TaxAmount = saleDetails.Sum(detail => detail.TaxAmount),
                NetAmount = sale.TotalAmount,
                AmountReceived = financialSummary.AmountReceived,
                AmountReversed = financialSummary.AmountReversed,
                PaidAmount = financialSummary.NetPaid,
                Status = sale.Status,
                LineItems = saleDetails.Select(detail => new
                {
                    detail.ProductId,
                    detail.Quantity,
                    detail.UnitPrice,
                    detail.DiscountAmount,
                    detail.TaxAmount,
                    detail.LineTotal
                }).ToList()
            };

            var json = System.Text.Json.JsonSerializer.Serialize(reportData, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
            return System.Text.Encoding.UTF8.GetBytes(json);
        }

        public async Task<byte[]> GenerateSalesInvoiceReportByNoAsync(string invoiceNo, CancellationToken cancellationToken = default)
        {
            var sale = await _saleRepo.GetByInvoiceNoAsync(invoiceNo, cancellationToken).ConfigureAwait(false);
            if (sale == null)
            {
                throw new KeyNotFoundException($"Sales invoice {invoiceNo} not found");
            }

            return await GenerateSalesInvoiceReportAsync(sale.Id, cancellationToken).ConfigureAwait(false);
        }

        public Task<byte[]> GenerateSalesHistoryReportAsync(
            int? customerId,
            DateTime fromDate,
            DateTime toDate,
            CancellationToken cancellationToken = default)
        {
            return GenerateSalesHistoryReportAsync(customerId, fromDate, toDate, null, null, cancellationToken);
        }

        public async Task<byte[]> GenerateSalesHistoryReportAsync(
            int? customerId,
            DateTime fromDate,
            DateTime toDate,
            string? status,
            int? locationId,
            CancellationToken cancellationToken = default)
        {
            await EnsureCanViewSalesHistoryAsync(cancellationToken).ConfigureAwait(false);

            var (fromDateUtc, toDateUtc, toDateExclusiveUtc) = NormalizeUtcCalendarDateRange(fromDate, toDate);
            await _auditService.LogAsync(nameof(SalesReportService), customerId ?? 0, "GenerateSalesHistoryReport", null, null, 1, "System", $"Generated sales history report from {fromDateUtc:yyyy-MM-dd} to {toDateUtc:yyyy-MM-dd} UTC", cancellationToken).ConfigureAwait(false);

            var allSales = await _saleRepo.GetAllAsync(cancellationToken);

            var sales = allSales
                .Where(s => (!customerId.HasValue || s.CustomerId == customerId.Value)
                           && (string.IsNullOrWhiteSpace(status) || string.Equals(s.Status, status, StringComparison.OrdinalIgnoreCase))
                           && (!locationId.HasValue || s.LocationId == locationId.Value)
                           && s.SaleDate >= fromDateUtc && s.SaleDate < toDateExclusiveUtc)
                .OrderByDescending(s => s.SaleDate)
                .Take(50)
                .ToList();
            var postedSales = sales
                .Where(s => DailySalesSummaryCalculator.IsPostedSaleStatus(s.Status))
                .ToList();

            var reportData = new
            {
                ReportTitle = "Sales History Report",
                FromDate = fromDateUtc,
                ToDate = toDateUtc,
                CustomerId = customerId,
                SalesDateFilter = "SaleDate",
                DateRangeTimeZone = "UTC",
                DateRangeEndInclusive = true,
                TotalSales = sales.Count,
                TotalSalesMeaning = "Count of listed rows (maximum 50), including all statuses.",
                PostedSalesCount = postedSales.Count,
                TotalRevenue = postedSales.Sum(s => s.TotalAmount),
                RevenueBasis = PostedSalesRevenueBasis,
                RevenueScope = "Calculated from listed rows; the list is capped at 50.",
                SalesRowAmountBasis = ListedSalesAmountBasis,
                Sales = sales.Select(s => new
                {
                    SaleId = s.Id,
                    InvoiceNo = s.InvoiceNo,
                    SaleDate = s.SaleDate,
                    CustomerId = s.CustomerId,
                    TotalAmount = s.TotalAmount,
                    Status = s.Status
                }).ToList()
            };

            var json = System.Text.Json.JsonSerializer.Serialize(reportData, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
            return System.Text.Encoding.UTF8.GetBytes(json);
        }

        private async Task EnsureCanViewSalesHistoryAsync(CancellationToken cancellationToken)
        {
            if (!_userSession.IsAuthenticated || _userSession.Roles == null)
            {
                throw new UnauthorizedAccessException("The current user is not allowed to view report 'SALE_HISTORY'.");
            }

            var roleIds = _userSession.Roles
                .Where(role => role.Id > 0 && role.IsActive && !role.IsDeleted)
                .Select(role => role.Id)
                .ToHashSet();
            if (roleIds.Count == 0)
            {
                throw new UnauthorizedAccessException("The current user is not allowed to view report 'SALE_HISTORY'.");
            }

            var reportMenus = await _reportMenuRepo.GetAllAsync(cancellationToken).ConfigureAwait(false);
            var hasSalesHistoryMenu = reportMenus.Any(reportMenu =>
                reportMenu.IsReport
                && BuiltInReportRequestParser.TryResolveKind(reportMenu.Code, out var reportKind)
                && reportKind == BuiltInReportKind.SalesHistory);
            if (!hasSalesHistoryMenu)
            {
                throw new UnauthorizedAccessException("The current user is not allowed to view report 'SALE_HISTORY'.");
            }

            var menuRoles = await _menuRoleService.GetAllAsync(cancellationToken).ConfigureAwait(false);
            var hasViewGrant = menuRoles.Any(permission =>
                !permission.IsDeleted
                && permission.CanView
                && roleIds.Contains(permission.RoleId)
                && BuiltInReportRequestParser.TryResolveKind(permission.MenuCode, out var permissionKind)
                && permissionKind == BuiltInReportKind.SalesHistory);
            if (!hasViewGrant)
            {
                throw new UnauthorizedAccessException("The current user is not allowed to view report 'SALE_HISTORY'.");
            }
        }

        public async Task<byte[]> GenerateSalesByDateRangeAsync(DateTime fromDate, DateTime toDate, CancellationToken cancellationToken = default)
        {
            await EnsureCanViewSalesHistoryAsync(cancellationToken).ConfigureAwait(false);

            var (fromDateUtc, toDateUtc, toDateExclusiveUtc) = NormalizeUtcCalendarDateRange(fromDate, toDate);
            await _auditService.LogAsync(nameof(SalesReportService), 0, "GenerateSalesByDateRangeReport", null, null, 1, "System", $"Generated sales by date range report from {fromDateUtc:yyyy-MM-dd} to {toDateUtc:yyyy-MM-dd} UTC", cancellationToken).ConfigureAwait(false);

            var allSales = await _saleRepo.GetAllAsync(cancellationToken);

            var sales = allSales
                .Where(s => s.SaleDate >= fromDateUtc && s.SaleDate < toDateExclusiveUtc)
                .OrderByDescending(s => s.SaleDate)
                .ToList();
            var postedSales = sales
                .Where(s => DailySalesSummaryCalculator.IsPostedSaleStatus(s.Status))
                .ToList();

            var reportData = new
            {
                ReportTitle = "Sales by Date Range Report",
                FromDate = fromDateUtc,
                ToDate = toDateUtc,
                SalesDateFilter = "SaleDate",
                DateRangeTimeZone = "UTC",
                DateRangeEndInclusive = true,
                TotalSales = sales.Count,
                TotalSalesMeaning = "Count of all matching sale records, including non-posted statuses; all matching records are listed.",
                PostedSalesCount = postedSales.Count,
                TotalRevenue = postedSales.Sum(s => s.TotalAmount),
                RevenueBasis = PostedSalesRevenueBasis,
                SalesRowAmountBasis = ListedSalesAmountBasis,
                Sales = sales.Select(s => new
                {
                    InvoiceNo = s.InvoiceNo,
                    SaleDate = s.SaleDate,
                    CustomerId = s.CustomerId,
                    TotalAmount = s.TotalAmount,
                    Status = s.Status
                }).ToList()
            };

            var json = System.Text.Json.JsonSerializer.Serialize(reportData, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
            return System.Text.Encoding.UTF8.GetBytes(json);
        }

        public async Task<byte[]> GenerateSalesSummaryByProductAsync(DateTime fromDate, DateTime toDate, CancellationToken cancellationToken = default)
        {
            await EnsureCanViewSalesHistoryAsync(cancellationToken).ConfigureAwait(false);
            await _auditService.LogAsync(nameof(SalesReportService), 0, "GenerateSalesSummaryByProductReport", null, null, 1, "System", $"Generated sales summary by product report from {fromDate:yyyy-MM-dd} to {toDate:yyyy-MM-dd}", cancellationToken).ConfigureAwait(false);

            var saleDetails = await _saleDetailRepo.GetBySaleDateRangeAsync(fromDate, toDate, cancellationToken).ConfigureAwait(false);
            var salesReturns = await _salesReturnRepo.GetByDateRangeAsync(fromDate, toDate, cancellationToken).ConfigureAwait(false);
            var completedReturns = (salesReturns ?? Array.Empty<SalesReturn>())
                .Where(salesReturn => string.Equals(salesReturn.Status, "Completed", StringComparison.OrdinalIgnoreCase))
                .ToList();
            var completedReturnIds = completedReturns.Select(salesReturn => salesReturn.Id).ToHashSet();
            var returnDetails = await _salesReturnDetailRepo
                .GetByReturnDateRangeAsync(fromDate, toDate, cancellationToken)
                .ConfigureAwait(false);
            var completedReturnDetails = (returnDetails ?? Array.Empty<SalesReturnDetail>())
                .Where(detail => completedReturnIds.Contains(detail.SalesReturnId))
                .ToList();

            var salesByProduct = saleDetails
                .GroupBy(detail => detail.ProductId)
                .ToDictionary(
                    group => group.Key,
                    group =>
                    {
                        var firstDetail = group.First();
                        return new
                        {
                            ProductName = firstDetail.Product?.Name ?? $"Product {group.Key}",
                            Sku = firstDetail.Product?.Sku,
                            QuantitySold = group.Sum(detail => (long)detail.Quantity),
                            GrossSales = group.Sum(detail => detail.UnitPrice * detail.Quantity),
                            DiscountAmount = group.Sum(detail => detail.DiscountAmount),
                            TaxAmount = group.Sum(detail => detail.TaxAmount),
                            SalesLineTotal = group.Sum(detail => detail.LineTotal)
                        };
                    });
            var returnDetailsByProduct = completedReturnDetails
                .GroupBy(detail => detail.ProductId)
                .ToDictionary(group => group.Key, group => group.ToList());
            var returnAmountsByProduct = new Dictionary<int, decimal>();
            var productsWithUnallocatedReturnAmount = new HashSet<int>();
            var unallocatedReturnAmount = 0m;
            var unallocatedReturnCount = 0;

            foreach (var salesReturn in completedReturns)
            {
                var productIds = completedReturnDetails
                    .Where(detail => detail.SalesReturnId == salesReturn.Id)
                    .Select(detail => detail.ProductId)
                    .Distinct()
                    .ToList();
                if (productIds.Count == 1)
                {
                    var productId = productIds[0];
                    returnAmountsByProduct[productId] = returnAmountsByProduct.GetValueOrDefault(productId) + salesReturn.TotalAmount;
                    continue;
                }

                unallocatedReturnCount++;
                unallocatedReturnAmount += salesReturn.TotalAmount;
                foreach (var productId in productIds)
                {
                    productsWithUnallocatedReturnAmount.Add(productId);
                }
            }

            var items = salesByProduct.Keys
                .Concat(returnDetailsByProduct.Keys)
                .Concat(returnAmountsByProduct.Keys)
                .Concat(productsWithUnallocatedReturnAmount)
                .Distinct()
                .Select(productId =>
                {
                    salesByProduct.TryGetValue(productId, out var sales);
                    returnDetailsByProduct.TryGetValue(productId, out var productReturnDetails);
                    var returnProduct = productReturnDetails?.Select(detail => detail.Product).FirstOrDefault(product => product != null);
                    var hasUnallocatedReturnAmount = productsWithUnallocatedReturnAmount.Contains(productId);

                    return new
                    {
                        ProductId = productId,
                        ProductName = sales?.ProductName ?? returnProduct?.Name ?? $"Product {productId}",
                        Sku = sales?.Sku ?? returnProduct?.Sku,
                        QuantitySold = sales?.QuantitySold ?? 0L,
                        GrossSales = sales?.GrossSales ?? 0m,
                        DiscountAmount = sales?.DiscountAmount ?? 0m,
                        TaxAmount = sales?.TaxAmount ?? 0m,
                        SalesLineTotal = sales?.SalesLineTotal ?? 0m,
                        SalesAmount = sales?.SalesLineTotal ?? 0m,
                        QuantityReturned = productReturnDetails?.Sum(detail => (long)detail.Quantity) ?? 0L,
                        ReturnAmount = hasUnallocatedReturnAmount
                            ? (decimal?)null
                            : returnAmountsByProduct.GetValueOrDefault(productId),
                        ReturnAmountStatus = hasUnallocatedReturnAmount ? "Unavailable" : "Known"
                    };
                })
                .OrderByDescending(item => item.SalesLineTotal)
                .ThenBy(item => item.ProductName, StringComparer.OrdinalIgnoreCase)
                .ToList();

            var reportData = new
            {
                ReportTitle = "Sales Summary by Product Report",
                FromDate = fromDate,
                ToDate = toDate,
                SalesDateFilter = "SaleDate",
                ReturnDateFilter = "ReturnDate",
                DateRangeEndInclusive = true,
                GroupBy = "Product",
                TotalProducts = items.Count,
                TotalQuantitySold = items.Sum(item => item.QuantitySold),
                TotalGrossSales = items.Sum(item => item.GrossSales),
                TotalDiscountAmount = items.Sum(item => item.DiscountAmount),
                TotalTaxAmount = items.Sum(item => item.TaxAmount),
                TotalSalesLineTotal = items.Sum(item => item.SalesLineTotal),
                TotalSalesAmount = items.Sum(item => item.SalesAmount),
                TotalQuantityReturned = items.Sum(item => item.QuantityReturned),
                TotalReturnAmount = completedReturns.Sum(salesReturn => salesReturn.TotalAmount),
                UnallocatedReturnAmount = unallocatedReturnAmount,
                ReturnAmountAllocationComplete = unallocatedReturnCount == 0,
                ReturnAmountNote = unallocatedReturnCount == 0
                    ? null
                    : "Return amounts are assigned to a product only when all detail lines in a return identify one product. Multi-product or detail-less returns are not allocated because historical detail-line amounts may have been backfilled from quantity and unit price.",
                Items = items
            };

            var json = System.Text.Json.JsonSerializer.Serialize(reportData, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
            return System.Text.Encoding.UTF8.GetBytes(json);
        }

        public async Task<byte[]> GenerateSalesSummaryByCustomerAsync(DateTime fromDate, DateTime toDate, CancellationToken cancellationToken = default)
        {
            await EnsureCanViewSalesHistoryAsync(cancellationToken).ConfigureAwait(false);

            var (fromDateUtc, toDateUtc, toDateExclusiveUtc) = NormalizeUtcCalendarDateRange(fromDate, toDate);
            await _auditService.LogAsync(
                nameof(SalesReportService),
                0,
                "GenerateSalesSummaryByCustomerReport",
                null,
                null,
                1,
                "System",
                $"Generated sales summary by customer from {fromDateUtc:yyyy-MM-dd} to {toDateUtc:yyyy-MM-dd} UTC",
                cancellationToken).ConfigureAwait(false);

            var sales = await _saleRepo
                .GetBySaleDateRangeAsync(fromDateUtc, toDateExclusiveUtc, cancellationToken)
                .ConfigureAwait(false);
            var postedSales = sales
                .Where(sale => DailySalesSummaryCalculator.IsPostedSaleStatus(sale.Status))
                .ToList();
            var returnAmountsBySaleId = new Dictionary<int, decimal>();
            var completedReturns = new List<SalesReturn>();
            if (postedSales.Count > 0)
            {
                var postedSaleIds = postedSales.Select(sale => sale.Id).ToHashSet();
                var returns = await _salesReturnRepo
                    .GetCompletedBySaleDateRangeAsync(fromDateUtc, toDateExclusiveUtc, cancellationToken)
                    .ConfigureAwait(false);
                completedReturns = returns
                    .Where(salesReturn => postedSaleIds.Contains(salesReturn.SaleId)
                        && !salesReturn.IsDeleted
                        && string.Equals(salesReturn.Status, "Completed", StringComparison.OrdinalIgnoreCase))
                    .ToList();
                returnAmountsBySaleId = completedReturns
                    .GroupBy(salesReturn => salesReturn.SaleId)
                    .ToDictionary(group => group.Key, group => group.Sum(salesReturn => salesReturn.TotalAmount));
            }

            var items = postedSales
                .GroupBy(sale => sale.CustomerId)
                .Select(group =>
                {
                    var grossSalesAmount = group.Sum(sale => sale.TotalAmount);
                    var returnAmount = group.Sum(sale => returnAmountsBySaleId.GetValueOrDefault(sale.Id));
                    return new
                    {
                        CustomerId = group.Key,
                        CustomerName = group.Select(sale => sale.CustomerName)
                            .FirstOrDefault(name => !string.IsNullOrWhiteSpace(name))
                            ?? (group.Key.HasValue
                                ? $"Customer {group.Key.Value}"
                                : "Unassigned / walk-in (no customer captured)"),
                        IsUnassigned = !group.Key.HasValue,
                        NumberOfSales = group.Count(),
                        GrossSalesAmount = grossSalesAmount,
                        ReturnAmount = returnAmount,
                        NetSalesAmount = grossSalesAmount - returnAmount
                    };
                })
                .OrderByDescending(item => item.GrossSalesAmount)
                .ThenBy(item => item.CustomerName, StringComparer.OrdinalIgnoreCase)
                .ToList();

            var reportData = new
            {
                ReportTitle = "Sales Summary by Customer Report",
                FromDate = fromDateUtc,
                ToDate = toDateUtc,
                SalesDateFilter = "SaleDate",
                DateRangeTimeZone = "UTC",
                DateRangeEndInclusive = true,
                TotalCustomers = items.Count(item => item.CustomerId.HasValue),
                TotalSales = postedSales.Count,
                SalesCountBasis = "TotalSales and per-customer NumberOfSales include only posted sales: Completed, PartiallyReturned, and Returned.",
                TotalGrossSalesAmount = postedSales.Sum(sale => sale.TotalAmount),
                TotalReturnAmount = completedReturns.Sum(salesReturn => salesReturn.TotalAmount),
                TotalNetSalesAmount = items.Sum(item => item.NetSalesAmount),
                SalesAmountBasis = "Gross Sales.TotalAmount for posted sales; returns not deducted from this gross measure.",
                ReturnAmountBasis = "Completed, non-deleted SalesReturns.TotalAmount linked to posted sales in the selected SaleDate cohort, regardless of ReturnDate; this is a ledger value, not proof of an external cash refund.",
                NetSalesAmountBasis = "GrossSalesAmount minus ReturnAmount for the selected SaleDate cohort using completed return ledger entries recorded by report generation; this is not a historical snapshot or cash collected/refunded.",
                ReturnDateFilter = "Returns are linked to the selected SaleDate cohort and are not filtered by ReturnDate.",
                CustomerNameBasis = "Current customer name; names are not captured as sale-time snapshots.",
                Items = items
            };

            var json = System.Text.Json.JsonSerializer.Serialize(reportData, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
            return System.Text.Encoding.UTF8.GetBytes(json);
        }

        public Task<byte[]> GenerateSalesSummaryBySupplierAsync(int? supplierId, DateTime fromDate, DateTime toDate, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromException<byte[]>(new NotSupportedException(
                "Sales summary by supplier cannot be generated: products and sales lines have no reliable supplier attribution. Purchase history records suppliers per purchase, but does not identify which supplier supplied the stock that was sold."));
        }

        public async Task<byte[]> GenerateSalesReturnReportAsync(int returnId, CancellationToken cancellationToken = default)
        {
            var salesReturn = await _salesReturnRepo.GetByIdAsync(returnId, cancellationToken).ConfigureAwait(false);
            if (salesReturn == null)
            {
                throw new KeyNotFoundException($"Sales return {returnId} not found");
            }

            await _auditService.LogAsync(nameof(SalesReportService), returnId, "GenerateSalesReturnReport", null, null, 1, "System", $"Generated sales return report for return {returnId}", cancellationToken).ConfigureAwait(false);

            var reportData = new
            {
                ReportTitle = "Sales Return Report",
                ReturnNo = salesReturn.ReturnNo,
                ReturnDate = salesReturn.ReturnDate,
                SaleId = salesReturn.SaleId,
                CustomerId = salesReturn.CustomerId,
                TotalAmount = salesReturn.TotalAmount,
                Status = salesReturn.Status
            };

            var json = System.Text.Json.JsonSerializer.Serialize(reportData, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
            return System.Text.Encoding.UTF8.GetBytes(json);
        }

        public async Task<byte[]> GenerateSalesReturnSummaryAsync(DateTime fromDate, DateTime toDate, CancellationToken cancellationToken = default)
        {
            await EnsureCanViewSalesHistoryAsync(cancellationToken).ConfigureAwait(false);
            await _auditService.LogAsync(nameof(SalesReportService), 0, "GenerateSalesReturnSummaryReport", null, null, 1, "System", $"Generated sales return summary report from {fromDate:yyyy-MM-dd} to {toDate:yyyy-MM-dd}", cancellationToken).ConfigureAwait(false);

            var salesReturns = await _salesReturnRepo.GetByDateRangeAsync(fromDate, toDate, cancellationToken).ConfigureAwait(false);
            var postedSalesReturns = salesReturns
                .Where(salesReturn => !salesReturn.IsDeleted
                    && string.Equals(salesReturn.Status, "Completed", StringComparison.OrdinalIgnoreCase))
                .ToList();

            var reportData = new
            {
                ReportTitle = "Sales Return Summary Report",
                FromDate = fromDate,
                ToDate = toDate,
                TotalReturns = postedSalesReturns.Count,
                TotalRefunded = postedSalesReturns.Sum(salesReturn => salesReturn.TotalAmount),
                Items = postedSalesReturns.Select(salesReturn => new
                {
                    ReturnNo = salesReturn.ReturnNo,
                    ReturnDate = salesReturn.ReturnDate,
                    SaleId = salesReturn.SaleId,
                    CustomerId = salesReturn.CustomerId,
                    TotalAmount = salesReturn.TotalAmount,
                    Status = salesReturn.Status
                }).ToList()
            };

            var json = System.Text.Json.JsonSerializer.Serialize(reportData, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
            return System.Text.Encoding.UTF8.GetBytes(json);
        }

        public async Task<byte[]> GenerateCustomerOutstandingReportAsync(int customerId, DateTime asOfDate, CancellationToken cancellationToken = default)
        {
            await _auditService.LogAsync(nameof(SalesReportService), customerId, "GenerateCustomerOutstandingReport", null, null, 1, "System", $"Generated customer outstanding report for customer {customerId}; requested report date {asOfDate:yyyy-MM-dd}. Balance reflects current ledger values and is not a historical snapshot.", cancellationToken).ConfigureAwait(false);

            var outstandingEntries = await _customerOutstandingRepo
                .GetByCustomerIdAsync(customerId, cancellationToken)
                .ConfigureAwait(false);

            var reportData = new
            {
                ReportTitle = "Customer Outstanding Report",
                CustomerId = customerId,
                AsOfDate = asOfDate,
                RequestedReportDate = asOfDate,
                RequestedReportDateMeaning,
                BalanceBasis = CurrentOutstandingBalanceBasis,
                OutstandingBalance = outstandingEntries.Sum(outstanding => outstanding.Balance),
                TotalDebit = outstandingEntries.Sum(outstanding => outstanding.DebitAmount),
                TotalCredit = outstandingEntries.Sum(outstanding => outstanding.CreditAmount),
                Description = outstandingEntries.Count == 0
                    ? null
                    : string.Join(" | ", outstandingEntries
                        .Select(outstanding => outstanding.Description)
                        .Where(description => !string.IsNullOrWhiteSpace(description))
                        .Distinct(StringComparer.Ordinal)),
                Items = outstandingEntries.Select(outstanding => new
                {
                    SaleId = outstanding.SaleId,
                    TransactionDate = outstanding.TransactionDate,
                    DebitAmount = outstanding.DebitAmount,
                    CreditAmount = outstanding.CreditAmount,
                    Balance = outstanding.Balance,
                    Description = outstanding.Description,
                    Status = outstanding.Status
                }).ToList()
            };

            var json = System.Text.Json.JsonSerializer.Serialize(reportData, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
            return System.Text.Encoding.UTF8.GetBytes(json);
        }

        public async Task<byte[]> GenerateSupplierOutstandingReportAsync(int supplierId, DateTime asOfDate, CancellationToken cancellationToken = default)
        {
            await _auditService.LogAsync(nameof(SalesReportService), supplierId, "GenerateSupplierOutstandingReport", null, null, 1, "System", $"Generated supplier outstanding report for supplier {supplierId}; requested report date {asOfDate:yyyy-MM-dd}. Balance reflects current ledger values and is not a historical snapshot.", cancellationToken).ConfigureAwait(false);

            var outstandingEntries = await _supplierOutstandingRepo
                .GetBySupplierIdAsync(supplierId, cancellationToken)
                .ConfigureAwait(false);

            var reportData = new
            {
                ReportTitle = "Supplier Outstanding Report",
                SupplierId = supplierId,
                AsOfDate = asOfDate,
                RequestedReportDate = asOfDate,
                RequestedReportDateMeaning,
                BalanceBasis = CurrentOutstandingBalanceBasis,
                OutstandingBalance = outstandingEntries.Sum(outstanding => outstanding.Balance),
                TotalDebit = outstandingEntries.Sum(outstanding => outstanding.DebitAmount),
                TotalCredit = outstandingEntries.Sum(outstanding => outstanding.CreditAmount),
                Description = outstandingEntries.Count == 0
                    ? null
                    : string.Join(" | ", outstandingEntries
                        .Select(outstanding => outstanding.Description)
                        .Where(description => !string.IsNullOrWhiteSpace(description))
                        .Distinct(StringComparer.Ordinal)),
                Items = outstandingEntries.Select(outstanding => new
                {
                    PurchaseId = outstanding.PurchaseId,
                    TransactionDate = outstanding.TransactionDate,
                    DebitAmount = outstanding.DebitAmount,
                    CreditAmount = outstanding.CreditAmount,
                    Balance = outstanding.Balance,
                    Description = outstanding.Description,
                    Status = outstanding.Status
                }).ToList()
            };

            var json = System.Text.Json.JsonSerializer.Serialize(reportData, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
            return System.Text.Encoding.UTF8.GetBytes(json);
        }
    }
}
