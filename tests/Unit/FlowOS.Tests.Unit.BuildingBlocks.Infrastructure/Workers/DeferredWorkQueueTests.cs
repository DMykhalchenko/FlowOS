// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace FlowOS.Tests.Unit.BuildingBlocks.Infrastructure.Workers;

/// <summary>
/// #5249 — the queue that carries the anonymous auth doors' sends off the request thread.
/// </summary>
/// <remarks>
/// Every test here is about a failure that is INVISIBLE by construction. These doors answer identically
/// whether a send succeeded, failed or never happened — that is the property the whole change exists to
/// protect — so nothing about a lost message reaches a caller, and the log is the only place it can
/// surface. A queue that loses work quietly would therefore look exactly like a queue that works.
/// </remarks>
public sealed class DeferredWorkQueueTests
{
    // The review finding this suite was written for. `BoundedChannelFullMode.DropWrite` discards the item
    // and returns TRUE from TryWrite, so the original queue could never report a drop — a saturated queue
    // would have swallowed password-reset mails and recovery codes in silence, which is the exact failure
    // shape #5249 is about. Asserted through the LOG because the log is the only channel a drop has: the
    // caller must not be told, or the door becomes an oracle again.
    [Fact]
    public async Task WorkThatDoesNotFit_IsReportedAsDropped_RatherThanVanishing()
    {
        var logger = new CapturingLogger();
        var queue = new DeferredWorkQueue(new NullScopeFactory(), logger, capacity: 2);

        // Nothing is draining, so the queue fills and stays full.
        queue.Enqueue("first", (_, _) => Task.CompletedTask);
        queue.Enqueue("second", (_, _) => Task.CompletedTask);
        queue.Enqueue("third", (_, _) => Task.CompletedTask);

        var dropped = Assert.Single(logger.Errors);
        Assert.Contains("DROPPED", dropped);
        Assert.Contains("third", dropped);

        await Task.CompletedTask;
    }

    // The control for the test above: an item that FITS must produce no error line at all, or "reported a
    // drop" would be indistinguishable from "reports a drop for everything".
    [Fact]
    public void WorkThatFits_IsNotReportedAtAll()
    {
        var logger = new CapturingLogger();
        var queue = new DeferredWorkQueue(new NullScopeFactory(), logger, capacity: 2);

        queue.Enqueue("first", (_, _) => Task.CompletedTask);

        Assert.Empty(logger.Errors);
    }

    [Fact]
    public async Task QueuedWork_Runs_InAScopeOfItsOwn()
    {
        var scopes = new CountingScopeFactory();
        var queue = new DeferredWorkQueue(scopes, new CapturingLogger(), capacity: 8);
        var ran = new TaskCompletionSource();

        queue.Enqueue("work", (_, _) =>
        {
            ran.SetResult();
            return Task.CompletedTask;
        });

        await queue.StartAsync(CancellationToken.None);
        await ran.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await queue.StopAsync(CancellationToken.None);

        Assert.Equal(1, scopes.Created);
    }

    // A drainer that dies takes every FUTURE send with it, and takes them silently, because a door that
    // enqueues into an unread channel behaves exactly like a door whose send failed — which is to say,
    // normally. So one throwing item must not end the loop.
    [Fact]
    public async Task WorkThatThrows_IsLogged_AndTheNextItemStillRuns()
    {
        var logger = new CapturingLogger();
        var queue = new DeferredWorkQueue(new CountingScopeFactory(), logger, capacity: 8);
        var second = new TaskCompletionSource();

        queue.Enqueue("throws", (_, _) => throw new InvalidOperationException("send.failed"));
        queue.Enqueue("survivor", (_, _) =>
        {
            second.SetResult();
            return Task.CompletedTask;
        });

        await queue.StartAsync(CancellationToken.None);
        await second.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await queue.StopAsync(CancellationToken.None);

        Assert.Contains(logger.Errors, e => e.Contains("throws"));
    }

    private sealed class CapturingLogger : ILogger<DeferredWorkQueue>
    {
        private readonly List<string> _errors = [];

        public IReadOnlyList<string> Errors
        {
            get
            {
                lock (_errors)
                    return _errors.ToList();
            }
        }

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (logLevel < LogLevel.Error)
                return;

            lock (_errors)
                _errors.Add(formatter(state, exception));
        }
    }

    private sealed class NullScopeFactory : IServiceScopeFactory
    {
        public IServiceScope CreateScope() => new Scope();

        private sealed class Scope : IServiceScope
        {
            public IServiceProvider ServiceProvider { get; } = new ServiceCollection().BuildServiceProvider();

            public void Dispose()
            {
            }
        }
    }

    private sealed class CountingScopeFactory : IServiceScopeFactory
    {
        private int _created;

        public int Created => Volatile.Read(ref _created);

        public IServiceScope CreateScope()
        {
            Interlocked.Increment(ref _created);
            return new ServiceCollection().BuildServiceProvider().CreateScope();
        }
    }
}
