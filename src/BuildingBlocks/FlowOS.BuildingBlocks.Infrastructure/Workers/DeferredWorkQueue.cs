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
    public const int DefaultCapacity = 1000;

    private readonly Channel<DeferredWorkItem> _items;
    private readonly int _capacity;
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<DeferredWorkQueue> _logger;

    public DeferredWorkQueue(IServiceScopeFactory scopes, ILogger<DeferredWorkQueue> logger)
        : this(scopes, logger, DefaultCapacity)
    {
    }

    /// The capacity is a constructor parameter ONLY so a test can fill the queue without a thousand
    /// items; production resolves the parameterless constructor above through DI and always takes the
    /// default. Public rather than internal because this assembly exposes no internals to its test
    /// project, and a drop that nobody can provoke in a test is a drop nobody has seen happen.
    public DeferredWorkQueue(IServiceScopeFactory scopes, ILogger<DeferredWorkQueue> logger, int capacity)
    {
        _scopes = scopes;
        _logger = logger;
        _capacity = capacity;

        // `Wait`, NOT `DropWrite`, and that difference is the whole reason the branch in Enqueue exists.
        // With `DropWrite` a full channel discards the item and `TryWrite` still returns TRUE, so the
        // "dropped" log below could never fire: a saturated queue would swallow password-reset mails,
        // confirmation letters and recovery codes in perfect silence, while every door went on answering
        // normally — the invisible failure this whole change is about, rebuilt one layer down. `Wait`
        // makes the SYNCHRONOUS TryWrite return false immediately when full (it never blocks the request
        // thread), which is what turns a drop into something an operator can see.
        _items = Channel.CreateBounded<DeferredWorkItem>(
            new BoundedChannelOptions(capacity)
            {
                FullMode = BoundedChannelFullMode.Wait,
                SingleReader = true,
            });
    }

    public void Enqueue(string name, Func<IServiceProvider, CancellationToken, Task> work)
    {
        if (!_items.Writer.TryWrite(new DeferredWorkItem(name, work)))
        {
            _logger.LogError(
                "Deferred work {Work} was DROPPED — the queue is at its capacity of {Capacity}. "
                + "The caller was answered normally and does not know.",
                name,
                _capacity);
        }
    }

    /// <remarks>
    /// This loop has no CADENCE, which is why it carries no <c>PeriodicWorker</c> heartbeat: it blocks on
    /// the channel, and an hour of silence is a healthy idle queue rather than a dead one — the very
    /// distinction a staleness threshold is built to make, and the one it cannot make here. The liveness
    /// question the heartbeat guard asks is still real, though, and sharper than for a timer worker: if
    /// this loop ends, every door goes on enqueuing into a channel nobody reads and goes on answering
    /// normally, because answering normally is what these doors do when a send fails. So the loop reports
    /// its own death instead, which is the one moment worth a signal.
    /// </remarks>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await DrainAsync(stoppingToken).ConfigureAwait(false);

            if (!stoppingToken.IsCancellationRequested)
            {
                _logger.LogCritical(
                    "The deferred work drain STOPPED without a shutdown having been requested. Every "
                    + "queued mail and code from this point on is silently discarded, and no door will "
                    + "report it. The process must be restarted.");
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            _logger.LogCritical(
                ex,
                "The deferred work drain FAULTED. Every queued mail and code from this point on is "
                + "silently discarded, and no door will report it. The process must be restarted.");
            throw;
        }
    }

    private async Task DrainAsync(CancellationToken stoppingToken)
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

                // CancellationToken.None, deliberately, rather than `stoppingToken`: the loop stops
                // READING on shutdown, but an item already in flight has usually already spent its cost —
                // a token minted, an SMTP connection open — and cancelling it mid-send is exactly how a
                // person who was told "sent" receives nothing. The host's own ShutdownTimeout bounds how
                // long an item can hold a stop, which is the right place for that limit rather than here.
                await item.Work(scope.ServiceProvider, CancellationToken.None).ConfigureAwait(false);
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
