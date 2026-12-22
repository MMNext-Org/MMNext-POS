using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Application.Services
{
    /// <summary>
    /// Real report tools behind the Burmese assistant. Each tool wraps the
    /// existing sales/product/outstanding services plus the rule-based
    /// forecast, sale-plan and segmentation services, and returns rows of
    /// already-computed figures. The assistant (and any IAiProvider) only
    /// rephrases these rows — no figure is ever invented here or downstream.
    /// All reads go through tenant-filtered services, so answers are scoped
    /// to the signed-in tenant automatically.
    /// </summary>
    internal static class AssistantToolData
    {
        public static string Money(decimal value)
            => value.ToString("#,##0", CultureInfo.InvariantCulture);

        public static string Num(decimal value)
            => value.ToString("#,##0.##", CultureInfo.InvariantCulture);

        public static KeyValuePair<string, string> Fig(string key, string value)
            => new(key, value);

        /// <summary>Completed sales in the window with their detail lines.</summary>
        public static async Task<List<(Sale Sale, IReadOnlyList<SaleDetail> Details)>>
            LoadSalesWithDetailsAsync(
                ISalesService sales, DateTime from, DateTime to,
                CancellationToken cancellationToken)
        {
            var window = await sales.GetAllAsync(
                from.Date, to.Date.AddDays(1).AddTicks(-1),
                status: "Completed", cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            var result = new List<(Sale, IReadOnlyList<SaleDetail>)>(window.Count);
            foreach (var sale in window)
            {
                var details = await sales.GetSaleDetailsAsync(sale.Id, cancellationToken)
                    .ConfigureAwait(false);
                result.Add((sale, details.Where(d => !d.IsDeleted).ToList()));
            }
            return result;
        }

        /// <summary>Per-product daily sold quantities over the forecast window.</summary>
        public static Dictionary<int, List<DailySale>> DailySalesByProduct(
            IEnumerable<(Sale Sale, IReadOnlyList<SaleDetail> Details)> sales)
        {
            var byProduct = new Dictionary<int, Dictionary<DateTime, int>>();
            foreach (var (sale, details) in sales)
            {
                foreach (var detail in details)
                {
                    if (!byProduct.TryGetValue(detail.ProductId, out var byDay))
                        byProduct[detail.ProductId] = byDay = new Dictionary<DateTime, int>();
                    var day = sale.SaleDate.Date;
                    byDay[day] = byDay.TryGetValue(day, out var qty) ? qty + detail.Quantity : detail.Quantity;
                }
            }
            return byProduct.ToDictionary(
                kv => kv.Key,
                kv => kv.Value.Select(d => new DailySale(d.Key, d.Value)).ToList());
        }

        public static async Task<List<ForecastInput>> ForecastInputsAsync(
            ISalesService sales, IProductService products, DateTime asOf,
            CancellationToken cancellationToken)
        {
            var history = await LoadSalesWithDetailsAsync(
                sales, asOf.AddDays(-(DemandForecastService.WindowDays - 1)), asOf,
                cancellationToken).ConfigureAwait(false);
            var daily = DailySalesByProduct(history);
            var all = await products.GetAllAsync(cancellationToken).ConfigureAwait(false);
            return all.Where(p => p.IsActive).Select(p => new ForecastInput(
                p.Id, p.Name, p.StockQuantity, p.ReorderPoint,
                daily.TryGetValue(p.Id, out var days) ? days : new List<DailySale>()))
                .ToList();
        }
    }

    public sealed class TopProductsAssistantTool : IAssistantReportTool
    {
        private readonly ISalesService _sales;
        private readonly IProductService _products;

        public TopProductsAssistantTool(ISalesService sales, IProductService products)
        {
            _sales = sales ?? throw new ArgumentNullException(nameof(sales));
            _products = products ?? throw new ArgumentNullException(nameof(products));
        }

        public string Name => "top_products";

        public async Task<IReadOnlyList<AssistantResultRow>> RunAsync(
            AssistantQuery query, CancellationToken cancellationToken = default)
        {
            var sales = await AssistantToolData.LoadSalesWithDetailsAsync(
                _sales, query.FromDate, query.ToDate, cancellationToken).ConfigureAwait(false);
            var names = (await _products.GetAllAsync(cancellationToken).ConfigureAwait(false))
                .ToDictionary(p => p.Id, p => p.Name);

            return sales.SelectMany(s => s.Details)
                .GroupBy(d => d.ProductId)
                .Select(g => new
                {
                    Name = names.TryGetValue(g.Key, out var n) ? n : $"Product #{g.Key}",
                    Qty = g.Sum(d => d.Quantity),
                    Revenue = g.Sum(d => d.LineTotal)
                })
                .OrderByDescending(x => x.Qty)
                .Take(Math.Max(1, query.Limit))
                .Select(x => new AssistantResultRow(x.Name, new[]
                {
                    AssistantToolData.Fig("အရေအတွက်", x.Qty.ToString(CultureInfo.InvariantCulture)),
                    AssistantToolData.Fig("ရောင်းရငွေ", AssistantToolData.Money(x.Revenue))
                }))
                .ToList();
        }
    }

    public sealed class SalesSummaryAssistantTool : IAssistantReportTool
    {
        private readonly ISalesService _sales;

        public SalesSummaryAssistantTool(ISalesService sales)
            => _sales = sales ?? throw new ArgumentNullException(nameof(sales));

        public string Name => "sales_summary";

        public async Task<IReadOnlyList<AssistantResultRow>> RunAsync(
            AssistantQuery query, CancellationToken cancellationToken = default)
        {
            var sales = await _sales.GetAllAsync(
                query.FromDate.Date, query.ToDate.Date.AddDays(1).AddTicks(-1),
                status: "Completed", cancellationToken: cancellationToken).ConfigureAwait(false);
            if (sales.Count == 0)
                return Array.Empty<AssistantResultRow>();

            var net = sales.Sum(s => s.NetAmount);
            return new[]
            {
                new AssistantResultRow("အရောင်း အကျဉ်းချုပ်", new[]
                {
                    AssistantToolData.Fig("ဘောင်ချာ အရေအတွက်",
                        sales.Count.ToString(CultureInfo.InvariantCulture)),
                    AssistantToolData.Fig("စုစုပေါင်း ရောင်းရငွေ", AssistantToolData.Money(net)),
                    AssistantToolData.Fig("လျှော့ဈေး စုစုပေါင်း",
                        AssistantToolData.Money(sales.Sum(s => s.DiscountAmount))),
                    AssistantToolData.Fig("အခွန် စုစုပေါင်း",
                        AssistantToolData.Money(sales.Sum(s => s.TaxAmount))),
                    AssistantToolData.Fig("ပျမ်းမျှ ဘောင်ချာတန်ဖိုး",
                        AssistantToolData.Money(net / sales.Count))
                })
            };
        }
    }

    public sealed class LowStockAssistantTool : IAssistantReportTool
    {
        private readonly ISalesService _sales;
        private readonly IProductService _products;
        private readonly IDemandForecastService _forecast;

        public LowStockAssistantTool(
            ISalesService sales, IProductService products, IDemandForecastService forecast)
        {
            _sales = sales ?? throw new ArgumentNullException(nameof(sales));
            _products = products ?? throw new ArgumentNullException(nameof(products));
            _forecast = forecast ?? throw new ArgumentNullException(nameof(forecast));
        }

        public string Name => "low_stock";

        public async Task<IReadOnlyList<AssistantResultRow>> RunAsync(
            AssistantQuery query, CancellationToken cancellationToken = default)
        {
            var inputs = await AssistantToolData.ForecastInputsAsync(
                _sales, _products, query.ToDate, cancellationToken).ConfigureAwait(false);
            var stock = inputs.ToDictionary(i => i.ProductId, i => i.StockQuantity);

            return _forecast.ForecastAll(inputs, query.ToDate)
                .Where(f => f.NeedsReorder)
                .OrderBy(f => f.DaysUntilStockout ?? int.MaxValue)
                .Take(Math.Max(1, query.Limit))
                .Select(f => new AssistantResultRow(f.ProductName, new[]
                {
                    AssistantToolData.Fig("လက်ကျန်",
                        stock[f.ProductId].ToString(CultureInfo.InvariantCulture)),
                    AssistantToolData.Fig("တစ်ရက် ပျမ်းမျှ အရောင်း",
                        AssistantToolData.Num(f.ForecastDailySales)),
                    AssistantToolData.Fig("ကုန်မယ့် ရက်",
                        f.DaysUntilStockout?.ToString(CultureInfo.InvariantCulture) ?? "-"),
                    AssistantToolData.Fig("ထပ်မှာသင့်တဲ့ အရေအတွက်",
                        f.SuggestedReorderQuantity.ToString(CultureInfo.InvariantCulture))
                }))
                .ToList();
        }
    }

    public sealed class SlowMovingAssistantTool : IAssistantReportTool
    {
        private readonly ISalesService _sales;
        private readonly IProductService _products;
        private readonly ISalePlanService _salePlan;

        public SlowMovingAssistantTool(
            ISalesService sales, IProductService products, ISalePlanService salePlan)
        {
            _sales = sales ?? throw new ArgumentNullException(nameof(sales));
            _products = products ?? throw new ArgumentNullException(nameof(products));
            _salePlan = salePlan ?? throw new ArgumentNullException(nameof(salePlan));
        }

        public string Name => "slow_moving";

        public async Task<IReadOnlyList<AssistantResultRow>> RunAsync(
            AssistantQuery query, CancellationToken cancellationToken = default)
        {
            var history = await AssistantToolData.LoadSalesWithDetailsAsync(
                _sales, query.ToDate.AddDays(-(DemandForecastService.WindowDays - 1)),
                query.ToDate, cancellationToken).ConfigureAwait(false);
            var daily = AssistantToolData.DailySalesByProduct(history);
            var products = await _products.GetAllAsync(cancellationToken).ConfigureAwait(false);

            // Product has no category/cost columns yet: bundle pairing falls
            // back to the overall best seller and the margin cap is skipped.
            var inputs = products.Where(p => p.IsActive).Select(p => new SalePlanInput(
                p.Id, p.Name, null, p.StockQuantity, p.Price, null,
                daily.TryGetValue(p.Id, out var days) ? days : new List<DailySale>()));

            return _salePlan.BuildPlan(inputs, query.ToDate)
                .Take(Math.Max(1, query.Limit))
                .Select(s => new AssistantResultRow(s.ProductName, new[]
                {
                    AssistantToolData.Fig("အကြံပြုချက်", s.Action.ToString()),
                    AssistantToolData.Fig("လျှော့ဈေး %", AssistantToolData.Num(s.SuggestedDiscountPercent)),
                    AssistantToolData.Fig("Promo ဈေး", AssistantToolData.Money(s.PromoPrice)),
                    AssistantToolData.Fig("Bundle တွဲရန်", s.BundleWithProductName ?? "-"),
                    AssistantToolData.Fig("အောင်းနေတဲ့ ငွေ", AssistantToolData.Money(s.TiedUpCapital))
                }))
                .ToList();
        }
    }

    public sealed class OutstandingAssistantTool : IAssistantReportTool
    {
        private readonly IOutstandingService _outstanding;
        private readonly ICustomerService _customers;

        public OutstandingAssistantTool(IOutstandingService outstanding, ICustomerService customers)
        {
            _outstanding = outstanding ?? throw new ArgumentNullException(nameof(outstanding));
            _customers = customers ?? throw new ArgumentNullException(nameof(customers));
        }

        public string Name => "outstanding";

        public async Task<IReadOnlyList<AssistantResultRow>> RunAsync(
            AssistantQuery query, CancellationToken cancellationToken = default)
        {
            var ageing = await _outstanding.GetCustomerAgeingAsync(query.ToDate, cancellationToken)
                .ConfigureAwait(false);
            var names = (await _customers.GetAllAsync(cancellationToken).ConfigureAwait(false))
                .ToDictionary(c => c.Id, c => c.Name);

            return ageing.Where(a => a.TotalBalance > 0)
                .OrderByDescending(a => a.TotalBalance)
                .Take(Math.Max(1, query.Limit))
                .Select(a => new AssistantResultRow(
                    names.TryGetValue(a.CustomerId, out var n) ? n : $"Customer #{a.CustomerId}",
                    new[]
                    {
                        AssistantToolData.Fig("စုစုပေါင်း ရရန်ရှိ", AssistantToolData.Money(a.TotalBalance)),
                        AssistantToolData.Fig("0-30 ရက်", AssistantToolData.Money(a.CurrentBalance)),
                        AssistantToolData.Fig("31-60 ရက်", AssistantToolData.Money(a.Days31To60)),
                        AssistantToolData.Fig("61-90 ရက်", AssistantToolData.Money(a.Days61To90)),
                        AssistantToolData.Fig("90 ရက်အထက်", AssistantToolData.Money(a.Days90Plus))
                    }))
                .ToList();
        }
    }

    public sealed class CustomerSegmentsAssistantTool : IAssistantReportTool
    {
        private readonly ISalesService _sales;
        private readonly ICustomerService _customers;
        private readonly ICustomerSegmentationService _segmentation;

        public CustomerSegmentsAssistantTool(
            ISalesService sales, ICustomerService customers,
            ICustomerSegmentationService segmentation)
        {
            _sales = sales ?? throw new ArgumentNullException(nameof(sales));
            _customers = customers ?? throw new ArgumentNullException(nameof(customers));
            _segmentation = segmentation ?? throw new ArgumentNullException(nameof(segmentation));
        }

        public string Name => "customer_segments";

        public async Task<IReadOnlyList<AssistantResultRow>> RunAsync(
            AssistantQuery query, CancellationToken cancellationToken = default)
        {
            // Segmentation needs purchase history beyond the query month:
            // use the trailing year of completed sales.
            var sales = await _sales.GetAllAsync(
                query.ToDate.AddYears(-1), query.ToDate.Date.AddDays(1).AddTicks(-1),
                status: "Completed", cancellationToken: cancellationToken).ConfigureAwait(false);
            var purchases = sales.GroupBy(s => s.CustomerId).ToDictionary(
                g => g.Key,
                g => (IReadOnlyList<CustomerPurchase>)g
                    .Select(s => new CustomerPurchase(s.SaleDate, s.NetAmount)).ToList());
            var customers = await _customers.GetAllAsync(cancellationToken).ConfigureAwait(false);

            var inputs = customers.Where(c => c.IsActive).Select(c => new CustomerSegmentInput(
                c.Id, c.Name,
                purchases.TryGetValue(c.Id, out var list) ? list : Array.Empty<CustomerPurchase>()));
            var results = _segmentation.Segment(inputs, query.ToDate);

            var rows = results.GroupBy(r => r.Segment)
                .OrderBy(g => g.Key)
                .Select(g => new AssistantResultRow(g.Key.ToString(), new[]
                {
                    AssistantToolData.Fig("ဖောက်သည် အရေအတွက်",
                        g.Count().ToString(CultureInfo.InvariantCulture)),
                    AssistantToolData.Fig("စုစုပေါင်း သုံးစွဲငွေ",
                        AssistantToolData.Money(g.Sum(r => r.TotalSpend)))
                }))
                .ToList();

            // Name the top VIPs so the answer is actionable, figures verbatim.
            foreach (var vip in results.Where(r => r.Segment == CustomerSegment.Vip)
                         .OrderByDescending(r => r.TotalSpend)
                         .Take(Math.Max(1, query.Limit)))
            {
                rows.Add(new AssistantResultRow($"VIP: {vip.CustomerName}", new[]
                {
                    AssistantToolData.Fig("ဝယ်ယူမှု အကြိမ်",
                        vip.PurchaseCount.ToString(CultureInfo.InvariantCulture)),
                    AssistantToolData.Fig("စုစုပေါင်း သုံးစွဲငွေ",
                        AssistantToolData.Money(vip.TotalSpend))
                }));
            }
            return rows;
        }
    }
}
