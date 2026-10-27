using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// Records WHO was asked, so a test can pin that the gate's subject is the slot's owner and never the caller.
// It is also the quota query (#7341): a subject with Pro has no limit, one without has `freeOnlineClassesPerWeek` (0 = none at all, the old
// «online is Pro-only»). The same flags decide both, so one fake keeps the two questions consistent.
internal sealed class FakeProEntitlementQuery(bool studioIsPro = false, bool actorIsPro = false, int freeOnlineClassesPerWeek = 0)
    : IProEntitlementQuery, IPlanQuotaQuery
{
    public int? NewStudioLimit(QuotaKind kind) => freeOnlineClassesPerWeek;

    public Task<int?> LimitAsync(TenantId tenant, QuotaKind kind, CancellationToken cancellationToken)
    {
        StudiosAsked.Add(tenant);
        return Task.FromResult<int?>(studioIsPro ? null : freeOnlineClassesPerWeek);
    }

    public Task<int?> LimitAsync(PlatformActorId actor, QuotaKind kind, CancellationToken cancellationToken)
    {
        ActorsAsked.Add(actor);
        return Task.FromResult<int?>(actorIsPro ? null : freeOnlineClassesPerWeek);
    }

    public List<TenantId> StudiosAsked { get; } = [];
    public List<PlatformActorId> ActorsAsked { get; } = [];

    public Task<bool> IsProAsync(TenantId tenant, CancellationToken cancellationToken)
    {
        StudiosAsked.Add(tenant);
        return Task.FromResult(studioIsPro);
    }

    public Task<bool> IsProAsync(PlatformActorId actor, CancellationToken cancellationToken)
    {
        ActorsAsked.Add(actor);
        return Task.FromResult(actorIsPro);
    }

    public Task<bool> IsAtLeastAsync(TenantId tenant, ProTier minimumTier, CancellationToken cancellationToken) =>
        Task.FromResult(studioIsPro);

    public Task<bool> IsAtLeastAsync(PlatformActorId actor, ProTier minimumTier, CancellationToken cancellationToken) =>
        Task.FromResult(actorIsPro);
}

internal sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now;
}
