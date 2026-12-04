using System;
using System.IO;
using Xunit;

namespace MMNextPOS.Application.Tests
{
    public sealed class ExpenseSummaryFormUiContextRegressionTests
    {
        [Fact]
        public void UiBoundAsyncMethods_CaptureSynchronizationContextBeforeUpdatingControls()
        {
            var source = File.ReadAllText(FindExpenseSummaryFormSource());
            var refreshSummary = GetMethodSection(
                source,
                "private async Task RefreshSummary()",
                "private async Task UpdateYearlyChart(int year)");
            var updateYearlyChart = GetMethodSection(
                source,
                "private async Task UpdateYearlyChart(int year)",
                "private void OnExportCsv");

            Assert.Contains("await _summaryService.GetMonthlySummaryAsync", refreshSummary);
            Assert.DoesNotContain(".ConfigureAwait(false)", refreshSummary);
            Assert.Contains("_totalLabel.Text", refreshSummary);
            Assert.Contains("_categoryGrid.DataSource", refreshSummary);

            Assert.Contains("await _summaryService.GetYearlySummaryAsync", updateYearlyChart);
            Assert.DoesNotContain(".ConfigureAwait(false)", updateYearlyChart);
            Assert.Contains("_chart.Series.Clear()", updateYearlyChart);
        }

        private static string GetMethodSection(string source, string methodSignature, string nextMethodSignature)
        {
            var methodStart = source.IndexOf(methodSignature, StringComparison.Ordinal);
            Assert.True(methodStart >= 0, $"Could not find method: {methodSignature}");

            var nextMethodStart = source.IndexOf(
                nextMethodSignature,
                methodStart + methodSignature.Length,
                StringComparison.Ordinal);
            Assert.True(nextMethodStart > methodStart, $"Could not find following method: {nextMethodSignature}");

            return source[methodStart..nextMethodStart];
        }

        private static string FindExpenseSummaryFormSource()
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory is not null)
            {
                var sourcePath = Path.Combine(directory.FullName, "src", "MMNextPOS.WinForms", "ExpenseSummaryForm.cs");
                if (File.Exists(sourcePath))
                {
                    return sourcePath;
                }

                directory = directory.Parent;
            }

            throw new FileNotFoundException(
                "Could not locate src/MMNextPOS.WinForms/ExpenseSummaryForm.cs from the test output directory.");
        }
    }
}
