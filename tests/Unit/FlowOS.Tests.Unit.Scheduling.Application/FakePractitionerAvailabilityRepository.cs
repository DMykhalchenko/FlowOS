// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;

namespace FlowOS.Tests.Unit.Scheduling.Application;

internal sealed class FakePractitionerAvailabilityRepository : IPractitionerAvailabilityRepository
{
    private readonly List<PractitionerAvailability> _store = [];

    public Task<PractitionerAvailability?> GetByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        => Task.FromResult(_store.FirstOrDefault(a => a.ActorId == actorId));

    public void Add(PractitionerAvailability availability) => _store.Add(availability);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
