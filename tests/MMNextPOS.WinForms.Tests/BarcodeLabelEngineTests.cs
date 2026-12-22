using System;
using System.Collections.Generic;
using System.Linq;
using MMNextPOS.WinForms.Reports.Engine;
using Xunit;

namespace MMNextPOS.WinForms.Tests
{
    /// <summary>
    /// Template-engine barcode labels (Reports/REPORTS-MIGRATION.md):
    /// Code 128 encoding and label-sheet pagination. These run without a
    /// printer or database.
    /// </summary>
    public class BarcodeLabelEngineTests
    {
        [Fact]
        public void Code128_EncodeModules_IncludesQuietZonesStartChecksumStop()
        {
            // "A" = value 33. Modules: 10 quiet + start B (11) + data (11)
            // + checksum (11) + stop (13) + 10 quiet = 66.
            bool[] modules = Code128.EncodeModules("A");

            Assert.Equal(66, modules.Length);
            Assert.All(modules.Take(10), m => Assert.False(m));
            Assert.All(modules.Skip(56), m => Assert.False(m));

            // Start B pattern 211214 (widths 2,1,1,2,1,4 alternating
            // bar/space) after the 10-module quiet zone: bars at module
            // offsets 10, 11, 13 and 16, spaces elsewhere in the symbol.
            Assert.True(modules[10]);
            Assert.True(modules[11]);
            Assert.False(modules[12]);
            Assert.True(modules[13]);
            Assert.False(modules[14]);
            Assert.False(modules[15]);
            Assert.True(modules[16]);
            Assert.False(modules[17]);
            Assert.False(modules[18]);
            Assert.False(modules[19]);
            Assert.False(modules[20]);
        }

        [Fact]
        public void Code128_EncodeModules_ChecksumIsModulo103()
        {
            // "AB": values 33, 34; checksum = (104 + 33*1 + 34*2) % 103 = 2.
            // Value 2 pattern is 222221; compare against encoding a text
            // whose data symbol is value 2 followed by a known checksum.
            bool[] modules = Code128.EncodeModules("AB");

            // Symbol layout: quiet(10) start(11) A(11) B(11) checksum(11)
            // stop(13) quiet(10). Checksum symbol starts at module 43.
            bool[] checksumSymbol = modules.Skip(43).Take(11).ToArray();
            bool[] expected = ExpandPattern("222221");
            Assert.Equal(expected, checksumSymbol);
        }

        [Theory]
        [InlineData("")]
        [InlineData(null)]
        [InlineData("မြန်မာ")]
        [InlineData("AB\tC")]
        public void Code128_CanEncode_RejectsNonPrintableAscii(string? text)
        {
            Assert.False(Code128.CanEncode(text));
        }

        [Fact]
        public void Code128_EncodeModules_ThrowsOnInvalidText()
        {
            Assert.Throws<ArgumentException>(() => Code128.EncodeModules("မြန်မာ"));
        }

        [Fact]
        public void LabelSheet_AutoColumns_FitsLabelWidthOnA4()
        {
            // A4 content width = 210 - 16 = 194 mm; 40 mm labels + 2 mm gap
            // -> floor((194 + 2) / 42) = 4 columns.
            var document = new LabelSheetDocument(
                new LabelTemplate("Barcode Labels - 40x30 mm", 40f, 30f),
                Array.Empty<LabelItem>());

            Assert.Equal(4, document.ColumnsPerPage);
            Assert.Equal(1, document.PageCount);
        }

        [Fact]
        public void LabelSheet_FixedColumnsAndPagination()
        {
            var items = Enumerable.Range(1, 100)
                .Select(i => new LabelItem($"Product {i}", $"SKU{i:000}", $"SKU{i:000}", "K 1,000"))
                .ToList();
            var document = new LabelSheetDocument(
                new LabelTemplate("Barcode Labels", 61f, 25.4f, Columns: 3, ShowPrice: true),
                items);

            Assert.Equal(3, document.ColumnsPerPage);
            int expectedPages = (int)Math.Ceiling(100 / (double)document.LabelsPerPage);
            Assert.Equal(expectedPages, document.PageCount);
            Assert.True(document.PageCount > 1);
        }

        [Fact]
        public void LabelSheet_RenderPageBitmap_ProducesA4PageWithContent()
        {
            var items = new List<LabelItem>
            {
                new("Test Product", "8851234567890", "SKU-001", "K 5,000")
            };
            var document = new LabelSheetDocument(
                new LabelTemplate("Barcode Labels - 40x30 mm", 40f, 30f, ShowPrice: true),
                items);

            using var bitmap = ReportPrintHost.RenderPageBitmap(document, 0, dpi: 72);

            // A4 at 72 dpi = 595 x 842 px (210/25.4*72, 297/25.4*72).
            Assert.Equal(595, bitmap.Width);
            Assert.Equal(842, bitmap.Height);
        }

        private static bool[] ExpandPattern(string pattern)
        {
            var modules = new List<bool>();
            bool isBar = true;
            foreach (char widthChar in pattern)
            {
                for (int i = 0; i < widthChar - '0'; i++)
                {
                    modules.Add(isBar);
                }

                isBar = !isBar;
            }

            return modules.ToArray();
        }
    }
}
