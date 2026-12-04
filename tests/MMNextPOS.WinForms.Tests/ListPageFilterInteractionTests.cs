using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;
using DevExpress.XtraGrid.Views.Grid;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.WinForms;
using Moq;

namespace MMNextPOS.WinForms.Tests;

public sealed class ListPageFilterInteractionTests
{
    [Fact]
    public void DateFromChanged_UpdatesFilterAndReloadsImmediately()
    {
        RunOnSta(() =>
        {
            using var page = new ProbeListPage();
            var selectedDate = new DateTime(2026, 12, 1);

            page.SetDateFrom(selectedDate);

            Assert.Equal<DateTime?>(selectedDate, page.FilterDateFrom);
            Assert.Equal(1, page.LoadCount);
        });
    }

    [Fact]
    public void DateToChanged_UpdatesFilterAndReloadsImmediately()
    {
        RunOnSta(() =>
        {
            using var page = new ProbeListPage();
            var selectedDate = new DateTime(2026, 12, 2);

            page.SetDateTo(selectedDate);

            Assert.Equal<DateTime?>(selectedDate, page.FilterDateTo);
            Assert.Equal(1, page.LoadCount);
        });
    }

    [Fact]
    public void PartiallyReceivedStatusChanged_UpdatesFilterAndReloadsImmediately()
    {
        RunOnSta(() =>
        {
            using var page = new ProbeListPage();

            Assert.Contains("PartiallyReceived", page.StatusOptions);

            page.SelectStatus("PartiallyReceived");

            Assert.Equal("PartiallyReceived", page.FilterStatus);
            Assert.Equal(1, page.LoadCount);
        });
    }

    [Fact]
    public void SalesPage_StatusOptionsMatchPersistedSalesLifecycleStatuses()
    {
        RunOnSta(() =>
        {
            using var page = new InspectableSalesListPage();

            Assert.Equal(new[] { "All", "Completed", "PartiallyReturned", "Returned", "Voided" }, page.StatusOptions);
            Assert.Equal(string.Empty, page.FilterStatus);
        });
    }

    [Fact]
    public void ReplacingStatusOptions_DoesNotReloadDuringPageConfiguration()
    {
        RunOnSta(() =>
        {
            using var page = new ProbeListPage();

            page.ReplaceStatusOptions("All", "PartiallyReceived", "Received");

            Assert.Equal(new[] { "All", "PartiallyReceived", "Received" }, page.StatusOptions);
            Assert.Equal(string.Empty, page.FilterStatus);
            Assert.Equal(0, page.LoadCount);
        });
    }

    [Fact]
    public void ClearFilters_ResetsInputsAndReloadsOnlyOnce()
    {
        RunOnSta(() =>
        {
            using var page = new ProbeListPage();
            page.SetSearchText("partial");
            page.SetDateFrom(new DateTime(2026, 12, 1));
            page.SetDateTo(new DateTime(2026, 12, 2));
            page.SelectStatus("PartiallyReceived");
            page.ResetLoadCount();

            page.ClearAllFiltersAsync().GetAwaiter().GetResult();

            Assert.Equal(string.Empty, page.SearchText);
            Assert.Null(page.FilterDateFrom);
            Assert.Null(page.FilterDateTo);
            Assert.Equal(string.Empty, page.FilterStatus);
            Assert.Equal(1, page.LoadCount);
        });
    }

    [Fact]
    public void FilterReloads_CoalesceSupersededChangesAndClear()
    {
        RunOnSta(() =>
        {
            using var page = new ProbeListPage();
            SynchronizationContext.SetSynchronizationContext(null);
            page.HoldFirstLoadOpen();
            var finalReloadStarted = page.WaitForLoadCountAsync(2);

            page.SetDateFrom(new DateTime(2026, 12, 1));
            Assert.Equal(1, page.LoadCount);

            page.SelectStatus("Completed");
            Assert.Equal(1, page.LoadCount);
            var clearTask = page.ClearAllFiltersAsync();

            Assert.Equal(string.Empty, page.SearchText);
            Assert.Null(page.FilterDateFrom);
            Assert.Null(page.FilterDateTo);
            Assert.Equal(string.Empty, page.FilterStatus);
            Assert.Equal(1, page.ActiveLoadCount);

            page.ReleaseFirstLoad();
            Assert.True(
                Task.WhenAll(clearTask, finalReloadStarted).Wait(TimeSpan.FromSeconds(5)),
                "The latest filter reload did not complete in time.");

            Assert.Equal(2, page.LoadCount);
            Assert.Equal(1, page.MaximumConcurrentLoads);
            Assert.Equal(0, page.ActiveLoadCount);
            Assert.Equal(new FilterSnapshot(null, null, string.Empty, string.Empty), page.LoadSnapshots.Last());
        });
    }

