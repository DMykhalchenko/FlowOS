using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

file sealed class FakeTenantTrialPolicyRepository : ITenantTrialPolicyRepository
{
    private readonly List<TenantTrialPolicy> _store = [];
    public int Count => _store.Count;

    public Task<TenantTrialPolicy?> FindByTenantAsync(TenantId tenantId, CancellationToken ct)
        => Task.FromResult(_store.FirstOrDefault(p => p.TenantId == tenantId));
    public Task AddAsync(TenantTrialPolicy policy, CancellationToken ct) { _store.Add(policy); return Task.CompletedTask; }
    public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
}

// #3239 (Epic #3237) — the trial-class policy: default Disabled (a studio that never set it offers no trial),
// upsert on set, update-in-place on re-set (no duplicate rows). Mirrors the sibling TenantPaymentPolicy.
public sealed class TenantTrialPolicyApplicationTests
{
    private static readonly TenantId Tenant = TenantId.New();

    [Fact]
    public async Task Get_NoRow_DefaultsToDisabled()
    {
        var repo = new FakeTenantTrialPolicyRepository();

        var result = await new GetTrialClassPolicyQueryHandler(repo)
            .HandleAsync(new GetTrialClassPolicyQuery(Tenant), CancellationToken.None);

        Assert.Equal(TrialClassPolicyResult.Disabled, result);
        Assert.False(result.Enabled);
    }

    [Fact]
    public async Task Set_NoRow_CreatesIt()
    {
        var repo = new FakeTenantTrialPolicyRepository();

        await new SetTrialClassPolicyHandler(repo)
            .HandleAsync(new SetTrialClassPolicyCommand(Tenant, Enabled: true, TrialPricingMode.Free, DiscountedPriceKopecks: null), CancellationToken.None);

        Assert.Equal(1, repo.Count);
        var result = await Read(repo);
        Assert.True(result.Enabled);
        Assert.Equal(TrialPricingMode.Free, result.Mode);
    }

    [Fact]
    public async Task Set_ExistingRow_UpdatesInPlace_NoDuplicate()
    {
        var repo = new FakeTenantTrialPolicyRepository();
        var set = new SetTrialClassPolicyHandler(repo);

        await set.HandleAsync(new SetTrialClassPolicyCommand(Tenant, Enabled: true, TrialPricingMode.Free, DiscountedPriceKopecks: null), CancellationToken.None);
        await set.HandleAsync(new SetTrialClassPolicyCommand(Tenant, Enabled: true, TrialPricingMode.Discounted, DiscountedPriceKopecks: 15000), CancellationToken.None);

        Assert.Equal(1, repo.Count);
        var result = await Read(repo);
        Assert.Equal(TrialPricingMode.Discounted, result.Mode);
        Assert.Equal(15000, result.DiscountedPriceKopecks);
    }

    private static Task<TrialClassPolicyResult> Read(ITenantTrialPolicyRepository repo)
        => new GetTrialClassPolicyQueryHandler(repo).HandleAsync(new GetTrialClassPolicyQuery(Tenant), CancellationToken.None);
}
