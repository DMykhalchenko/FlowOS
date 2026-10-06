using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// Records WHO was asked, so a test can pin that the gate's subject is the slot's owner and never the caller.
internal sealed class FakeProEntitlementQuery(bool studioIsPro = false, bool actorIsPro = false) : IProEntitlementQuery
{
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
