// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Queries;

// One leader the host may put in a class's place, as the sheet «Заміна викладача» lists them (board Subst): a TEACHER has an account and is asked, an instructor without
// one is assigned at once. `BusyFromUtc` is set when she cannot take THIS class — another class of the studio or her own calendar overlaps it — and the row is then inactive
// with the reason «зайнята о 19:00». Only this class is measured here; a series is refused whole by the command, the sheet shows that refusal.
// `IsYou` (#12607): the card is linked to the person looking — a host putting themselves in is assigned, not asked.
public sealed record SubstitutionCandidate(StudioInstructorId Id, string Name, bool IsTeacher, DateTimeOffset? BusyFromUtc, bool IsYou = false);

// What the host's sheet needs about a class that wants a replacement (DEC-255 D21-S1/S2): the class, whether it belongs to a series, the request still awaited, and the
// leaders — the one who now leads the class is not among them (D21-S2).
public sealed record SubstitutionOptionsDto(
    ScheduleSlotId SlotId,
    string Title,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    int? Capacity,
    bool InSeries,
    StudioInstructorId? CurrentLeaderId,
    SubstitutionRequestId? PendingRequestId,
    IReadOnlyList<SubstitutionCandidate> Candidates);

public sealed record GetSubstitutionOptionsQuery(TenantId TenantId, ScheduleSlotId SlotId, PlatformActorId? ViewerActorId = null);

public sealed class GetSubstitutionOptionsHandler
{
    private readonly IScheduleSlotRepository _slots;
    private readonly IStudioInstructorRepository _instructors;
    private readonly IPractitionerAvailabilityRepository _availability;
    private readonly ISubstitutionRequestRepository _requests;

    public GetSubstitutionOptionsHandler(
        IScheduleSlotRepository slots,
        IStudioInstructorRepository instructors,
        IPractitionerAvailabilityRepository availability,
        ISubstitutionRequestRepository requests)
    {
        _slots = slots;
        _instructors = instructors;
        _availability = availability;
        _requests = requests;
    }

    // Null for a class that is not the studio's, is gone, or has no time. An archived or anonymised instructor is not offered.
    public async Task<SubstitutionOptionsDto?> HandleAsync(GetSubstitutionOptionsQuery query, CancellationToken cancellationToken)
    {
        var slot = await _slots.FindAsync(query.SlotId, query.TenantId, cancellationToken).ConfigureAwait(false);
        if (slot is not { TimeRange: { } range })
            return null;

        var pending = await _requests.FindPendingForSlotAsync(query.TenantId, query.SlotId, cancellationToken).ConfigureAwait(false);
        var roster = await _instructors.GetByTenantAsync(query.TenantId, cancellationToken).ConfigureAwait(false);

        var candidates = new List<SubstitutionCandidate>();
        try
        {
            foreach (var instructor in roster.Where(i => !i.IsArchived && !i.IsAnonymised && i.Id != slot.InstructorId).OrderBy(i => i.DisplayName, StringComparer.CurrentCultureIgnoreCase))
            {
                var busy = await IsBusyAsync(slot, instructor, range, cancellationToken).ConfigureAwait(false);
                candidates.Add(new SubstitutionCandidate(instructor.Id, instructor.DisplayName, instructor.LinkedActorId is not null, busy ? range.StartUtc : null,
                    IsYou: query.ViewerActorId is { } viewer && instructor.LinkedActorId == viewer));
            }
        }
        finally
        {
            // This is a READ: the hall lock the availability check took is not wanted past it, and nothing here commits it.
            await _slots.ReleaseHallWindowLockAsync(CancellationToken.None).ConfigureAwait(false);
        }

        return new SubstitutionOptionsDto(slot.Id, slot.Title, range.StartUtc, range.EndUtc, slot.Capacity, slot.RecurrenceGroupId is not null, slot.InstructorId, pending?.Id, candidates);
    }

    // The same two refusals the command ends in (an overlapping class of the studio, the person's own calendar), asked beforehand so the sheet can say who is busy.
    private async Task<bool> IsBusyAsync(ScheduleSlot slot, StudioInstructor instructor, TimeRange range, CancellationToken cancellationToken)
    {
        try
        {
            await SlotAvailabilityGuard.EnsureAvailableAsync(_slots, slot.TenantId, range.StartUtc, range.EndUtc, slot.HallId, instructor.Id, slot.Id, cancellationToken).ConfigureAwait(false);
            await PractitionerAvailabilityGuard.EnsureAvailableAsync(_availability, instructor.LinkedActorId, range, cancellationToken).ConfigureAwait(false);
            return false;
        }
        catch (InvalidOperationException)
        {
            return true;
        }
    }
}
