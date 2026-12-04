using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Application.Services
{
    public interface ISalesReportService
    {
        // Sales Invoice Report
        Task<byte[]> GenerateSalesInvoiceReportAsync(int saleId, CancellationToken cancellationToken = default);
        Task<byte[]> GenerateSalesInvoiceReportByNoAsync(string invoiceNo, CancellationToken cancellationToken = default);

        // Sales History Report
        /// <summary>Lists up to 50 sales on inclusive UTC calendar dates; date inputs are calendar dates whose date components are interpreted as UTC.</summary>
        Task<byte[]> GenerateSalesHistoryReportAsync(int? customerId, DateTime fromDate, DateTime toDate, CancellationToken cancellationToken = default);
        /// <summary>Lists up to 50 sales on inclusive UTC calendar dates, optionally filtered by status and location.</summary>
        Task<byte[]> GenerateSalesHistoryReportAsync(int? customerId, DateTime fromDate, DateTime toDate, string? status, int? locationId, CancellationToken cancellationToken = default);
        /// <summary>Lists sales on inclusive UTC calendar dates; all statuses remain visible. Requires the SALE_HISTORY view grant.</summary>
        Task<byte[]> GenerateSalesByDateRangeAsync(DateTime fromDate, DateTime toDate, CancellationToken cancellationToken = default);

        // Sales Summary Reports
        Task<byte[]> GenerateSalesSummaryByProductAsync(DateTime fromDate, DateTime toDate, CancellationToken cancellationToken = default);
        /// <summary>Summarizes posted sales by recorded customer ID for inclusive UTC calendar dates.</summary>
        Task<byte[]> GenerateSalesSummaryByCustomerAsync(DateTime fromDate, DateTime toDate, CancellationToken cancellationToken = default);
        Task<byte[]> GenerateSalesSummaryBySupplierAsync(int? supplierId, DateTime fromDate, DateTime toDate, CancellationToken cancellationToken = default);

        // Sales Return Reports
        Task<byte[]> GenerateSalesReturnReportAsync(int returnId, CancellationToken cancellationToken = default);
        Task<byte[]> GenerateSalesReturnSummaryAsync(DateTime fromDate, DateTime toDate, CancellationToken cancellationToken = default);

        // Outstanding Reports
        Task<byte[]> GenerateCustomerOutstandingReportAsync(int customerId, DateTime asOfDate, CancellationToken cancellationToken = default);
        Task<byte[]> GenerateSupplierOutstandingReportAsync(int supplierId, DateTime asOfDate, CancellationToken cancellationToken = default);
    }
}
