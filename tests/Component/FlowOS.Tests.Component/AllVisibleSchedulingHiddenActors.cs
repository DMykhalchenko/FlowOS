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
