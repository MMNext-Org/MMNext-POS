using System;
using System.Threading;

namespace MMNextPOS.Application.Services
{
    /// <summary>
    /// Prevents overlapping execution of a caller-owned operation.
    /// </summary>
    public sealed class NonReentrantOperationGate
    {
        private int _isEntered;

        /// <summary>
        /// Attempts to enter the operation. Returns null while another lease is active.
        /// </summary>
        public IDisposable? TryEnter()
        {
            if (Interlocked.CompareExchange(ref _isEntered, 1, 0) != 0)
            {
                return null;
            }

            return new Lease(this);
        }

        private void Exit()
        {
            Volatile.Write(ref _isEntered, 0);
        }

        private sealed class Lease : IDisposable
        {
            private NonReentrantOperationGate? _owner;

            public Lease(NonReentrantOperationGate owner)
            {
                _owner = owner;
            }

            public void Dispose()
            {
                Interlocked.Exchange(ref _owner, null)?.Exit();
            }
        }
    }
}
