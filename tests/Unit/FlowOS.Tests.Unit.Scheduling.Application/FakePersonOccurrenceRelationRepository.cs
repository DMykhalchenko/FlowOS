using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Tests.Unit.Scheduling.Application;

internal sealed class FakePersonOccurrenceRelationRepository : IPersonOccurrenceRelationRepository
{
    private readonly Dictionary<(PlatformActorId, ScheduleSlotId), PersonOccurrenceRelation> _rows = [];

    public Dictionary<ScheduleSlotId, DateTimeOffset> SlotStarts { get; } = [];

    public Dictionary<StudioInstructorId, List<ScheduleSlotId>> ComingLedBy { get; } = [];

    public IReadOnlyCollection<PersonOccurrenceRelation> Rows => _rows.Values;

    public Task<PersonOccurrenceRelation?> FindAsync(PlatformActorId actorId, ScheduleSlotId slotId, CancellationToken cancellationToken)
        => Task.FromResult(_rows.GetValueOrDefault((actorId, slotId)));

    public Task<bool> TryAddAsync(PersonOccurrenceRelation relation, CancellationToken cancellationToken)
        => Task.FromResult(_rows.TryAdd((relation.ActorId, relation.SlotId), relation));

    public Task<IReadOnlyList<PersonOccurrenceRelation>> ListBySlotAsync(ScheduleSlotId slotId, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<PersonOccurrenceRelation>>(_rows.Values.Where(r => r.SlotId == slotId).ToList());

    public Task<IReadOnlyList<PersonOccurrenceRelation>> ListByActorAndPeriodAsync(PlatformActorId actorId, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<PersonOccurrenceRelation>>(_rows.Values.Where(r => r.ActorId == actorId && r.StartUtc >= fromUtc && r.StartUtc < toUtc).OrderBy(r => r.StartUtc).ToList());

    public Task<IReadOnlyList<PersonOccurrenceRelation>> ListByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<PersonOccurrenceRelation>>(_rows.Values.Where(r => r.ActorId == actorId).ToList());

    public Task<IReadOnlyList<ScheduleSlotId>> ListComingSlotIdsLedByAsync(StudioInstructorId instructorId, DateTimeOffset fromUtc, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<ScheduleSlotId>>(ComingLedBy.GetValueOrDefault(instructorId) ?? []);

    public void Remove(PersonOccurrenceRelation relation) => _rows.Remove((relation.ActorId, relation.SlotId));

    public Task<DateTimeOffset?> GetSlotStartUtcAsync(ScheduleSlotId slotId, CancellationToken cancellationToken)
        => Task.FromResult(SlotStarts.TryGetValue(slotId, out var start) ? start : (DateTimeOffset?)null);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
