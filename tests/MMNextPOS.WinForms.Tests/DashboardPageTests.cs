using System;
using System.Collections.Generic;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;
using DevExpress.XtraEditors;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.WinForms;
using Moq;

namespace MMNextPOS.WinForms.Tests;

public sealed class DashboardPageTests
{
    [Fact]
    public void LoadAsync_RendersRecentSalesAndPassesLocationScope()
    {
        RunOnSta(async () =>
        {
            var service = new Mock<IDashboardService>();
            service.Setup(dashboard => dashboard.GetRecentSalesAsync(20, 9, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<Sale>
                {
                    new()
                    {
                        Id = 5,
                        InvoiceNo = "INV-2026-000005",
                        SaleDate = new DateTime(2026, 12, 1, 10, 30, 0),
                        CustomerId = 4,
                        CustomerName = "Customer A",
                        TotalAmount = 25.75m,
                        Status = "Completed"
                    },
                    new()
                    {
                        Id = 6,
                        SaleDate = new DateTime(2026, 12, 1, 10, 15, 0),
                        TotalAmount = 12.5m,
                        Status = "Returned"
                    }
                });

            using var page = new DashboardPage(service.Object);
            await page.LoadAsync(locationId: 9);

            var grid = Find<System.Windows.Forms.DataGridView>(page, "DashboardRecentSalesGrid");
            Assert.Equal(2, grid.Rows.Count);
            Assert.Equal("INV-2026-000005", grid.Rows[0].Cells["InvoiceNo"].Value);
            Assert.Equal("Customer A", grid.Rows[0].Cells["Customer"].Value);
            Assert.Equal(25.75m, grid.Rows[0].Cells["TotalAmount"].Value);
            Assert.Equal("Completed", grid.Rows[0].Cells["Status"].Value);
            Assert.Equal("Sale #6", grid.Rows[1].Cells["InvoiceNo"].Value);
            Assert.Equal("Walk-in", grid.Rows[1].Cells["Customer"].Value);
            Assert.Contains("Updated", Find<LabelControl>(page, "DashboardRecentSalesStatus").Text);
            service.Verify(dashboard => dashboard.GetRecentSalesAsync(20, 9, It.IsAny<CancellationToken>()), Times.Once);
            service.Verify(dashboard => dashboard.GetActiveWidgetsAsync(
                It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()), Times.Never);
        });
    }

    [Fact]
    public void LoadAsync_EmptyResult_ShowsClearEmptyState()
    {
        RunOnSta(async () =>
        {
            var service = new Mock<IDashboardService>();
            service.Setup(dashboard => dashboard.GetRecentSalesAsync(20, null, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Array.Empty<Sale>());

            using var page = new DashboardPage(service.Object);
            await page.LoadAsync(locationId: null);

            Assert.Empty(Find<System.Windows.Forms.DataGridView>(page, "DashboardRecentSalesGrid").Rows);
            Assert.True(Find<LabelControl>(page, "DashboardRecentSalesEmptyState").Visible);
            Assert.Equal("No recent sales found.", Find<LabelControl>(page, "DashboardRecentSalesEmptyState").Text);
        });
    }

    [Fact]
    public void LoadAsync_RefreshFailure_ClearsPreviouslyShownRows()
    {
        RunOnSta(async () =>
        {
            var service = new Mock<IDashboardService>();
            service.SetupSequence(dashboard => dashboard.GetRecentSalesAsync(20, null, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<Sale> { new() { Id = 12, InvoiceNo = "INV-12", Status = "Completed" } })
                .ThrowsAsync(new InvalidOperationException("database failure"));

            using var page = new DashboardPage(service.Object);
            await page.LoadAsync(locationId: null);
            Assert.Single(Find<System.Windows.Forms.DataGridView>(page, "DashboardRecentSalesGrid").Rows);

            await page.LoadAsync(locationId: null);

            Assert.Empty(Find<System.Windows.Forms.DataGridView>(page, "DashboardRecentSalesGrid").Rows);
            Assert.Equal("Unable to load recent sales.", Find<LabelControl>(page, "DashboardRecentSalesEmptyState").Text);
            Assert.Contains("Check the connection", Find<LabelControl>(page, "DashboardRecentSalesStatus").Text);
        });
    }

    [Theory]
    [InlineData(true, "Admin", true, false, true)]
    [InlineData(true, "Manager", true, false, true)]
    [InlineData(true, "Cashier", true, false, false)]
    [InlineData(false, "Manager", true, false, false)]
    [InlineData(true, "Admin", false, false, false)]
    [InlineData(true, "Admin", true, true, false)]
    [InlineData(true, "Manager", false, false, false)]
    [InlineData(true, "Manager", true, true, false)]
    public void HasDashboardNavigationAccess_RequiresAuthenticatedAdminOrManager(
        bool isAuthenticated,
        string roleCode,
        bool isActive,
        bool isDeleted,
        bool expected)
    {
        var session = new Mock<IUserSession>();
        session.SetupGet(userSession => userSession.IsAuthenticated).Returns(isAuthenticated);
        session.SetupGet(userSession => userSession.Roles).Returns(new[]
        {
            new Role { Code = roleCode, IsActive = isActive, IsDeleted = isDeleted }
        });

        Assert.Equal(expected, MainForm.HasDashboardNavigationAccess(session.Object));
    }

    private static T Find<T>(DashboardPage page, string name)
        where T : System.Windows.Forms.Control
    {
        var controls = page.Controls.Find(name, searchAllChildren: true);
        return Assert.IsType<T>(Assert.Single(controls));
    }

    private static void RunOnSta(Func<Task> action)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                action().GetAwaiter().GetResult();
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        if (failure is not null)
        {
            ExceptionDispatchInfo.Capture(failure).Throw();
        }
    }
}
