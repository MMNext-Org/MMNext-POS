using System;
using System.Collections.Generic;
using MMNextPOS.Application.Services;

namespace MMNextPOS.Application.Tests
{
    public class CsvRecordParserTests
    {
        [Fact]
        public void Parse_QuotedCommasAndEscapedQuotes_PreservesFieldValues()
        {
            var records = CsvRecordParser.Parse(
                "Name,Phone,Email\r\n\"Little, Learner\",09-123,\"school \"\"branch\"\"@example.com\"");

            Assert.Equal(2, records.Count);
            Assert.Equal(new[] { "Name", "Phone", "Email" }, records[0]);
            Assert.Equal(new[] { "Little, Learner", "09-123", "school \"branch\"@example.com" }, records[1]);
        }

        [Fact]
        public void Parse_QuotedFieldWithEmbeddedCrLf_KeepsLineBreakWithinOneRecord()
        {
            var records = CsvRecordParser.Parse("Name,Note\r\nLeo,\"First line\r\nSecond line\"\r\n");

            Assert.Equal(2, records.Count);
            Assert.Equal(new[] { "Leo", "First line\r\nSecond line" }, records[1]);
        }

        [Fact]
        public void Parse_TrailingEmptyColumnAndLineFeed_PreservesEmptyField()
        {
            var records = CsvRecordParser.Parse("Code,Name,City,Country\nSUP-1,Books,Yangon,\n");

            Assert.Equal(2, records.Count);
            Assert.Equal(new[] { "SUP-1", "Books", "Yangon", string.Empty }, records[1]);
        }

        [Fact]
        public void Parse_Utf8BomAndUnterminatedFinalRecord_ParsesWithoutBom()
        {
            var records = CsvRecordParser.Parse("\uFEFFCode,Name\nSUP-1,Kaung Thant");

            Assert.Equal(2, records.Count);
            Assert.Equal(new[] { "Code", "Name" }, records[0]);
            Assert.Equal(new[] { "SUP-1", "Kaung Thant" }, records[1]);
        }

        [Fact]
        public void Parse_EmptyInput_ReturnsNoRecords()
        {
            Assert.Empty(CsvRecordParser.Parse(string.Empty));
        }

        [Theory]
        [InlineData("\"unfinished,field")]
        [InlineData("un\"escaped,field")]
        [InlineData("\"closed\"suffix,field")]
        public void Parse_MalformedQuotes_ThrowsWithRecordAndField(string csv)
        {
            var exception = Assert.Throws<FormatException>(() => CsvRecordParser.Parse(csv));

            Assert.Contains("record 1, field 1", exception.Message, StringComparison.OrdinalIgnoreCase);
        }
    }
}
