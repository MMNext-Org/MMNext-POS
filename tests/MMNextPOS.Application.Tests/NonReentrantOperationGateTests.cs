using System;
using System.Collections.Concurrent;
using System.Threading.Tasks;
using MMNextPOS.Application.Services;
using Xunit;

namespace MMNextPOS.Application.Tests
{
    public class NonReentrantOperationGateTests
    {
        [Fact]
        public void TryEnter_RejectsReentryUntilActiveLeaseIsDisposed()
        {
            var gate = new NonReentrantOperationGate();

            var firstLease = gate.TryEnter();
            Assert.NotNull(firstLease);
            Assert.Null(gate.TryEnter());

            firstLease!.Dispose();

            var nextLease = gate.TryEnter();
            Assert.NotNull(nextLease);
            nextLease!.Dispose();
        }

        [Fact]
        public void TryEnter_ConcurrentCallers_OnlyOneLeaseCanBeActive()
        {
            var gate = new NonReentrantOperationGate();
            var activeLeases = new ConcurrentBag<IDisposable>();

            Parallel.For(0, 64, _ =>
            {
                var lease = gate.TryEnter();
                if (lease != null)
                {
                    activeLeases.Add(lease);
                }
            });

            Assert.Single(activeLeases);
            foreach (var lease in activeLeases)
            {
                lease.Dispose();
            }
        }
    }
}
