using System;
using System.IO;
using Xunit;

namespace MMNextPOS.Application.Tests
{
    public sealed class ReceiptPreviewPathRegressionTests
    {
        [Fact]
        public void NewSaleForm_PassesReceiptTextToPreview_WithoutDecodingPdfBytes()
        {
            var source = File.ReadAllText(FindNewSaleFormSource());

            Assert.Contains("ShowReceiptPreview(saleCreation.ReceiptText);", source);
            Assert.Contains("ShowReceiptPreview(GenerateReceiptText());", source);
            Assert.Contains("ShowReceiptPreview(string receiptText)", source);
            Assert.DoesNotContain("Encoding.UTF8.GetString", source);
            Assert.DoesNotContain("System.Text.Encoding.UTF8.GetString", source);
            Assert.DoesNotContain("GetString(receiptBytes)", source);
            Assert.DoesNotContain("ExportToPdf(", source);
        }

        private static string FindNewSaleFormSource()
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory is not null)
            {
                var sourcePath = Path.Combine(directory.FullName, "src", "MMNextPOS.WinForms", "NewSaleForm.cs");
                if (File.Exists(sourcePath))
                {
                    return sourcePath;
                }

                directory = directory.Parent;
            }

            throw new FileNotFoundException(
                "Could not locate src/MMNextPOS.WinForms/NewSaleForm.cs from the test output directory.");
        }
    }
}
