// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Practitioner.Application.Hiding;

/// <summary>The read side: who this module's public surfaces must not show (DEC-139). Implemented over the module's own table.</summary>
public interface IPractitionerHiddenActors
{
    /// <summary>The actors at or above <paramref name="minimumLevel"/>, or <see cref="HiddenActorSet.NotReady"/> while the projection has not been seeded.</summary>
    Task<HiddenActorSet> GetAsync(int minimumLevel, CancellationToken cancellationToken);
}

/// <summary>The write side: applying one delivered event, and marking the replay done.</summary>
public interface IHiddenActorProjection
{
    Task ApplyAsync(PlatformActorId actorId, int level, long version, CancellationToken cancellationToken);

    Task MarkSeededAsync(CancellationToken cancellationToken);

    Task<bool> IsSeededAsync(CancellationToken cancellationToken);
}
