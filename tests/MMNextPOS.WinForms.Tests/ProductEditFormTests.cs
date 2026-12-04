using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Threading;
using DevExpress.XtraEditors;
using MMNextPOS.Domain.Models;
using MMNextPOS.WinForms;

namespace MMNextPOS.WinForms.Tests;

public sealed class ProductEditFormTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SaveEntityData_CanToggleActiveWithoutChangingInventoryState(bool isActive)
    {
        RunOnSta(() =>
        {
            var product = new Product
            {
                Id = 42,
                Sku = "KT-TOY-001",
                Name = "Number Blocks",
                Price = 1500m,
                StockQuantity = 17,
                MinStockAlertLevel = 3,
                SerialTracked = true,
                BatchTracked = true,
                IsActive = !isActive
            };

            using var form = new ProductEditForm(product);
            var activeCheck = GetField<CheckEdit>(form, "_activeCheck");

            Assert.Equal(!isActive, activeCheck.Checked);
            activeCheck.Checked = isActive;
            form.SaveEntityData(product);

            Assert.Equal(isActive, product.IsActive);
            Assert.Equal(17, product.StockQuantity);
            Assert.Equal(3, product.MinStockAlertLevel);
            Assert.True(product.SerialTracked);
            Assert.True(product.BatchTracked);
        });
    }

    private static void RunOnSta(Action test)
    {
        Exception? testFailure = null;
        var thread = new Thread(() => testFailure = Record.Exception(test));
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        if (testFailure is not null)
            ExceptionDispatchInfo.Capture(testFailure).Throw();
    }

    private static T GetField<T>(object instance, string name)
        where T : class
    {
        for (var type = instance.GetType(); type is not null; type = type.BaseType)
        {
            var field = type.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            if (field?.GetValue(instance) is T value)
                return value;
        }

        throw new InvalidOperationException($"Field '{name}' was not found on {instance.GetType().Name}.");
    }
}
