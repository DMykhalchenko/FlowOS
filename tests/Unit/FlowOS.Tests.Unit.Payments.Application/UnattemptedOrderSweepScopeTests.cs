using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

// #3991 — the configuration half of scoping the sweep. What the SQL filter actually selects is exercised
// against a real database in UnattemptedOrderSweepTests, because that is where the filter lives; what
// belongs here is the half a fake repository can prove: that the prefixes reach the query at all, and that
// an unconfigured sweep REFUSES instead of quietly selecting nothing.
public sealed class UnattemptedOrderSweepScopeTests
{
    private static readonly DateTimeOffset Now = new(2026, 8, 12, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task TheConfiguredPrefixes_ReachTheQuery()
    {
        var orders = new RecordingOrderRepository();
        var handler = new LapseUnattemptedOrdersHandler(orders);

        await handler.HandleAsync(
            new LapseUnattemptedOrdersCommand(Now, TimeSpan.FromHours(24), ["membership-purchase-"]),
            CancellationToken.None);

        Assert.Equal(["membership-purchase-"], orders.LastSubjectPrefixes);
    }

    // An empty list must not read as "sweep everything" NOR as a quiet no-op. A no-op is the dangerous one:
    // every tick would return zero and log nothing, which is exactly what a healthy platform looks like, so
    // a misconfiguration would survive indefinitely with the sweep switched off.
    [Fact]
    public async Task AnUnconfiguredSweep_RefusesInsteadOfSweepingNothing()
    {
        var orders = new RecordingOrderRepository();
        var handler = new LapseUnattemptedOrdersHandler(orders);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new LapseUnattemptedOrdersCommand(Now, TimeSpan.FromHours(24), []), CancellationToken.None));

        Assert.Equal("payments.unattempted_sweep_unconfigured", error.Message);
        Assert.Null(orders.LastSubjectPrefixes);
    }

    // The handler guards the blank case too, not only the empty one. Every caller in these tests builds the
    // command directly, so "the options type already checked it" is not true of this path — and a blank
    // prefix is the worse half: it reads as configured while selecting every order in the platform.
    [Fact]
    public async Task ABlankPrefix_IsRefusedByTheHandlerToo()
    {
        var orders = new RecordingOrderRepository();
        var handler = new LapseUnattemptedOrdersHandler(orders);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new LapseUnattemptedOrdersCommand(Now, TimeSpan.FromHours(24), [""]), CancellationToken.None));

        Assert.Equal("payments.unattempted_sweep_prefix_blank", error.Message);
        Assert.Null(orders.LastSubjectPrefixes);
    }

    [Fact]
    public void Options_RefuseAnEmptyPrefixList()
        => Assert.Equal(
            "payments.unattempted_sweep_unconfigured",
            Assert.Throws<InvalidOperationException>(() => new UnattemptedOrderSweepOptions([])).Message);

    // "" is a prefix of every string, so a single blank entry silently restores the platform-wide sweep
    // this type exists to end — and it would read as configured.
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Options_RefuseABlankPrefix(string blank)
        => Assert.Equal(
            "payments.unattempted_sweep_prefix_blank",
            Assert.Throws<InvalidOperationException>(
                () => new UnattemptedOrderSweepOptions(["membership-purchase-", blank])).Message);

    [Fact]
    public void Options_AcceptARealPrefixList()
        => Assert.Equal(
            ["membership-purchase-"],
            new UnattemptedOrderSweepOptions(["membership-purchase-"]).AnnouncedSubjectPrefixes);
}

file sealed class RecordingOrderRepository : IOrderRepository
{
    public Task<OrderBalanceCounts> CountOutstandingAsync(TenantId tenantId, CancellationToken ct) => Task.FromResult(default(OrderBalanceCounts));

    public IReadOnlyList<string>? LastSubjectPrefixes { get; private set; }

    public Task<IReadOnlyList<Order>> GetUnattemptedAsync(
        DateTimeOffset createdBefore, IReadOnlyList<string> subjectPrefixes, int take, CancellationToken ct)
    {
        LastSubjectPrefixes = subjectPrefixes;
        return Task.FromResult<IReadOnlyList<Order>>([]);
    }

    public Task<Order?> FindAsync(OrderId id, TenantId tenantId, CancellationToken ct)
        => Task.FromResult<Order?>(null);
    public Task<Order?> FindBySubjectRefAsync(TenantId tenantId, string subjectRef, CancellationToken ct)
        => Task.FromResult<Order?>(null);
    public Task<IReadOnlyList<Order>> GetByTenantInWindowAsync(
        TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Order>>([]);
    public Task<IReadOnlyList<Order>> GetByTenantAsync(TenantId tenantId, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Order>>([]);
    public Task<IReadOnlyList<Order>> GetByClientAsync(PaymentClientId clientId, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Order>>([]);
    public Task<IReadOnlyList<Order>> GetByPayeeInWindowAsync(ConnectionOwner payee, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Order>>([]);
    public Task<IReadOnlyList<Order>> GetByPayeeAsync(ConnectionOwner payee, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Order>>([]);
    public Task AddAsync(Order order, CancellationToken ct) => Task.CompletedTask;
    public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
}
