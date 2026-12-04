using System.Collections;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;
using DevExpress.XtraEditors;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.WinForms;
using Moq;
using Xunit;

namespace MMNextPOS.WinForms.Tests
{
    public sealed class NewSaleFormBarcodeScanTests
    {
        [Fact]
        public void AddProductLineAsync_RepeatedBarcodeScansIncrementOneLineAndClearInput()
        {
            Exception? testFailure = null;
            var testThread = new Thread(() =>
            {
                try
                {
                    var product = new Product
                    {
                        Id = 1,
                        Sku = "KT-TOY-001",
                        Name = "Number Blocks",
                        Barcode = "9781234567890",
                        Price = 10m,
                        StockQuantity = 10,
                        IsActive = true
                    };
                    var productService = new Mock<IProductService>();
                    productService
                        .Setup(service => service.GetByIdAsync(product.Id, It.IsAny<CancellationToken>()))
                        .ReturnsAsync(product);

                    using var form = new NewSaleForm(
                        Mock.Of<ISalesService>(),
                        Mock.Of<ISaleTempService>(),
                        Mock.Of<ISaleTempDetailService>(),
                        productService.Object,
                        Mock.Of<ICustomerService>(),
                        Mock.Of<ITaxRateService>(),
                        Mock.Of<ITranslationService>());

                    SetPrivateField(form, "_allProducts", new List<Product> { product });
                    var searchBox = GetPrivateField<TextEdit>(form, "_searchProductBox");
                    var addProductMethod = typeof(NewSaleForm).GetMethod(
                        "AddProductLineAsync",
                        BindingFlags.Instance | BindingFlags.NonPublic)!;

                    for (var expectedQuantity = 1; expectedQuantity <= 3; expectedQuantity++)
                    {
                        searchBox.EditValue = product.Barcode;
                        var addTask = (Task)addProductMethod.Invoke(form, null)!;
                        addTask.GetAwaiter().GetResult();

                        Assert.Null(searchBox.EditValue);

                        var lines = GetPrivateField<IList>(form, "_lineItems");
                        var line = Assert.Single(lines.Cast<object>());
                        var quantity = (int)line.GetType().GetProperty("Quantity")!.GetValue(line)!;
                        Assert.Equal(expectedQuantity, quantity);
                    }
                }
                catch (Exception exception)
                {
                    testFailure = exception;
                }
            });

            testThread.SetApartmentState(ApartmentState.STA);
            testThread.Start();
            testThread.Join();

            if (testFailure is not null)
            {
                ExceptionDispatchInfo.Capture(testFailure).Throw();
            }
        }

        private static T GetPrivateField<T>(object instance, string fieldName)
        {
            var field = instance.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
            return (T)field!.GetValue(instance)!;
        }

        private static void SetPrivateField(object instance, string fieldName, object value)
        {
            var field = instance.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
            field!.SetValue(instance, value);
        }
    }
}
