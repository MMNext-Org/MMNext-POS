using System;
using MMNextPOS.Application.Services;
using Xunit;

namespace MMNextPOS.Application.Tests
{
    public class CsvImportHeaderTests
    {
        [Fact]
        public void MapColumns_ReorderedHeadersAndAliases_ReturnsMatchingIndexes()
        {
            var indexes = CsvImportHeader.MapColumns(
                new[] { "Customer Name", "Notes", "Phone Number", "Email Address" },
                new[] { "Name", "Customer Name" },
                new[] { "Phone", "Phone Number", "Mobile", "Mobile Number" },
                new[] { "Email", "Email Address" });

            Assert.Equal(new[] { 0, 2, 3 }, indexes);
        }

        [Fact]
        public void MapColumns_IgnoresHeaderPunctuationAndCase()
        {
            var indexes = CsvImportHeader.MapColumns(
                new[] { "SUPPLIER-CODE", "Supplier_Name", "City", "Country" },
                new[] { "Code", "Supplier Code" },
                new[] { "Name", "Supplier Name" },
                new[] { "City" },
                new[] { "Country" });

            Assert.Equal(new[] { 0, 1, 2, 3 }, indexes);
        }

        [Fact]
        public void MapColumns_OptionalCustomerAndSupplierHeadersMayBeOmitted()
        {
            var customerIndexes = CsvImportHeader.MapColumns(
                new[] { "Name" },
                new[] { 1, 2 },
                new[] { "Name", "Customer Name" },
                new[] { "Phone", "Phone Number", "Mobile", "Mobile Number" },
                new[] { "Email", "Email Address" });
            var supplierIndexes = CsvImportHeader.MapColumns(
                new[] { "Code", "Name" },
                new[] { 2, 3 },
                new[] { "Code", "Supplier Code" },
                new[] { "Name", "Supplier Name" },
                new[] { "City" },
                new[] { "Country" });

            Assert.Equal(new[] { 0, -1, -1 }, customerIndexes);
            Assert.Equal(new[] { 0, 1, -1, -1 }, supplierIndexes);
        }

        [Fact]
        public void IsSingleColumnHeader_RequiresAnExactRecognizedLabel()
        {
            Assert.True(CsvImportHeader.IsSingleColumnHeader(new[] { "Customer Name" }, "Name", "Customer Name"));
            Assert.False(CsvImportHeader.IsSingleColumnHeader(new[] { "Jane Name" }, "Name", "Customer Name"));
            Assert.False(CsvImportHeader.IsSingleColumnHeader(new[] { "Name", "Notes" }, "Name", "Customer Name"));
        }

        [Theory]
        [InlineData("Name")]
        [InlineData("Customer Name")]
        public void IsCustomerHeader_HeaderlessHeaderLikeFirstNameKeepsPositionalContactFields(string firstCustomerName)
        {
            var firstRecord = new[] { firstCustomerName, "555-0100", "customer@example.test" };

            Assert.False(CsvImportHeader.IsCustomerHeader(firstRecord));

            var columnIndexes = CsvImportHeader.IsCustomerHeader(firstRecord)
                ? CsvImportHeader.MapColumns(
                    firstRecord,
                    new[] { 1, 2 },
                    new[] { "Name", "Customer Name" },
                    new[] { "Phone", "Phone Number", "Mobile", "Mobile Number" },
                    new[] { "Email", "Email Address" })
                : new[] { 0, 1, 2 };

            Assert.Equal(new[] { 0, 1, 2 }, columnIndexes);
            Assert.Equal(firstCustomerName, CsvImportHeader.GetOptionalFieldValue(firstRecord, columnIndexes[0]));
            Assert.Equal("555-0100", CsvImportHeader.GetOptionalFieldValue(firstRecord, columnIndexes[1]));
            Assert.Equal("customer@example.test", CsvImportHeader.GetOptionalFieldValue(firstRecord, columnIndexes[2]));
        }

