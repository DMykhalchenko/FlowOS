// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Integrations;

namespace FlowOS.Tests.Unit.Practitioner.Application;

internal sealed class FakePractitionerCalendarBusyBlockRepository : IPractitionerCalendarBusyBlockRepository
{
    private readonly List<PractitionerCalendarBusyBlock> _store = [];
    public bool SaveChangesCalled { get; private set; }

    public IReadOnlyList<PractitionerCalendarBusyBlock> All => _store;

    public void Seed(PractitionerCalendarBusyBlock block) => _store.Add(block);

    public Task<IReadOnlyList<PractitionerCalendarBusyBlock>> GetByActorAndWindowAsync(
        PlatformActorId actorId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
        => Task.FromResult((IReadOnlyList<PractitionerCalendarBusyBlock>)_store
            .Where(b => b.ActorId == actorId && b.StartUtc < to && from < b.EndUtc)
            .ToList());

    public Task ReplaceWindowAsync(
        PractitionerIntegrationId practitionerIntegrationId, DateTimeOffset windowStart, DateTimeOffset windowEnd,
        IReadOnlyList<PractitionerCalendarBusyBlock> fresh, CancellationToken cancellationToken)
    {
        _store.RemoveAll(b =>
            b.PractitionerIntegrationId == practitionerIntegrationId && b.StartUtc >= windowStart && b.EndUtc <= windowEnd);
        _store.AddRange(fresh);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        SaveChangesCalled = true;
        return Task.CompletedTask;
    }
}
