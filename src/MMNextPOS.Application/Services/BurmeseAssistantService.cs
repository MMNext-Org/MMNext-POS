using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace MMNextPOS.Application.Services
{
    /// <summary>
    /// A single report query the assistant may run. Implementations wrap the
    /// existing report/forecast/sale-plan services. The assistant NEVER
    /// computes or invents numbers itself: every figure in an answer comes
    /// from a tool result row, and an LLM (when configured via IAiProvider)
    /// only rephrases those rows in Burmese.
    /// </summary>
    public interface IAssistantReportTool
    {
        /// <summary>Stable tool name, e.g. "top_products".</summary>
        string Name { get; }

        /// <summary>Run the query and return already-computed rows.</summary>
        Task<IReadOnlyList<AssistantResultRow>> RunAsync(
            AssistantQuery query, CancellationToken cancellationToken = default);
    }

    public sealed record AssistantQuery(
        AssistantIntent Intent,
        DateTime FromDate,
        DateTime ToDate,
        int Limit = 10);

    /// <summary>One computed row: a label plus its figures, verbatim.</summary>
    public sealed record AssistantResultRow(
        string Label,
        IReadOnlyList<KeyValuePair<string, string>> Figures);

    public enum AssistantIntent
    {
        Unknown,
        TopProducts,
        SalesSummary,
        LowStock,
        SlowMoving,
        Outstanding,
        CustomerSegments
    }

    public sealed record AssistantAnswer(
        AssistantIntent Intent,
        string? ToolName,
        IReadOnlyList<AssistantResultRow> Rows,
        string BurmeseText,
        bool UsedAiExplanation);

    public interface IBurmeseAssistantService
    {
        AssistantIntent DetectIntent(string question);
        Task<AssistantAnswer> AskAsync(
            string question, DateTime? asOf = null,
            CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// Burmese AI assistant foundation. Rule-based intent router over
    /// Burmese/English keywords (offline, deterministic); the matched
    /// report tool supplies every number. Without an IAiProvider the
    /// answer is a Burmese template filled with tool rows; with one, the
    /// provider may rephrase — the prompt pins it to the supplied rows and
    /// forbids new figures, and the template answer is kept as fallback
    /// if the provider is unavailable or errors.
    /// </summary>
    public sealed class BurmeseAssistantService : IBurmeseAssistantService
    {
        private static readonly (AssistantIntent Intent, string Tool, string[] Keywords)[] Routes =
        {
            (AssistantIntent.TopProducts, "top_products",
                new[] { "အရောင်းရဆုံး", "အရောင်းအကောင်းဆုံး", "ရောင်းရဆုံး", "top product", "best seller", "bestseller" }),
            (AssistantIntent.SalesSummary, "sales_summary",
                new[] { "အရောင်း", "ရောင်းအား", "ဝင်ငွေ", "sales", "revenue" }),
            (AssistantIntent.LowStock, "low_stock",
                new[] { "stock ကုန်", "ကုန်တော့မယ့်", "ကုန်ခါနီး", "လက်ကျန်နည်း", "low stock", "reorder", "ထပ်မှာ" }),
            (AssistantIntent.SlowMoving, "slow_moving",
                new[] { "မရောင်းရ", "အောင်းနေ", "slow", "promo", "ပရိုမို", "လျှော့ဈေး" }),
            (AssistantIntent.Outstanding, "outstanding",
                new[] { "အကြွေး", "ရရန်ရှိ", "outstanding", "receivable" }),
            (AssistantIntent.CustomerSegments, "customer_segments",
                new[] { "ဖောက်သည်", "customer", "vip", "loyalty" }),
        };

        private readonly IReadOnlyDictionary<string, IAssistantReportTool> _tools;
        private readonly IAiProvider _ai;

        public BurmeseAssistantService(
            IEnumerable<IAssistantReportTool> tools, IAiProvider ai)
        {
            ArgumentNullException.ThrowIfNull(tools);
            _tools = tools.ToDictionary(t => t.Name, StringComparer.OrdinalIgnoreCase);
            _ai = ai ?? throw new ArgumentNullException(nameof(ai));
        }

        public AssistantIntent DetectIntent(string question)
        {
            if (string.IsNullOrWhiteSpace(question))
                return AssistantIntent.Unknown;
            var q = question.Trim().ToLowerInvariant();
            foreach (var (intent, _, keywords) in Routes)
            {
                if (keywords.Any(k => q.Contains(k.ToLowerInvariant())))
                    return intent;
            }
            return AssistantIntent.Unknown;
        }

        public async Task<AssistantAnswer> AskAsync(
            string question, DateTime? asOf = null,
            CancellationToken cancellationToken = default)
        {
            var today = (asOf ?? DateTime.Today).Date;
            var intent = DetectIntent(question);
            if (intent == AssistantIntent.Unknown)
            {
                return new AssistantAnswer(intent, null,
                    Array.Empty<AssistantResultRow>(),
                    "နားမလည်သေးပါဘူး။ ဥပမာ \"ဒီလ အရောင်းရဆုံး ပစ္စည်း ဘာလဲ\"၊ " +
                    "\"stock ကုန်တော့မယ့် ပစ္စည်း ရှိလား\"၊ \"အကြွေး ဘယ်လောက် ရရန်ရှိလဲ\" လို့ မေးကြည့်ပါ။",
                    false);
            }

            var toolName = Routes.First(r => r.Intent == intent).Tool;
            if (!_tools.TryGetValue(toolName, out var tool))
            {
                return new AssistantAnswer(intent, toolName,
                    Array.Empty<AssistantResultRow>(),
                    "ဒီမေးခွန်းအတွက် report tool မချိတ်ရသေးပါဘူး။",
                    false);
            }

            // Default window: this calendar month up to today.
            var query = new AssistantQuery(
                intent, new DateTime(today.Year, today.Month, 1), today);
            var rows = await tool.RunAsync(query, cancellationToken).ConfigureAwait(false);

            var template = BuildTemplateAnswer(intent, rows);
            if (!_ai.IsAvailable || rows.Count == 0)
                return new AssistantAnswer(intent, toolName, rows, template, false);

            try
            {
                var explained = await _ai.ExplainAsync(
                    BuildExplainPrompt(question, rows), cancellationToken)
                    .ConfigureAwait(false);
                if (!string.IsNullOrWhiteSpace(explained))
                    return new AssistantAnswer(intent, toolName, rows, explained.Trim(), true);
            }
            catch (OperationCanceledException) { throw; }
            catch
            {
                // AI is optional: fall back to the template answer.
            }
            return new AssistantAnswer(intent, toolName, rows, template, false);
        }

        private static string BuildTemplateAnswer(
            AssistantIntent intent, IReadOnlyList<AssistantResultRow> rows)
        {
            if (rows.Count == 0)
                return "ဒီကာလအတွက် data မရှိသေးပါဘူး။";

            var heading = intent switch
            {
                AssistantIntent.TopProducts => "အရောင်းရဆုံး ပစ္စည်းတွေက:",
                AssistantIntent.SalesSummary => "အရောင်း အကျဉ်းချုပ်က:",
                AssistantIntent.LowStock => "Stock ကုန်တော့မယ့် ပစ္စည်းတွေက:",
                AssistantIntent.SlowMoving => "မရောင်းရဘဲ အောင်းနေတဲ့ ပစ္စည်းတွေက:",
                AssistantIntent.Outstanding => "ရရန်ရှိတဲ့ အကြွေးတွေက:",
                AssistantIntent.CustomerSegments => "ဖောက်သည် အုပ်စုတွေက:",
                _ => "ရလဒ်က:"
            };

            var sb = new StringBuilder(heading);
            foreach (var row in rows)
            {
                sb.Append('\n').Append("- ").Append(row.Label);
                foreach (var (key, value) in row.Figures)
                    sb.Append(" | ").Append(key).Append(": ").Append(value);
            }
            return sb.ToString();
        }

        private static string BuildExplainPrompt(
            string question, IReadOnlyList<AssistantResultRow> rows)
        {
            var sb = new StringBuilder();
            sb.AppendLine("You are the MMNext POS assistant. Answer in Burmese.");
            sb.AppendLine("Use ONLY the figures below. Do not invent, estimate, or add any number that is not listed.");
            sb.AppendLine(CultureInfo.InvariantCulture, $"Question: {question}");
            sb.AppendLine("Data:");
            foreach (var row in rows)
            {
                sb.Append("- ").Append(row.Label);
                foreach (var (key, value) in row.Figures)
                    sb.Append(" | ").Append(key).Append(": ").Append(value);
                sb.AppendLine();
            }
            return sb.ToString();
        }
    }
}
