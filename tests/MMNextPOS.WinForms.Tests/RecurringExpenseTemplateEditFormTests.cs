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

public sealed class RecurringExpenseTemplateEditFormTests
{
    [Fact]
    public void PrepareAsync_NewTemplate_UpdatesOkButtonWhenRequiredFieldsChange()
    {
        RunOnSta(() => PrepareAndVerifyAsync().GetAwaiter().GetResult());
    }

    [Fact]
    public void PrepareAsync_ExistingLocationAndVendor_AreLoadedAndSaved()
    {
        RunOnSta(() => PrepareAndVerifyLocationAndVendorAsync().GetAwaiter().GetResult());
    }

    private static async Task PrepareAndVerifyAsync()
    {
        var expenseTypeService = new Mock<IExpenseTypeService>();
        var locationService = new Mock<ILocationService>();
        var supplierService = new Mock<ISupplierService>();
        expenseTypeService.Setup(service => service.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[]
            {
                new ExpenseType { Id = 17, Code = "RENT", Name = "Rent", IsActive = true }
            });
        locationService.Setup(service => service.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<Location>());
        supplierService.Setup(service => service.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<Supplier>());

        using var form = new RecurringExpenseTemplateEditForm(
            expenseTypeService.Object,
            locationService.Object,
            supplierService.Object);
        await form.PrepareAsync(new RecurringExpenseTemplate
        {
            StartDate = new DateTime(2026, 11, 30),
            NextDueDate = new DateTime(2026, 11, 30)
        });

        var okButton = GetField<SimpleButton>(form, "_okButton");
        Assert.False(okButton.Enabled);

        GetField<TextEdit>(form, "_nameEdit").Text = "Shop rent";
        GetField<LookUpEdit>(form, "_expenseTypeLookup").EditValue = 17;
        GetField<ComboBoxEdit>(form, "_paymentMethodCombo").SelectedIndex = 0;
        GetField<ComboBoxEdit>(form, "_frequencyCombo").SelectedIndex = 2;
        GetField<DateEdit>(form, "_startDateEdit").DateTime = new DateTime(2026, 11, 30);
        GetField<SpinEdit>(form, "_amountEdit").Value = 500000m;

        Assert.True(okButton.Enabled);

        var endDateEdit = GetField<DateEdit>(form, "_endDateEdit");
        endDateEdit.DateTime = new DateTime(2026, 11, 29);
        Assert.False(okButton.Enabled);

        endDateEdit.DateTime = new DateTime(2026, 11, 30);
        Assert.True(okButton.Enabled);

        GetField<TextEdit>(form, "_nameEdit").Text = string.Empty;
        Assert.False(okButton.Enabled);

        GetField<TextEdit>(form, "_nameEdit").Text = "Shop rent";
        Assert.True(okButton.Enabled);
    }

    private static async Task PrepareAndVerifyLocationAndVendorAsync()
    {
        var expenseTypeService = new Mock<IExpenseTypeService>();
        expenseTypeService.Setup(service => service.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[]
            {
                new ExpenseType { Id = 17, Code = "RENT", Name = "Rent", IsActive = true }
            });

        var locationService = new Mock<ILocationService>();
        locationService.Setup(service => service.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[]
            {
                new Location { Id = 31, Name = "Main branch", IsActive = false }
            });

        var supplierService = new Mock<ISupplierService>();
        supplierService.Setup(service => service.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[]
            {
                new Supplier { Id = 42, Name = "Rent vendor", IsActive = false }
            });

        using var form = new RecurringExpenseTemplateEditForm(
            expenseTypeService.Object,
            locationService.Object,
            supplierService.Object);
        await form.PrepareAsync(new RecurringExpenseTemplate
        {
            LocationId = 31,
            VendorId = 42,
            StartDate = new DateTime(2026, 11, 30),
            NextDueDate = new DateTime(2026, 11, 30)
        });

        var locationLookup = GetField<LookUpEdit>(form, "_locationLookup");
        var vendorLookup = GetField<LookUpEdit>(form, "_vendorLookup");
        var locations = Assert.IsAssignableFrom<IEnumerable<Location>>(locationLookup.Properties.DataSource);
        var vendors = Assert.IsAssignableFrom<IEnumerable<Supplier>>(vendorLookup.Properties.DataSource);
        Assert.Contains(locations, location => location.Id == 0 && location.Name == "None");
        Assert.Contains(locations, location => location.Id == 31 && !location.IsActive);
        Assert.Contains(vendors, vendor => vendor.Id == 0 && vendor.Name == "None");
        Assert.Contains(vendors, vendor => vendor.Id == 42 && !vendor.IsActive);
        Assert.Equal(31, locationLookup.EditValue);
        Assert.Equal(42, vendorLookup.EditValue);

        var saved = new RecurringExpenseTemplate();
        form.SaveEntityData(saved);
        Assert.Equal(31, saved.LocationId);
        Assert.Equal(42, saved.VendorId);

        locationLookup.EditValue = 0;
        vendorLookup.EditValue = 0;
        form.SaveEntityData(saved);
        Assert.Null(saved.LocationId);
        Assert.Null(saved.VendorId);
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
