using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FlowOS.Tests.Component;

// #10905 — every committed domain event leaves one log line (type, aggregate, id, tenant), written AFTER the commit: a trail that logs before it
// records events of a transaction that may roll back.
public sealed class DomainEventTrailTests
{
    private sealed record Paid(Guid Id);

    private sealed class Widget : IHasDomainEvents, ITenantOwned
    {
        private readonly List<object> _events = [];

        public Guid Id { get; init; } = Guid.NewGuid();

        public TenantId TenantId { get; init; }

        public IReadOnlyCollection<object> DomainEvents => _events;

        public void ClearDomainEvents() => _events.Clear();

        public void Raise(object domainEvent) => _events.Add(domainEvent);
    }

    private sealed class TrailDbContext(DbContextOptions<TrailDbContext> options) : DbContext(options)
    {
        public DbSet<Widget> Widgets => Set<Widget>();

        protected override void OnModelCreating(ModelBuilder builder)
        {
            builder.Entity<Widget>().HasKey(w => w.Id);
            builder.Entity<Widget>().Ignore(w => w.DomainEvents);
            builder.AddOutbox();
        }
    }

    private sealed class CapturingLogger : ILogger<DomainEventOutboxInterceptor>
    {
        public List<string> Lines { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Lines.Add(formatter(state, exception));
    }

    private static TrailDbContext Build(CapturingLogger logger) => new(
        new DbContextOptionsBuilder<TrailDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .AddInterceptors(new DomainEventOutboxInterceptor(TimeProvider.System, logger))
            .Options);

    [Fact]
    public async Task ACommittedEvent_IsLoggedOnceWithTypeAggregateIdAndTenant_AfterTheCommit()
    {
        var logger = new CapturingLogger();
        await using var db = Build(logger);
        var tenant = TenantId.New();
        var widget = new Widget { TenantId = tenant };
        widget.Raise(new Paid(widget.Id));
        db.Widgets.Add(widget);

        await db.SaveChangesAsync();

        var line = Assert.Single(logger.Lines);
        Assert.Contains("Paid", line, StringComparison.Ordinal);
        Assert.Contains("Widget", line, StringComparison.Ordinal);
        Assert.Contains(widget.Id.ToString(), line, StringComparison.Ordinal);
        Assert.Contains(tenant.Value.ToString(), line, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ASaveWithNoEvents_LogsNothing()
    {
        var logger = new CapturingLogger();
        await using var db = Build(logger);
        db.Widgets.Add(new Widget { TenantId = TenantId.New() });

        await db.SaveChangesAsync();

        Assert.Empty(logger.Lines);
    }

    // The control that can answer «no»: a save that never commits leaves no line, and the events it drained do not surface in a later save.
    [Fact]
    public async Task ASaveThatDoesNotCommit_LogsNothing_NorInTheNextSave()
    {
        var logger = new CapturingLogger();
        await using var db = Build(logger);
        var widget = new Widget { TenantId = TenantId.New() };
        widget.Raise(new Paid(widget.Id));
        db.Widgets.Add(widget);

        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => db.SaveChangesAsync(cancelled.Token));

        db.Widgets.Add(new Widget { TenantId = TenantId.New() });
        await db.SaveChangesAsync();

        Assert.Empty(logger.Lines);
    }
}
