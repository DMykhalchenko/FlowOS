// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Hiding;

namespace FlowOS.Tests.Unit.Practitioner.Application;

internal sealed class FakePractitionerHiddenActors : IPractitionerHiddenActors
{
    private readonly Dictionary<PlatformActorId, int> _levels = [];

    public bool Ready { get; set; } = true;

    public FakePractitionerHiddenActors Hide(PlatformActorId actor, int level)
    {
        _levels[actor] = level;
        return this;
    }

    public Task<HiddenActorSet> GetAsync(int minimumLevel, CancellationToken cancellationToken) =>
        Task.FromResult(Ready
            ? new HiddenActorSet(true, [.. _levels.Where(kv => kv.Value >= minimumLevel).Select(kv => kv.Key)])
            : HiddenActorSet.NotReady);
}
