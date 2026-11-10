using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Scheduling.Application.Hiding;

namespace FlowOS.Tests.Unit.Scheduling.Application;

/// <summary>The hiding projection of a world where nobody is hidden and the projection is seeded — the ordinary state the older tests were written in.</summary>
internal sealed class AllVisibleHiddenActors : ISchedulingHiddenActors
{
    public Task<HiddenActorSet> GetAsync(int minimumLevel, CancellationToken cancellationToken) =>
        Task.FromResult(new HiddenActorSet(true, []));
}

/// <summary>A projection holding exactly these actors at the Everywhere level, or not ready.</summary>
internal sealed class FixedHiddenActors : ISchedulingHiddenActors
{
    private readonly HiddenActorSet _set;

    public FixedHiddenActors(HiddenActorSet set) => _set = set;

    public Task<HiddenActorSet> GetAsync(int minimumLevel, CancellationToken cancellationToken) => Task.FromResult(_set);
}
