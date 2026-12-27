using MMNextPOS.Application.Services;
using Xunit;

namespace MMNextPOS.Application.Tests
{
    public class TranslationServiceTests
    {
        [Fact]
        public void DefaultLanguage_IsMyanmar()
        {
            var service = new TranslationService();

            Assert.Equal(LanguageType.Myanmar, service.CurrentLanguage);
            Assert.Equal("သိမ်းမည်", service.GetText("Save"));
        }

        [Theory]
        [InlineData("New Sale")]
        [InlineData("Cash Shift")]
        [InlineData("Products")]
        [InlineData("Account")]
        [InlineData("Split Payment")]
        [InlineData("CashIn")]
        [InlineData("All Reports")]
        [InlineData("Sale Receipt")]
        [InlineData("Add a product line to the sale")]
        [InlineData("SKU / Product Name / Barcode...")]
        public void MyanmarDictionary_CoversCoreUiStrings(string key)
        {
            var service = new TranslationService();

            Assert.True(service.TryGetText(key, out var text), $"Missing Myanmar translation: {key}");
            Assert.NotEqual(key, text);
        }

        [Fact]
        public void SetLanguage_English_RestoresEnglishText()
        {
            var service = new TranslationService();
            var raised = false;
            service.LanguageChanged += () => raised = true;

            service.SetLanguage(LanguageType.English);

            Assert.True(raised);
            Assert.Equal("Save", service.GetText("Save"));
        }
    }
}
