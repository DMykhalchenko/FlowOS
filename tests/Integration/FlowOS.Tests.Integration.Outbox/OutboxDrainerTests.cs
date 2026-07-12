using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

// ADR-0015 / #2550 — the drain. Written against OutboxDrainer rather than the BackgroundService that
// ticks it: a worker you can only observe by waiting for a timer is a worker whose behaviour nobody
// actually asserts.
public sealed class OutboxDrainerTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly DomainEventOutboxInterceptor _interceptor = new(TimeProvider.System);

    public OutboxDrainerTests()
    {
        _connection = new SqliteConnection("Filename=:memory:");
        _connection.Open();

        using var owner = new OutboxOwnerContext(new DbContextOptionsBuilder<OutboxOwnerContext>()
            .UseSqlite(_connection).Options);
        Create(owner);
    }

    public void Dispose() => _connection.Dispose();

    private static void Create(DbContext ctx) =>
        ctx.Database.GetService<IRelationalDatabaseCreator>().CreateTables();

    private sealed class OutboxOwnerContext : DbContext
    {
        public OutboxOwnerContext(DbContextOptions<OutboxOwnerContext> options) : base(options) { }

        protected override void OnModelCreating(ModelBuilder builder)
        {
            base.OnModelCreating(builder);
            builder.AddOutbox(ownsMigration: true);
        }
    }

    private CrmDbContext NewCrm(bool create = false)
    {
        var ctx = new CrmDbContext(new DbContextOptionsBuilder<CrmDbContext>()
            .UseSqlite(_connection).AddInterceptors(_interceptor).Options);
        if (create)
        {
            Create(ctx);
        }

        return ctx;
    }

    private OutboxDbContext NewLog() =>
        new(new DbContextOptionsBuilder<OutboxDbContext>().UseSqlite(_connection).Options);

    private OutboxDrainer NewDrainer(OutboxDbContext log, params IOutboxEventHandler[] handlers) =>
        new(log, handlers, TimeProvider.System, NullLogger<OutboxDrainer>.Instance);

    private sealed class RecordingHandler : IOutboxEventHandler
    {
        private readonly Func<OutboxMessage, Task>? _onHandle;

        public RecordingHandler(string eventType, Func<OutboxMessage, Task>? onHandle = null)
        {
            EventType = eventType;
            _onHandle = onHandle;
        }

        public string EventType { get; }
        public List<long> Seen { get; } = [];

        public Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
        {
            Seen.Add(message.Sequence);
            return _onHandle?.Invoke(message) ?? Task.CompletedTask;
        }
    }

    private const string ClientCreated = "FlowOS.Modules.CRM.Domain.Events.ClientCreated";
    private const string ClientInactivated = "FlowOS.Modules.CRM.Domain.Events.ClientInactivated";

    private async Task<Client> SeedClientAsync()
    {
        await using var db = NewCrm(create: true);
        var client = Client.Create(new TenantId(Guid.NewGuid()), "Ніна", "Д", "nina@example.com", gdprConsentGiven: true);
        db.Clients.Add(client);
        await db.SaveChangesAsync();
        return client;
    }

    [Fact]
    public async Task ASubscribedEvent_ReachesItsHandler_AndIsStampedHandled()
    {
        await SeedClientAsync();

        await using var log = NewLog();
        var handler = new RecordingHandler(ClientCreated);

        var handled = await NewDrainer(log, handler).DrainAsync(100, CancellationToken.None);

        Assert.Equal(1, handled);
        Assert.Single(handler.Seen);
        Assert.All(await log.Messages.ToListAsync(), m => Assert.NotNull(m.HandledAtUtc));
    }

    // The drain's contract is "what happened, in the order it became true". Two events about one
    // aggregate reaching a handler backwards would let a projection apply an inactivation before the
    // creation it belongs to.
    [Fact]
    public async Task EventsAboutOneAggregate_ReachTheHandlerInCommitOrder()
    {
        var client = await SeedClientAsync();

        await using (var db = NewCrm())
        {
            db.Clients.Attach(client);
            client.Inactivate();
            await db.SaveChangesAsync();
        }

        await using var log = NewLog();
        var created = new RecordingHandler(ClientCreated);
        var inactivated = new RecordingHandler(ClientInactivated);

        await NewDrainer(log, created, inactivated).DrainAsync(100, CancellationToken.None);

        Assert.Single(created.Seen);
        Assert.Single(inactivated.Seen);
        Assert.True(created.Seen[0] < inactivated.Seen[0]);
    }

    // Delivery is at-least-once BY CONSTRUCTION — the worker can die after the handler did its work
    // and before the row is stamped. This is not a flaw to be engineered away; it is the contract, so
    // the test states it: a replayed event is handed to the handler AGAIN, and the handler is the one
    // that must be idempotent.
    [Fact]
    public async Task AnEventHandledButNotStamped_IsHandedToTheHandlerAgain()
    {
        await SeedClientAsync();

        await using var log = NewLog();
        var handler = new RecordingHandler(ClientCreated);

        await NewDrainer(log, handler).DrainAsync(100, CancellationToken.None);

        // Simulate the crash: the work was done, the stamp never landed.
        foreach (var m in await log.Messages.ToListAsync())
        {
            log.Entry(m).Property(nameof(OutboxMessage.HandledAtUtc)).CurrentValue = null;
        }

        await log.SaveChangesAsync();

        await using var second = NewLog();
        var replayed = new RecordingHandler(ClientCreated);
        await NewDrainer(second, replayed).DrainAsync(100, CancellationToken.None);

        Assert.Single(replayed.Seen);
    }

    // A handler that keeps throwing must not stall the log, and must not be quietly forgotten either.
    // "Marked handled" would be the worst outcome: the system would believe a message was delivered
    // that never was — the exact lie ADR-0015 exists to end.
    [Fact]
    public async Task AFailingHandler_StopsRetryingAfterMaxAttempts_AndTheEventIsNeverClaimedDelivered()
    {
        await SeedClientAsync();

        var boom = new RecordingHandler(ClientCreated, _ => throw new InvalidOperationException("boom"));

        for (var i = 0; i < OutboxDrainer.MaxAttempts + 2; i++)
        {
            await using var log = NewLog();
            await NewDrainer(log, boom).DrainAsync(100, CancellationToken.None);
        }

        await using var final = NewLog();
        var message = Assert.Single(await final.Messages.ToListAsync());

        Assert.Null(message.HandledAtUtc);                        // never claimed as delivered
        Assert.Equal(OutboxDrainer.MaxAttempts, message.Attempts);  // and it stopped retrying
        Assert.Equal("boom", message.LastError);                  // with the reason on the row
        Assert.Equal(OutboxDrainer.MaxAttempts, boom.Seen.Count);
    }

    // Most of the 108 event types have no subscriber today. Such a row must not wedge the drain: it is
    // read in commit order, so unsubscribed events left unhandled would refill every batch forever and
    // the drain would never reach a row anyone wants.
    [Fact]
    public async Task AnEventNobodySubscribesTo_DoesNotBlockTheOnesSomebodyDoes()
    {
        var client = await SeedClientAsync();  // ClientCreated — nobody will subscribe to it here

        await using (var db = NewCrm())
        {
            db.Clients.Attach(client);
            client.Inactivate();
            await db.SaveChangesAsync();
        }

        await using var log = NewLog();
        var wanted = new RecordingHandler(ClientInactivated);

        await NewDrainer(log, wanted).DrainAsync(100, CancellationToken.None);

        Assert.Single(wanted.Seen);
        Assert.All(await log.Messages.ToListAsync(), m => Assert.NotNull(m.HandledAtUtc));
    }
}
