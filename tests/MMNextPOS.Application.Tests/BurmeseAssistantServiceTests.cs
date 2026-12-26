using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Application.Services;
using Xunit;

namespace MMNextPOS.Application.Tests
{
    public class BurmeseAssistantServiceTests
    {
        private sealed class FakeTool : IAssistantReportTool
        {
            public FakeTool(string name, IReadOnlyList<AssistantResultRow> rows)
            {
                Name = name;
                Rows = rows;
            }

            public string Name { get; }
            public IReadOnlyList<AssistantResultRow> Rows { get; }
            public AssistantQuery? LastQuery { get; private set; }

            public Task<IReadOnlyList<AssistantResultRow>> RunAsync(
                AssistantQuery query, CancellationToken cancellationToken = default)
            {
                LastQuery = query;
                return Task.FromResult(Rows);
            }
        }

        private sealed class FakeAi : IAiProvider
        {
            public bool IsAvailable => true;
            public string? LastPrompt { get; private set; }

            public Task<string?> ExplainAsync(
                string prompt, CancellationToken cancellationToken = default)
            {
                LastPrompt = prompt;
                return Task.FromResult<string?>("AI ရှင်းပြချက်");
            }
        }

        private static AssistantResultRow Row(string label, string key, string value)
            => new(label, new[] { new KeyValuePair<string, string>(key, value) });

        [Theory]
        [InlineData("ဒီလ အရောင်းရဆုံး ပစ္စည်း ဘာလဲ", AssistantIntent.TopProducts)]
        [InlineData("stock ကုန်တော့မယ့် ပစ္စည်း ရှိလား", AssistantIntent.LowStock)]
        [InlineData("အကြွေး ဘယ်လောက် ရရန်ရှိလဲ", AssistantIntent.Outstanding)]
        [InlineData("မရောင်းရတဲ့ ပစ္စည်းတွေ promo လုပ်သင့်လား", AssistantIntent.SlowMoving)]
        [InlineData("VIP ဖောက်သည်တွေ ဘယ်သူလဲ", AssistantIntent.CustomerSegments)]
        [InlineData("ဒီနေ့ အရောင်း ဘယ်လောက်လဲ", AssistantIntent.SalesSummary)]
        [InlineData("နေကောင်းလား", AssistantIntent.Unknown)]
        public void DetectIntent_BurmeseQuestions(string question, AssistantIntent expected)
        {
            var service = new BurmeseAssistantService(
                Array.Empty<IAssistantReportTool>(), new NullAiProvider());

            Assert.Equal(expected, service.DetectIntent(question));
        }

        [Fact]
        public async Task Ask_WithoutAi_TemplateAnswerUsesToolFiguresOnly()
        {
            var tool = new FakeTool("top_products",
                new[] { Row("Widget", "qty", "120"), Row("Gadget", "qty", "80") });
            var service = new BurmeseAssistantService(
                new IAssistantReportTool[] { tool }, new NullAiProvider());

            var answer = await service.AskAsync(
                "အရောင်းရဆုံး ပစ္စည်း ဘာလဲ", new DateTime(2026, 12, 22));

            Assert.Equal(AssistantIntent.TopProducts, answer.Intent);
            Assert.False(answer.UsedAiExplanation);
            Assert.Contains("Widget", answer.BurmeseText);
            Assert.Contains("120", answer.BurmeseText);
            Assert.Equal(new DateTime(2026, 12, 1), tool.LastQuery!.FromDate);
        }

        [Fact]
        public async Task Ask_WithAi_PromptPinsFiguresAndUsesExplanation()
        {
            var tool = new FakeTool("low_stock",
                new[] { Row("Widget", "stock", "3") });
            var ai = new FakeAi();
            var service = new BurmeseAssistantService(
                new IAssistantReportTool[] { tool }, ai);

            var answer = await service.AskAsync("low stock ရှိလား");

            Assert.True(answer.UsedAiExplanation);
            Assert.Contains("Do not invent", ai.LastPrompt);
            Assert.Contains("Widget", ai.LastPrompt);
            Assert.Contains("3", ai.LastPrompt);
        }

        [Fact]
        public async Task Ask_UnknownIntent_GivesBurmeseExamples()
        {
            var service = new BurmeseAssistantService(
                Array.Empty<IAssistantReportTool>(), new NullAiProvider());

            var answer = await service.AskAsync("hello");

            Assert.Equal(AssistantIntent.Unknown, answer.Intent);
            Assert.Contains("ဥပမာ", answer.BurmeseText);
        }

        [Fact]
        public async Task Ask_ToolNotRegistered_SaysSoInBurmese()
        {
            var service = new BurmeseAssistantService(
                Array.Empty<IAssistantReportTool>(), new NullAiProvider());

            var answer = await service.AskAsync("အကြွေး ဘယ်လောက်လဲ");

            Assert.Equal(AssistantIntent.Outstanding, answer.Intent);
            Assert.Contains("မချိတ်ရသေး", answer.BurmeseText);
        }
    }
}
