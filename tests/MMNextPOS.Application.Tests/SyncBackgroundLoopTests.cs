using System;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Application.Services;
using Xunit;

namespace MMNextPOS.Application.Tests
{
    public class SyncBackgroundLoopTests
    {
        private static async Task WaitUntilAsync(Func<bool> condition, int timeoutMs = 3000)
        {
            var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
            while (!condition() && DateTime.UtcNow < deadline)
                await Task.Delay(10);
            Assert.True(condition(), "condition not met within timeout");
        }

        [Fact]
        public async Task EnabledLoop_TicksRepeatedly_AndStops()
        {
            var ticks = 0;
            await using var loop = new SyncBackgroundLoop(
                ct =>
                {
                    Interlocked.Increment(ref ticks);
                    return Task.FromResult(new SyncRunResult(true, 0, 0, 0, null));
                },
                TimeSpan.FromMilliseconds(20),
                TimeSpan.FromMilliseconds(20));

            loop.Start();
            await WaitUntilAsync(() => Volatile.Read(ref ticks) >= 3);
            await loop.StopAsync();

            Assert.False(loop.IsRunning);
            var stoppedAt = Volatile.Read(ref ticks);
            await Task.Delay(80);
            Assert.Equal(stoppedAt, Volatile.Read(ref ticks));
        }

        [Fact]
        public async Task DisabledLoop_IdlesOnLongInterval()
        {
            var ticks = 0;
            await using var loop = new SyncBackgroundLoop(
                ct =>
                {
                    Interlocked.Increment(ref ticks);
                    return Task.FromResult(new SyncRunResult(false, 0, 0, 0, "not configured"));
                },
                TimeSpan.FromMilliseconds(10),
                TimeSpan.FromSeconds(30));

            loop.Start();
            await WaitUntilAsync(() => Volatile.Read(ref ticks) >= 1);
            await Task.Delay(120);
            // Only the first tick: afterwards it idles, not polls.
            Assert.Equal(1, Volatile.Read(ref ticks));
            await loop.StopAsync();
        }

        [Fact]
        public async Task FailingTick_DoesNotKillLoop()
        {
            var ticks = 0;
            Exception? reported = null;
            await using var loop = new SyncBackgroundLoop(
                ct =>
                {
                    if (Interlocked.Increment(ref ticks) == 1)
                        throw new InvalidOperationException("boom");
                    return Task.FromResult(new SyncRunResult(true, 0, 0, 0, null));
                },
                TimeSpan.FromMilliseconds(20),
                TimeSpan.FromMilliseconds(20),
                ex => reported = ex);

            loop.Start();
            await WaitUntilAsync(() => Volatile.Read(ref ticks) >= 3);
            await loop.StopAsync();

            Assert.IsType<InvalidOperationException>(reported);
        }
    }
}
