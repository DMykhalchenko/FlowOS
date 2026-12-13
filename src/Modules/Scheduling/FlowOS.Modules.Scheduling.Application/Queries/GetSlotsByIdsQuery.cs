// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Queries;

// Resolve a known set of slots in one round-trip (#2517). Feed cells projecting another module's rows hold
// a SlotId and no class title — the owning module cannot join to Scheduling (a cross-module reference), so
// the Web layer composes the two reads instead (#1904). Ids not found in this tenant are simply absent;
// the caller decides what an unresolvable slot looks like.
public sealed record GetSlotsByIdsQuery(TenantId TenantId, IReadOnlyCollection<Guid> SlotIds);

public sealed class GetSlotsByIdsQueryHandler
{
    private readonly IScheduleSlotRepository _repository;

    public GetSlotsByIdsQueryHandler(IScheduleSlotRepository repository) => _repository = repository;

    public async Task<IReadOnlyList<FeedSlotDto>> HandleAsync(GetSlotsByIdsQuery query, CancellationToken cancellationToken)
    {
        var ids = query.SlotIds.Distinct().Select(id => new ScheduleSlotId(id)).ToList();
        var slots = await _repository.GetByIdsAsync(query.TenantId, ids, cancellationToken).ConfigureAwait(false);

        // #7306 — a draft with no time yet is not a feed row; the ones that have a time are listed like any other.
        return slots
            .Where(s => s.TimeRange is not null)
            .Select(s => new FeedSlotDto(
                s.Id.Value, s.Title, s.ScheduledRange.StartUtc, s.ScheduledRange.EndUtc, s.TenantId?.Value,
                InstructorDisplayName: string.Empty, s.Capacity ?? 0, s.HallId?.Value,
                Discipline: s.Discipline, EventType: s.EventType.ToString(), Format: s.Format.ToString(),
                OriginalStart: s.OriginalStart, ResumeAtUtc: s.ResumeAtUtc, Status: s.Status.ToString(), LeaderReplaced: s.LeaderReplaced, Confidential: s.IsConfidential,
                PractitionerOwnerActorId: s.Owner.Kind == SlotOwnerKind.Practitioner ? s.Owner.Id : null,
                    SecondDiscipline: SlotSecondDiscipline.Of(s)))
            .ToList();
    }
}