    private static void RunOnSta(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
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

    private sealed record FilterSnapshot(DateTime? DateFrom, DateTime? DateTo, string Status, string SearchText);

    private sealed class ProbeListPage : ListPage<Purchase, object>
    {
        private readonly object _loadLock = new();
        private TaskCompletionSource? _firstLoadRelease;
        private TaskCompletionSource? _loadCountReached;
        private int _loadCountTarget;
        private int _loadCount;
        private int _activeLoadCount;
        private int _maximumConcurrentLoads;
        private readonly List<FilterSnapshot> _loadSnapshots = new();

        public ProbeListPage()
            : base(new object(), new EmptyServiceProvider())
        {
        }

        public int LoadCount
        {
            get
            {
                lock (_loadLock) return _loadCount;
            }
        }

        public int ActiveLoadCount
        {
            get
            {
                lock (_loadLock) return _activeLoadCount;
            }
        }

        public int MaximumConcurrentLoads
        {
            get
            {
                lock (_loadLock) return _maximumConcurrentLoads;
            }
        }

        public IReadOnlyList<FilterSnapshot> LoadSnapshots
        {
            get
            {
                lock (_loadLock) return _loadSnapshots.ToArray();
            }
        }

        public DateTime? FilterDateFrom => _filterDateFrom;
        public DateTime? FilterDateTo => _filterDateTo;
        public string FilterStatus => _filterStatus;
        public string SearchText => _searchText;
        public IEnumerable<string> StatusOptions => _statusFilter.Properties.Items
            .Cast<object>()
            .Select(item => item.ToString() ?? string.Empty);

        public void SetDateFrom(DateTime date) => _dateFromEdit.EditValue = date;
        public void SetDateTo(DateTime date) => _dateToEdit.EditValue = date;
        public void SelectStatus(string status) => _statusFilter.EditValue = status;
        public void SetSearchText(string text) => _searchBox.Text = text;
        public void ReplaceStatusOptions(params string[] options) => SetStatusFilterOptions(options);
        public Task ClearAllFiltersAsync() => ClearFiltersAsync();

        public void HoldFirstLoadOpen()
        {
            _firstLoadRelease = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        public void ReleaseFirstLoad() => _firstLoadRelease?.TrySetResult();

        public Task WaitForLoadCountAsync(int expectedCount)
        {
            lock (_loadLock)
            {
                if (_loadCount >= expectedCount) return Task.CompletedTask;
                _loadCountTarget = expectedCount;
                _loadCountReached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                return _loadCountReached.Task;
            }
        }

        public void ResetLoadCount()
        {
            lock (_loadLock)
            {
                if (_activeLoadCount != 0) throw new InvalidOperationException("Cannot reset while a load is active.");
                _loadCount = 0;
                _maximumConcurrentLoads = 0;
                _loadSnapshots.Clear();
            }
        }

        protected override string GetPageTitle() => "Filter test";

        protected override void ConfigureColumns(GridView view)
        {
        }

        protected override async Task LoadCoreAsync(CancellationToken cancellationToken)
        {
            TaskCompletionSource? releaseFirstLoad;
            TaskCompletionSource? loadCountReached = null;
            lock (_loadLock)
            {
                var currentLoad = ++_loadCount;
                _activeLoadCount++;
                _maximumConcurrentLoads = Math.Max(_maximumConcurrentLoads, _activeLoadCount);
                _loadSnapshots.Add(new FilterSnapshot(_filterDateFrom, _filterDateTo, _filterStatus, _searchText));
                releaseFirstLoad = currentLoad == 1 ? _firstLoadRelease : null;
                if (_loadCountReached is not null && currentLoad >= _loadCountTarget)
                {
                    loadCountReached = _loadCountReached;
                    _loadCountReached = null;
                }
            }

            loadCountReached?.TrySetResult();
            try
            {
                if (releaseFirstLoad is not null)
                {
                    await releaseFirstLoad.Task;
                }
            }
            finally
            {
                lock (_loadLock) _activeLoadCount--;
            }
        }

        protected override Task<IEnumerable<Purchase>> GetItemsAsync(CancellationToken cancellationToken)
        {
            return Task.FromResult<IEnumerable<Purchase>>(Array.Empty<Purchase>());
        }

        protected override Task OnEditAsync(Purchase entity) => Task.CompletedTask;

        protected override Task DeleteAsync(int id, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class InspectableSalesListPage : SalesListPage
    {
        public InspectableSalesListPage()
            : base(Mock.Of<ISalesService>(), Mock.Of<ISaleTempService>(), new EmptyServiceProvider())
        {
        }

        public IEnumerable<string> StatusOptions => _statusFilter.Properties.Items
            .Cast<object>()
            .Select(item => item.ToString() ?? string.Empty);

        public string FilterStatus => _filterStatus;
    }

    private sealed class EmptyServiceProvider : IServiceProvider
    {
        public object? GetService(Type serviceType) => null;
    }
}