        [Theory]
        [InlineData("Smith", "Phone", "555-0100")]
        [InlineData("Smith", "Email", "smith@example.test")]
        [InlineData("Name", "Phone", "555-0100")]
        [InlineData("Customer Name", "Email", "customer@example.test")]
        public void IsCustomerHeader_HeaderlessPhoneOrEmailValueUsesPositionalMapping(
            string customerName,
            string secondValue,
            string thirdValue)
        {
            var firstRecord = new[] { customerName, secondValue, thirdValue };

            Assert.False(CsvImportHeader.IsCustomerHeader(firstRecord));

            var columnIndexes = CsvImportHeader.IsCustomerHeader(firstRecord)
                ? CsvImportHeader.MapColumns(
                    firstRecord,
                    new[] { 1, 2 },
                    new[] { "Name", "Customer Name" },
                    new[] { "Phone", "Phone Number", "Mobile", "Mobile Number" },
                    new[] { "Email", "Email Address" })
                : new[] { 0, 1, 2 };

            Assert.Equal(customerName, CsvImportHeader.GetOptionalFieldValue(firstRecord, columnIndexes[0]));
            Assert.Equal(secondValue, CsvImportHeader.GetOptionalFieldValue(firstRecord, columnIndexes[1]));
            Assert.Equal(thirdValue, CsvImportHeader.GetOptionalFieldValue(firstRecord, columnIndexes[2]));
        }

        [Theory]
        [InlineData("Name", "Phone Number", "Email Address", 0, 1, 2)]
        [InlineData("Phone Number", "Customer Name", "Email Address", 1, 0, 2)]
        public void IsCustomerHeader_RecognizesGenuineMultiColumnHeaders(
            string firstHeader,
            string secondHeader,
            string thirdHeader,
            int nameIndex,
            int phoneIndex,
            int emailIndex)
        {
            var header = new[] { firstHeader, secondHeader, thirdHeader };

            Assert.True(CsvImportHeader.IsCustomerHeader(header));
            Assert.Equal(
                new[] { nameIndex, phoneIndex, emailIndex },
                CsvImportHeader.MapColumns(
                    header,
                    new[] { 1, 2 },
                    new[] { "Name", "Customer Name" },
                    new[] { "Phone", "Phone Number", "Mobile", "Mobile Number" },
                new[] { "Email", "Email Address" }));
        }

        [Fact]
        public void IsCustomerHeader_RecognizesTwoColumnNameEmailHeader()
        {
            var header = new[] { "Name", "Email" };

            Assert.True(CsvImportHeader.IsCustomerHeader(header));
            Assert.Equal(
                new[] { 0, -1, 1 },
                CsvImportHeader.MapColumns(
                    header,
                    new[] { 1, 2 },
                    new[] { "Name", "Customer Name" },
                    new[] { "Phone", "Phone Number", "Mobile", "Mobile Number" },
                    new[] { "Email", "Email Address" }));
        }

        [Fact]
        public void IsCustomerHeader_RecognizesNamePhoneNotesPartialHeaderWithoutMappingNotesAsEmail()
        {
            var header = new[] { "Name", "Phone", "Notes" };
            var row = new[] { "Alice", "555-0100", "Prefers afternoon calls" };

            Assert.True(CsvImportHeader.IsCustomerHeader(header));
            var indexes = CsvImportHeader.MapColumns(
                header,
                new[] { 1, 2 },
                new[] { "Name", "Customer Name" },
                new[] { "Phone", "Phone Number", "Mobile", "Mobile Number" },
                new[] { "Email", "Email Address" });

            Assert.Equal(new[] { 0, 1, -1 }, indexes);
            Assert.Equal(string.Empty, CsvImportHeader.GetOptionalFieldValue(row, indexes[2]));
        }

        [Theory]
        [InlineData("Name", "Notes")]
        [InlineData("Notes", "Customer Name")]
        public void IsUnsupportedCustomerNotesHeader_RejectsNameAndNotesFormatInsteadOfTreatingHeaderAsData(
            string firstColumn,
            string secondColumn)
        {
            var record = new[] { firstColumn, secondColumn };

            Assert.True(CsvImportHeader.IsUnsupportedCustomerNotesHeader(record));
            Assert.False(CsvImportHeader.IsCustomerHeader(record));
        }

