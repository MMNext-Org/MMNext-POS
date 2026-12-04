using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;
using DevExpress.XtraEditors;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.WinForms;
using Moq;

namespace MMNextPOS.WinForms.Tests;

public sealed class PaymentEditFormReferenceDataTests
{
    [Fact]
    public void ReferenceData_LoadsSelectorsAndFiltersSalesToEligibleStatusesWhileRetainingExistingLink()
    {
        RunOnSta(() => VerifyReferenceDataLoadsAndFiltersAsync().GetAwaiter().GetResult());
    }

    [Fact]
    public void SelectingSale_SavesItsCustomerAndLinkedSaleId()
    {
        RunOnSta(() => VerifySaleAccountMappingAsync().GetAwaiter().GetResult());
    }

    [Fact]
    public void SelectingPurchase_SavesItsSupplierAndLinkedPurchaseId()
    {
        RunOnSta(() => VerifyPurchaseAccountMappingAsync().GetAwaiter().GetResult());
    }

    [Fact]
    public void EmptyAccountAndReferenceSelectors_SaveNullIdsInsteadOfZero()
    {
        RunOnSta(() => VerifyEmptySelectorsSaveNullAsync().GetAwaiter().GetResult());
    }

    private static async Task VerifyReferenceDataLoadsAndFiltersAsync()
    {
        using var form = CreateForm();
        form.LoadEntityData(new Payment
        {
            Id = 92,
            PaymentNo = "PAY-92",
            PaymentType = "Customer",
            CustomerId = 14,
            SaleId = 5,
            PaymentDate = new DateTime(2026, 11, 30),
            Amount = 100m,
            Method = "Cash"
        });

        await LoadReferenceDataAsync(form);

        var saleLookup = GetField<LookUpEdit>(form, "_saleLookup");
        var sales = Assert.IsAssignableFrom<IEnumerable<Sale>>(saleLookup.Properties.DataSource);
        Assert.Equal(new[] { 1, 2, 5 }, sales.Select(sale => sale.Id).OrderBy(id => id));
        Assert.Equal(5, saleLookup.EditValue);
        Assert.Equal(14, GetField<LookUpEdit>(form, "_customerLookup").EditValue);
        var suppliers = Assert.IsAssignableFrom<IEnumerable<Supplier>>(
            GetField<LookUpEdit>(form, "_supplierLookup").Properties.DataSource);
        Assert.Single(suppliers);
        Assert.Equal(22, suppliers.Single().Id);
        Assert.Single(Assert.IsAssignableFrom<IEnumerable<Purchase>>(
            GetField<LookUpEdit>(form, "_purchaseLookup").Properties.DataSource));
        Assert.True(GetField<SimpleButton>(form, "_okButton").Enabled);
    }

    private static async Task VerifySaleAccountMappingAsync()
    {
        using var form = CreateForm();
        await LoadReferenceDataAsync(form);

        GetField<LookUpEdit>(form, "_saleLookup").EditValue = 1;
        var saved = NewPayment();
        form.SaveEntityData(saved);

        Assert.Equal("Customer", saved.PaymentType);
        Assert.Equal(1, saved.SaleId);
        Assert.Equal(11, saved.CustomerId);
        Assert.Null(saved.PurchaseId);
        Assert.Null(saved.SupplierId);
    }

    private static async Task VerifyPurchaseAccountMappingAsync()
    {
        using var form = CreateForm();
        await LoadReferenceDataAsync(form);

        GetField<LookUpEdit>(form, "_purchaseLookup").EditValue = 50;
        var saved = NewPayment();
        form.SaveEntityData(saved);

        Assert.Equal("Supplier", saved.PaymentType);
        Assert.Equal(50, saved.PurchaseId);
        Assert.Equal(22, saved.SupplierId);
        Assert.Null(saved.SaleId);
        Assert.Null(saved.CustomerId);
    }

    private static async Task VerifyEmptySelectorsSaveNullAsync()
    {
        using var form = CreateForm();
        await LoadReferenceDataAsync(form);

        var saved = NewPayment();
        form.SaveEntityData(saved);

        Assert.Null(saved.CustomerId);
        Assert.Null(saved.SupplierId);
        Assert.Null(saved.SaleId);
        Assert.Null(saved.PurchaseId);
    }

    private static PaymentEditForm CreateForm()
    {
        var salesService = new Mock<ISalesService>();
        salesService.Setup(service => service.GetAllAsync(
                It.IsAny<DateTime?>(),
                It.IsAny<DateTime?>(),
                It.IsAny<int?>(),
                It.IsAny<string?>(),
                It.IsAny<int?>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[]
            {
                new Sale { Id = 1, InvoiceNo = "INV-1", CustomerId = 11, Status = "Completed", SaleDate = new DateTime(2026, 11, 29) },
                new Sale { Id = 2, InvoiceNo = "INV-2", CustomerId = 12, Status = "PartiallyReturned", SaleDate = new DateTime(2026, 11, 28) },
                new Sale { Id = 3, InvoiceNo = "INV-3", CustomerId = 13, Status = "Hold", SaleDate = new DateTime(2026, 11, 27) },
                new Sale { Id = 4, InvoiceNo = "INV-4", CustomerId = null, Status = "Completed", SaleDate = new DateTime(2026, 11, 26) },
                new Sale { Id = 5, InvoiceNo = "INV-5", CustomerId = 14, Status = "Voided", SaleDate = new DateTime(2026, 11, 25) }
            });

        var purchaseService = new Mock<IPurchaseService>();
        purchaseService.Setup(service => service.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { new Purchase { Id = 50, InvoiceNo = "PUR-50", SupplierId = 22 } });

        var customerService = new Mock<ICustomerService>();
        customerService.Setup(service => service.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[]
            {
                new Customer { Id = 11, Name = "Customer 11" },
                new Customer { Id = 12, Name = "Customer 12" },
                new Customer { Id = 14, Name = "Customer 14" }
            });

        var supplierService = new Mock<ISupplierService>();
        supplierService.Setup(service => service.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { new Supplier { Id = 22, Name = "Supplier 22" } });

        return new PaymentEditForm(
            salesService.Object,
            purchaseService.Object,
            customerService.Object,
            supplierService.Object);
    }

    private static Payment NewPayment()
    {
        return new Payment
        {
            PaymentNo = "PAY-NEW",
            PaymentDate = new DateTime(2026, 11, 30),
            Method = "Cash",
            Amount = 10m
        };
    }

    private static async Task LoadReferenceDataAsync(PaymentEditForm form)
    {
        var method = typeof(PaymentEditForm).GetMethod("LoadReferenceDataAsync", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("Payment reference loader was not found.");
        var task = method.Invoke(form, new object[] { CancellationToken.None }) as Task
            ?? throw new InvalidOperationException("Payment reference loader did not return a task.");
        await task;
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
