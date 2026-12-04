using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;
using DevExpress.XtraEditors;
using DevExpress.XtraGrid;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.WinForms;
using Moq;

namespace MMNextPOS.WinForms.Tests;

public sealed class StockMovementEditFormTests
{
    [Fact]
    public void ExistingMovement_LoadsDetailsAndPersistsThroughUpdateWithoutDroppingMetadata()
    {
        RunOnSta(() => VerifyExistingMovementEditAsync().GetAwaiter().GetResult());
    }

    private static async Task VerifyExistingMovementEditAsync()
    {
        var movement = new StockMovement
        {
            Id = 17,
            MovementNo = "MOV-17",
            MovementType = "Purchase",
            MovementDate = new DateTime(2026, 11, 30),
            LocationId = 3,
            ProductId = 4,
            Quantity = 5,
            Reason = "Supplier receipt",
            IsActive = true,
            Notes = "Header note"
        };
        var product = new Product { Id = 4, Name = "Learning Blocks", Sku = "TOY-004", StockQuantity = 23 };
        var expiryDate = new DateTime(2027, 5, 1);
        var storedDetail = new StockMovementDetail
        {
            Id = 81,
            StockMovementId = movement.Id,
            ProductId = product.Id,
            Quantity = 5,
            UnitCost = 12.50m,
            LineTotal = 61.25m,
            SerialNumber = "SER-81",
            BatchNumber = "BATCH-7",
            ExpiryDate = expiryDate,
            LocationId = 8,
            ReferenceDetailId = 29,
            Notes = "Keep this trace data"
        };

        var inventoryService = new Mock<IInventoryService>();
        inventoryService.Setup(service => service.GetStockMovementDetailsAsync(movement.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { storedDetail });
        var productService = new Mock<IProductService>();
        productService.Setup(service => service.GetByIdAsync(product.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(product);

        StockMovement? savedMovement = null;
        IReadOnlyList<StockMovementDetail>? savedDetails = null;
        inventoryService.Setup(service => service.UpdateStockMovementAsync(
                It.IsAny<StockMovement>(),
                It.IsAny<IEnumerable<StockMovementDetail>>(),
                It.IsAny<CancellationToken>()))
            .Callback<StockMovement, IEnumerable<StockMovementDetail>, CancellationToken>((header, details, _) =>
            {
                savedMovement = header;
                savedDetails = details.ToList();
            })
            .Returns(Task.CompletedTask);

        using var form = new StockMovementEditForm(
            inventoryService.Object,
            productService.Object,
            Mock.Of<ICustomerService>(),
            Mock.Of<ISupplierService>(),
            movement);

        await form.LoadMovementDetailsAsync(CancellationToken.None);

        var grid = GetField<GridControl>(form, "_detailGrid");
        var rows = Assert.IsAssignableFrom<IEnumerable<StockMovementDetailViewModel>>(grid.DataSource);
        var row = Assert.Single(rows);
        Assert.Equal("Learning Blocks", row.ProductName);
        Assert.Equal(5, row.Quantity);
        Assert.Equal(12.50m, row.UnitPrice);
        Assert.Equal(61.25m, row.LineTotal);
        Assert.Equal("SER-81", row.SerialNumber);
        Assert.Equal("BATCH-7", row.BatchNumber);
        Assert.Equal(expiryDate, row.ExpiryDate);
        Assert.Equal(8, row.LocationId);
        Assert.Equal(29, row.ReferenceDetailId);
        Assert.Equal("Keep this trace data", row.Notes);
        Assert.True(GetField<SimpleButton>(form, "_okButton").Enabled);

        await InvokePersistMovementAsync(form, movement);

        Assert.Same(movement, savedMovement);
        var savedDetail = Assert.Single(savedDetails!);
        Assert.Equal(product.Id, savedDetail.ProductId);
        Assert.Equal(5, savedDetail.Quantity);
        Assert.Equal(12.50m, savedDetail.UnitCost);
        Assert.Equal(61.25m, savedDetail.LineTotal);
        Assert.Equal("SER-81", savedDetail.SerialNumber);
        Assert.Equal("BATCH-7", savedDetail.BatchNumber);
        Assert.Equal(expiryDate, savedDetail.ExpiryDate);
        Assert.Equal(8, savedDetail.LocationId);
        Assert.Equal(29, savedDetail.ReferenceDetailId);
        Assert.Equal("Keep this trace data", savedDetail.Notes);
        inventoryService.Verify(service => service.UpdateStockMovementAsync(
            movement,
            It.IsAny<IEnumerable<StockMovementDetail>>(),
            It.IsAny<CancellationToken>()), Times.Once);
        inventoryService.Verify(service => service.AddStockMovementAsync(
            It.IsAny<StockMovement>(),
            It.IsAny<IEnumerable<StockMovementDetail>>(),
            It.IsAny<CancellationToken>()), Times.Never);
    }

    private static async Task InvokePersistMovementAsync(StockMovementEditForm form, StockMovement movement)
    {
        var method = typeof(StockMovementEditForm).GetMethod("PersistMovementAsync", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("Stock movement persistence method was not found.");
        var task = method.Invoke(form, new object[] { movement, CancellationToken.None }) as Task
            ?? throw new InvalidOperationException("Stock movement persistence method did not return a task.");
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
