using System;
using System.Collections;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;
using DevExpress.XtraEditors;
using DevExpress.XtraGrid.Views.Grid;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.WinForms;
using Moq;

namespace MMNextPOS.WinForms.Tests;

public sealed class LiveSaleFormDraftViewerTests
{
    [Fact]
    public void LoadDraft_DisplaysPersistedLineValuesAndProvidesNoReceiptOrEditAction()
    {
        RunOnSta(() => VerifyDraftViewerAsync().GetAwaiter().GetResult());
    }

    private static async Task VerifyDraftViewerAsync()
    {
        var draft = new SaleTemp
        {
            Id = 73,
            CustomerName = "Mya Customer",
            Status = "Draft",
            TotalAmount = 37.50m,
            DiscountAmount = 4.00m,
            TaxAmount = 1.20m,
            NetAmount = 34.70m
        };
        var detailService = new Mock<ISaleTempDetailService>();
        detailService.Setup(service => service.GetBySaleTempIdAsync(73, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[]
            {
                new SaleTempDetail
                {
                    SaleTempId = 73,
                    ProductId = 9,
                    Quantity = 3,
                    UnitPrice = 12.50m,
                    DiscountAmount = 4.00m,
                    TaxAmount = 1.20m,
                    LineTotal = 34.70m
                }
            });
        var productService = new Mock<IProductService>();
        productService.Setup(service => service.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { new Product { Id = 9, Name = "Learning Blocks", Sku = "TOY-009" } });

        using var form = new LiveSaleForm(draft, detailService.Object, productService.Object);
        await InvokeLoadDraftAsync(form);

        var lineItems = Assert.IsAssignableFrom<IEnumerable>(GetField<object>(form, "_lineItems"));
        var line = Assert.Single(lineItems.Cast<object>());
        Assert.Equal("Learning Blocks", GetProperty<string>(line, "ProductName"));
        Assert.Equal("TOY-009", GetProperty<string>(line, "Sku"));
        Assert.Equal(3, GetProperty<int>(line, "Quantity"));
        Assert.Equal(12.50m, GetProperty<decimal>(line, "UnitPrice"));
        Assert.Equal(4.00m, GetProperty<decimal>(line, "DiscountAmount"));
        Assert.Equal(1.20m, GetProperty<decimal>(line, "TaxAmount"));
        Assert.Equal(34.70m, GetProperty<decimal>(line, "LineTotal"));

        var totalLabel = GetField<LabelControl>(form, "_totalLabel");
        Assert.Contains("Subtotal:", totalLabel.Text);
        Assert.Contains("Discount:", totalLabel.Text);
        Assert.Contains("Tax:", totalLabel.Text);
        Assert.Contains(draft.NetAmount.ToString("C2", CultureInfo.CurrentCulture), totalLabel.Text);
        Assert.Equal("Mya Customer", GetField<LabelControl>(form, "_customerNameLabel").Text);

        var detailsView = GetField<GridView>(form, "_detailsView");
        Assert.True(detailsView.OptionsBehavior.ReadOnly);
        Assert.False(detailsView.OptionsBehavior.Editable);
        Assert.Contains(detailsView.Columns.Cast<DevExpress.XtraGrid.Columns.GridColumn>(), column => column.FieldName == "DiscountAmount");
        Assert.Contains(detailsView.Columns.Cast<DevExpress.XtraGrid.Columns.GridColumn>(), column => column.FieldName == "TaxAmount");
        Assert.DoesNotContain(FindButtons(form), button =>
            button.Text.Contains("print", StringComparison.OrdinalIgnoreCase) ||
            button.Text.Contains("receipt", StringComparison.OrdinalIgnoreCase) ||
            button.Text.Contains("save", StringComparison.OrdinalIgnoreCase));

        detailService.Verify(service => service.GetBySaleTempIdAsync(73, It.IsAny<CancellationToken>()), Times.Once);
        detailService.VerifyNoOtherCalls();
        productService.Verify(service => service.GetAllAsync(It.IsAny<CancellationToken>()), Times.Once);
        productService.VerifyNoOtherCalls();
    }

    private static async Task InvokeLoadDraftAsync(LiveSaleForm form)
    {
        var method = typeof(LiveSaleForm).GetMethod("LoadDraftAsync", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("Draft loader was not found.");
        var task = method.Invoke(form, null) as Task
            ?? throw new InvalidOperationException("Draft loader did not return a task.");
        await task;
    }

    private static T GetField<T>(object instance, string name)
        where T : class
    {
        var field = instance.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException($"Field '{name}' was not found.");
        return field.GetValue(instance) as T
            ?? throw new InvalidOperationException($"Field '{name}' was not of type {typeof(T).Name}.");
    }

    private static T GetProperty<T>(object instance, string name)
    {
        var property = instance.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.Public)
            ?? throw new InvalidOperationException($"Property '{name}' was not found.");
        return (T)(property.GetValue(instance) ?? throw new InvalidOperationException($"Property '{name}' was null."));
    }

    private static SimpleButton[] FindButtons(object parent)
    {
        var controlsProperty = parent.GetType().GetProperty("Controls", BindingFlags.Instance | BindingFlags.Public)
            ?? throw new InvalidOperationException($"Controls collection was not found on {parent.GetType().Name}.");
        var controls = controlsProperty.GetValue(parent) as IEnumerable
            ?? throw new InvalidOperationException($"Controls collection was invalid on {parent.GetType().Name}.");
        return controls.Cast<object>()
            .SelectMany(control => control is SimpleButton button
                ? new[] { button }.Concat(FindButtons(control))
                : FindButtons(control))
            .ToArray();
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
}
