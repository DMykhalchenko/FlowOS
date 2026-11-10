// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Scheduling.Application.Hiding;

namespace FlowOS.Tests.Component;

/// <summary>The Scheduling hiding projection of a world where nobody is hidden and the projection is seeded — the state these harnesses were written in, now that the public schedule handlers ask it (#9975).</summary>
internal sealed class AllVisibleSchedulingHiddenActors : ISchedulingHiddenActors
{
    public Task<HiddenActorSet> GetAsync(int minimumLevel, CancellationToken cancellationToken) =>
        Task.FromResult(new HiddenActorSet(true, []));
}

/// <summary>The Scheduling hiding projection holding exactly these actors hidden everywhere, or not seeded at all (#9975).</summary>
internal sealed class FixedSchedulingHiddenActors : ISchedulingHiddenActors
{
    private readonly HiddenActorSet _set;

    public FixedSchedulingHiddenActors(HiddenActorSet set) => _set = set;

    public static FixedSchedulingHiddenActors Hiding(params FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId[] actors) => new(new HiddenActorSet(true, actors));

    public static FixedSchedulingHiddenActors NotSeeded { get; } = new(HiddenActorSet.NotReady);

    public Task<HiddenActorSet> GetAsync(int minimumLevel, CancellationToken cancellationToken) => Task.FromResult(_set);
}
