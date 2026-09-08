// SPDX-License-Identifier: Apache-2.0
using System.Threading.Channels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace FlowOS.BuildingBlocks.Infrastructure.Workers;

/// <summary>
/// The in-process implementation of <see cref="IDeferredWork"/> and the worker that drains it. One
/// class so the channel it owns cannot be read by anything else — the queue and its only consumer are
/// the same object's two halves.
/// </summary>
public sealed class DeferredWorkQueue : BackgroundService, IDeferredWork
{
    // Bounded on purpose (see IDeferredWork): the doors that enqueue are anonymous. A thousand pending
    // sends is far past any real burst and still a fixed, small amount of memory.
    public const int Capacity = 1000;

    private readonly Channel<DeferredWorkItem> _items = Channel.CreateBounded<DeferredWorkItem>(
        new BoundedChannelOptions(Capacity)
        {
            FullMode = BoundedChannelFullMode.DropWrite,
            SingleReader = true,
        });

    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<DeferredWorkQueue> _logger;

    public DeferredWorkQueue(IServiceScopeFactory scopes, ILogger<DeferredWorkQueue> logger)
    {
        _scopes = scopes;
        _logger = logger;
    }

    public void Enqueue(string name, Func<IServiceProvider, CancellationToken, Task> work)
    {
        if (!_items.Writer.TryWrite(new DeferredWorkItem(name, work)))
        {
            _logger.LogError(
                "Deferred work {Work} was DROPPED — the queue is at its capacity of {Capacity}. "
                + "The caller was answered normally and does not know.",
                name,
                Capacity);
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var item in _items.Reader.ReadAllAsync(stoppingToken).ConfigureAwait(false))
        {
            try
            {
                // Its own scope, and never the request's: the request is over, so its scope — and every
                // DbContext, UserManager and mailer resolved from it — is already disposed.
                //
                // Building and DISPOSING that scope is inside the try along with the work itself. One
                // escaped exception here would end this loop for the life of the process, and every door
                // would go on enqueuing into a channel nobody drains — answering normally the whole time,
                // because answering normally is precisely what these doors do when a send fails. The
                // failure would therefore be invisible from every side: no error to a caller who is not
                // told about sends anyway, and no further log line from a drainer that is no longer
                // running.
                using var scope = _scopes.CreateScope();
                await item.Work(scope.ServiceProvider, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                // Swallowed here for the same reason each door already swallows a failed send: there is
                // nobody left to tell. The log is where an operator acts on it.
                _logger.LogError(ex, "Deferred work {Work} failed.", item.Name);
            }
        }
    }

    private sealed record DeferredWorkItem(string Name, Func<IServiceProvider, CancellationToken, Task> Work);
}
