// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Practitioner.Application.Hiding;

namespace FlowOS.Tests.Unit.Practitioner.Application;

/// <summary>The Practitioner hiding projection of a world where nobody is hidden and the projection is seeded — the state these tests were written in (#9975).</summary>
internal sealed class AllVisibleHiddenActors : IPractitionerHiddenActors
{
    public Task<HiddenActorSet> GetAsync(int minimumLevel, CancellationToken cancellationToken) =>
        Task.FromResult(new HiddenActorSet(true, []));
}
