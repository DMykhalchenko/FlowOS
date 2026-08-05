using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

file sealed class FakeTenantPaymentPolicyRepository : ITenantPaymentPolicyRepository
{
    private readonly List<TenantPaymentPolicy> _store = [];
    public int Count => _store.Count;

    public Task<TenantPaymentPolicy?> FindByTenantAsync(TenantId tenantId, CancellationToken ct)
        => Task.FromResult(_store.FirstOrDefault(p => p.TenantId == tenantId));
    public Task AddAsync(TenantPaymentPolicy policy, CancellationToken ct) { _store.Add(policy); return Task.CompletedTask; }
    public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
}

// #2949 — the studio booking payment-timing policy: default Off (unchanged behaviour for a studio that
// never set it), upsert on set, update-in-place on re-set (no duplicate rows).
public sealed class PaymentTimingPolicyApplicationTests
{
    private static readonly TenantId Tenant = TenantId.New();

    [Fact]
    public async Task Get_NoRow_DefaultsToOff()
    {
        var repo = new FakeTenantPaymentPolicyRepository();

        var policy = await new GetPaymentTimingPolicyQueryHandler(repo)
            .HandleAsync(new GetPaymentTimingPolicyQuery(Tenant), CancellationToken.None);

        Assert.Equal(PaymentTimingPolicy.Off, policy);
    }

    [Fact]
    public async Task Set_NoRow_CreatesIt()
    {
        var repo = new FakeTenantPaymentPolicyRepository();

        await new SetPaymentTimingPolicyHandler(repo)
            .HandleAsync(new SetPaymentTimingPolicyCommand(Tenant, PaymentTimingPolicy.Required), CancellationToken.None);

        Assert.Equal(1, repo.Count);
        Assert.Equal(PaymentTimingPolicy.Required, await Read(repo));
    }

    [Fact]
    public async Task Set_ExistingRow_UpdatesInPlace_NoDuplicate()
    {
        var repo = new FakeTenantPaymentPolicyRepository();
        var set = new SetPaymentTimingPolicyHandler(repo);

        await set.HandleAsync(new SetPaymentTimingPolicyCommand(Tenant, PaymentTimingPolicy.Optional), CancellationToken.None);
        await set.HandleAsync(new SetPaymentTimingPolicyCommand(Tenant, PaymentTimingPolicy.Required), CancellationToken.None);

        Assert.Equal(1, repo.Count);
        Assert.Equal(PaymentTimingPolicy.Required, await Read(repo));
    }

    private static Task<PaymentTimingPolicy> Read(ITenantPaymentPolicyRepository repo)
        => new GetPaymentTimingPolicyQueryHandler(repo).HandleAsync(new GetPaymentTimingPolicyQuery(Tenant), CancellationToken.None);
}

// #3639 — the payment-expiry seat policy: a second, independent field on the same aggregate. Default
// ReleaseOnExpiry (owner ruling 2026-08-05), not Off — a studio that never touches this setting still
// gets the seat released once it opts into Required prepay, because the alternative (silently holding
// a seat forever) is the bug this field exists to fix.
public sealed class PaymentExpirySeatPolicyApplicationTests
{
    private static readonly TenantId Tenant = TenantId.New();

    [Fact]
    public async Task Get_NoRow_DefaultsToReleaseOnExpiry()
    {
        var repo = new FakeTenantPaymentPolicyRepository();

        var policy = await new GetPaymentExpirySeatPolicyQueryHandler(repo)
            .HandleAsync(new GetPaymentExpirySeatPolicyQuery(Tenant), CancellationToken.None);

        Assert.Equal(PaymentExpirySeatPolicy.ReleaseOnExpiry, policy);
    }

    [Fact]
    public async Task Set_NoRow_CreatesIt()
    {
        var repo = new FakeTenantPaymentPolicyRepository();

        await new SetPaymentExpirySeatPolicyHandler(repo)
            .HandleAsync(new SetPaymentExpirySeatPolicyCommand(Tenant, PaymentExpirySeatPolicy.HoldUntilClassStart), CancellationToken.None);

        Assert.Equal(1, repo.Count);
        Assert.Equal(PaymentExpirySeatPolicy.HoldUntilClassStart, await Read(repo));
    }

    [Fact]
    public async Task Set_ExistingRow_UpdatesInPlace_NoDuplicate()
    {
        var repo = new FakeTenantPaymentPolicyRepository();
        var set = new SetPaymentExpirySeatPolicyHandler(repo);

        await set.HandleAsync(new SetPaymentExpirySeatPolicyCommand(Tenant, PaymentExpirySeatPolicy.NotifyHostOnly), CancellationToken.None);
        await set.HandleAsync(new SetPaymentExpirySeatPolicyCommand(Tenant, PaymentExpirySeatPolicy.ReleaseOnExpiry), CancellationToken.None);

        Assert.Equal(1, repo.Count);
        Assert.Equal(PaymentExpirySeatPolicy.ReleaseOnExpiry, await Read(repo));
    }

    // Setting one field must not disturb the other's independent default — they live on the same row
    // but answer unrelated questions (owner ruling: ExpirySeatPolicy is meaningless outside Required).
    [Fact]
    public async Task SettingSeatPolicy_LeavesTimingPolicyAtItsOwnDefault()
    {
        var repo = new FakeTenantPaymentPolicyRepository();

        await new SetPaymentExpirySeatPolicyHandler(repo)
            .HandleAsync(new SetPaymentExpirySeatPolicyCommand(Tenant, PaymentExpirySeatPolicy.HoldUntilClassStart), CancellationToken.None);

        var timing = await new GetPaymentTimingPolicyQueryHandler(repo)
            .HandleAsync(new GetPaymentTimingPolicyQuery(Tenant), CancellationToken.None);
        Assert.Equal(PaymentTimingPolicy.Off, timing);
    }

    private static Task<PaymentExpirySeatPolicy> Read(ITenantPaymentPolicyRepository repo)
        => new GetPaymentExpirySeatPolicyQueryHandler(repo).HandleAsync(new GetPaymentExpirySeatPolicyQuery(Tenant), CancellationToken.None);
}
