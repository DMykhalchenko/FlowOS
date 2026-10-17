// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

// DEC-236 item 3 / #7384 — an in-person class becomes online, as a part of cancelling the hall rental it sits in (the operation that calls it is
// composed in Web, #7389). The link and the owner's weekly online quota are checked BEFORE anything is written; the quota is the one every online
// class lives under (DEC-222), counted for the week of the START, and Pro has none. The edit form keeps its locked format: this is not a general
// change of format.
//
// Authorised as SetSlotMeetingLink is, by the slot's OWNER: the practitioner who owns it, or the studio that does. The same answer for «no such
// slot» and «not yours».
public sealed record MoveSlotOnlineCommand(
    ScheduleSlotId SlotId,
    string MeetingLink,
    TenantId? TenantId = null,
    PlatformActorId? RequestingActorId = null);

public sealed class MoveSlotOnlineHandler
{
    private readonly IScheduleSlotRepository _repository;
    private readonly IPlanQuotaQuery? _quota;
    private readonly IScheduleTimeZone? _zone;
    private readonly TimeProvider _clock;

    public MoveSlotOnlineHandler(
        IScheduleSlotRepository repository, IPlanQuotaQuery? quota = null, IScheduleTimeZone? zone = null, TimeProvider? clock = null)
    {
        _repository = repository;
        _quota = quota;
        _zone = zone;
        _clock = clock ?? TimeProvider.System;
    }

    // Several of one owner's classes at once, for the operation that cancels a rental (#7389): ONE choice for every class, and the quota asked about ALL of
    // their weeks together BEFORE the first is changed — asking per class would let the first move and the second be refused, leaving the rental half
    // done. A class already moved with this very link is skipped (it is already counted, and a retry must not be refused by its own place); one that
    // cannot be moved at all (cancelled, started, online with another link) is refused by the aggregate, before the save, so nothing is written.
    public async Task<IReadOnlyList<ScheduleSlotDto>> HandleManyAsync(
        IReadOnlyCollection<ScheduleSlotId> slotIds, string meetingLink, TenantId? tenantId, PlatformActorId? requestingActorId, CancellationToken cancellationToken)
    {
        var slots = new List<Domain.Entities.ScheduleSlot>();
        foreach (var id in slotIds.Distinct())
            slots.Add(await FindOwnedAsync(id, tenantId, requestingActorId, cancellationToken).ConfigureAwait(false));

        var link = MeetingLink.Create(meetingLink);
        var toMove = slots
            .Where(s => !(s.Format == ClassFormat.Online && s.MeetingLink == link))
            .ToList();

        if (toMove.Count > 0)
        {
            var owner = toMove[0].Owner;
            if (toMove.Any(s => s.Owner != owner))
                throw new InvalidOperationException("schedule.slot_not_found");

            await OnlineClassQuota
                .EnsureWithinAsync(
                    _quota, _repository, _zone?.Zone ?? TimeZoneInfo.Utc,
                    owner.Kind == SlotOwnerKind.Studio ? new TenantId(owner.Id) : null,
                    owner.Kind == SlotOwnerKind.Practitioner ? new PlatformActorId(owner.Id) : null,
                    [.. toMove.Select(s => s.TimeRange?.StartUtc ?? throw new InvalidOperationException("schedule.slot_time_required"))],
                    cancellationToken)
                .ConfigureAwait(false);
        }

        var now = _clock.GetUtcNow();
        foreach (var slot in toMove)
            slot.MoveOnline(meetingLink, now);

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return [.. slots.Select(ScheduleSlotDto.From)];
    }

    private async Task<Domain.Entities.ScheduleSlot> FindOwnedAsync(
        ScheduleSlotId slotId, TenantId? tenantId, PlatformActorId? requestingActorId, CancellationToken cancellationToken)
    {
        var slot = await _repository.FindByIdAsync(slotId, cancellationToken).ConfigureAwait(false);

        var yours = slot is not null && slot.Owner.Kind switch
        {
            SlotOwnerKind.Practitioner => requestingActorId is { } actor && slot.Owner.Id == actor.Value,
            SlotOwnerKind.Studio => tenantId is { } tenant && slot.Owner.Id == tenant.Value,
            _ => false,
        };

        return slot is not null && yours ? slot : throw new InvalidOperationException("schedule.slot_not_found");
    }

    public async Task<ScheduleSlotDto> HandleAsync(MoveSlotOnlineCommand command, CancellationToken cancellationToken)
    {
        var slot = await _repository.FindByIdAsync(command.SlotId, cancellationToken).ConfigureAwait(false);

        var yours = slot is not null && slot.Owner.Kind switch
        {
            SlotOwnerKind.Practitioner => command.RequestingActorId is { } actor && slot.Owner.Id == actor.Value,
            SlotOwnerKind.Studio => command.TenantId is { } tenant && slot.Owner.Id == tenant.Value,
            _ => false,
        };

        if (slot is null || !yours)
            throw new InvalidOperationException("schedule.slot_not_found");

        // The link is validated here as well as in the aggregate, so a bad one is refused before the quota is even asked.
        var link = MeetingLink.Create(command.MeetingLink);

        // A repeat on a class already moved with this very link is the success of a retry: it is already counted, and must not be refused by a quota
        // it is itself using.
        var alreadyMoved = slot.Format == ClassFormat.Online && slot.MeetingLink == link;

        if (!alreadyMoved && slot.Format == ClassFormat.InPerson && slot.Status != ScheduleSlotStatus.Cancelled && slot.TimeRange is { } range)
        {
            await OnlineClassQuota
                .EnsureWithinAsync(
                    _quota, _repository, _zone?.Zone ?? TimeZoneInfo.Utc,
                    slot.Owner.Kind == SlotOwnerKind.Studio ? new TenantId(slot.Owner.Id) : null,
                    slot.Owner.Kind == SlotOwnerKind.Practitioner ? new PlatformActorId(slot.Owner.Id) : null,
                    [range.StartUtc], cancellationToken)
                .ConfigureAwait(false);
        }

        slot.MoveOnline(command.MeetingLink, _clock.GetUtcNow());
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return ScheduleSlotDto.From(slot);
    }
}