        [Fact]
        public void IsUnsupportedCustomerNotesHeader_DoesNotRejectOrdinaryNameAndNotesValues()
        {
            var record = new[] { "Name", "prefers afternoon calls" };

            Assert.False(CsvImportHeader.IsUnsupportedCustomerNotesHeader(record));
            Assert.False(CsvImportHeader.IsCustomerHeader(record));
        }

        [Fact]
        public void ContainsAnyHeaderAlias_MatchesWholeNormalizedCellsOnly()
        {
            Assert.True(CsvImportHeader.ContainsAnyHeaderAlias(
                new[] { "Supplier_Code", "Supplier Name" }, "Name", "Supplier Name", "Code", "Supplier Code"));
            Assert.False(CsvImportHeader.ContainsAnyHeaderAlias(
                new[] { "Name Street Books", "Code Reader Shop" }, "Name", "Supplier Name", "Code", "Supplier Code"));
        }

        [Fact]
        public void IsSupplierHeader_RequiresBothRequiredHeadingsAndIgnoresNameAsSupplierValue()
        {
            Assert.False(CsvImportHeader.IsSupplierHeader(new[] { "SUP-1", "Name", "Town", "US" }));
            Assert.True(CsvImportHeader.IsSupplierHeader(new[] { "Code", "Name", "City", "Country" }));
            Assert.True(CsvImportHeader.IsSupplierHeader(new[] { "Supplier Name", "Supplier Code", "City", "Country" }));
        }

        [Fact]
        public void MapColumns_OptionalHeadersDoNotMakeRequiredNameOrCodeOptional()
        {
            var customerException = Assert.Throws<FormatException>(() => CsvImportHeader.MapColumns(
                new[] { "Phone" },
                new[] { 1, 2 },
                new[] { "Name", "Customer Name" },
                new[] { "Phone", "Phone Number" },
                new[] { "Email", "Email Address" }));
            var supplierException = Assert.Throws<FormatException>(() => CsvImportHeader.MapColumns(
                new[] { "Supplier Name" },
                new[] { 2, 3 },
                new[] { "Code", "Supplier Code" },
                new[] { "Name", "Supplier Name" },
                new[] { "City" },
                new[] { "Country" }));

            Assert.Contains("missing required column 'Name'", customerException.Message, StringComparison.Ordinal);
            Assert.Contains("missing required column 'Code'", supplierException.Message, StringComparison.Ordinal);
        }

        [Fact]
        public void GetOptionalFieldValue_MissingHeaderOrShortRowReturnsEmptyString()
        {
            Assert.Equal(string.Empty, CsvImportHeader.GetOptionalFieldValue(new[] { "Name" }, -1));
            Assert.Equal(string.Empty, CsvImportHeader.GetOptionalFieldValue(new[] { "Name" }, 1));
            Assert.Equal("555-0100", CsvImportHeader.GetOptionalFieldValue(new[] { "Name", "555-0100" }, 1));
        }

        [Fact]
        public void MapColumns_MissingRequiredHeader_ThrowsFormatException()
        {
            var exception = Assert.Throws<FormatException>(() => CsvImportHeader.MapColumns(
                new[] { "Name", "Phone" },
                new[] { "Name" },
                new[] { "Phone" },
                new[] { "Email", "Email Address" }));

            Assert.Contains("missing required column 'Email'", exception.Message, StringComparison.Ordinal);
        }

        [Fact]
        public void MapColumns_DuplicateMatchingHeaders_ThrowsFormatException()
        {
            var exception = Assert.Throws<FormatException>(() => CsvImportHeader.MapColumns(
                new[] { "Name", "Customer Name", "Phone", "Email" },
                new[] { "Name", "Customer Name" },
                new[] { "Phone" },
                new[] { "Email" }));

            Assert.Contains("multiple columns matching 'Name'", exception.Message, StringComparison.Ordinal);
        }
    }
}
