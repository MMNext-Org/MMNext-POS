using System;
using System.Threading;
using System.Threading.Tasks;

namespace MMNextPOS.Application.Services
{
    /// <summary>
    /// Background timer loop that drains the sync outbox on an interval.
    /// The host supplies <paramref name="runOnce"/> (typically resolving
    /// <see cref="ISyncWorkerService"/> in a fresh DI scope per tick).
    ///
    /// When no cloud endpoint is configured the worker reports
    /// Enabled=false and the loop idles on a long interval instead of
    /// polling — the POS stays fully offline and events keep queueing
    /// locally. A failing tick never kills the loop; the error is handed
    /// to <paramref name="onError"/> and the next tick retries (the outbox
    /// service owns per-event backoff).
    /// </summary>
    public sealed class SyncBackgroundLoop : IAsyncDisposable
    {
        private readonly Func<CancellationToken, Task<SyncRunResult>> _runOnce;
        private readonly TimeSpan _interval;
        private readonly TimeSpan _idleInterval;
        private readonly Action<Exception>? _onError;
        private CancellationTokenSource? _cts;
        private Task? _loopTask;

        public SyncBackgroundLoop(
            Func<CancellationToken, Task<SyncRunResult>> runOnce,
            TimeSpan interval,
            Action<Exception>? onError = null)
            : this(runOnce, interval, TimeSpan.FromMinutes(5), onError)
        {
        }

        public SyncBackgroundLoop(
            Func<CancellationToken, Task<SyncRunResult>> runOnce,
            TimeSpan interval,
            TimeSpan idleInterval,
            Action<Exception>? onError = null)
        {
            _runOnce = runOnce ?? throw new ArgumentNullException(nameof(runOnce));
            _interval = interval > TimeSpan.Zero ? interval : TimeSpan.FromSeconds(60);
            _idleInterval = idleInterval > TimeSpan.Zero ? idleInterval : _interval;
            _onError = onError;
        }

        public bool IsRunning => _loopTask is { IsCompleted: false };

        /// <summary>Start ticking (first tick runs immediately). Idempotent.</summary>
        public void Start()
        {
            if (IsRunning)
                return;
            _cts = new CancellationTokenSource();
            _loopTask = Task.Run(() => RunLoopAsync(_cts.Token));
        }

        public async Task StopAsync()
        {
            if (_cts == null)
                return;
            _cts.Cancel();
            try
            {
                if (_loopTask != null)
                    await _loopTask.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // Normal shutdown.
            }
            finally
            {
                _cts.Dispose();
                _cts = null;
                _loopTask = null;
            }
        }

        private async Task RunLoopAsync(CancellationToken cancellationToken)
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var delay = _interval;
                try
                {
                    var result = await _runOnce(cancellationToken).ConfigureAwait(false);
                    if (!result.Enabled)
                        delay = _idleInterval;
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _onError?.Invoke(ex);
                }

                try
                {
                    await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }

        public async ValueTask DisposeAsync() => await StopAsync().ConfigureAwait(false);
    }
}
