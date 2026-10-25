// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

// #8266 c — the teacher reopens her «Чернетка» of a request and saves it again. The draft keeps its id, its owner and the studio asked: the studio is not a field of this command, so a
// revision can neither retarget the draft nor take it out of its tenant-less state (DEC-373). A draft that is not hers, that is not a request draft, that was already sent, or that does
// not exist answers the same «no such slot» (DiscardOwnDraftHandler's rule), so the command cannot be used to learn that someone else's draft exists. It raises nothing, so the studio
// sees nothing until «Надіслати студії».
public sealed record ReviseHostingRequestDraftCommand(
    ScheduleSlotId DraftId,
    PlatformActorId ActorId,
    string Title,
    DateTimeOffset? StartUtc,
    DateTimeOffset? EndUtc,
    int? Capacity,
    string? Discipline,
    long? PriceKopecks,
    string? Description,
    ClassFormat Format,
    string? MeetingLink,
    PaymentTerms? PaymentTerms);

public sealed class ReviseHostingRequestDraftHandler
{
    private readonly IScheduleSlotRepository _slots;

    public ReviseHostingRequestDraftHandler(IScheduleSlotRepository slots) => _slots = slots;

    public async Task HandleAsync(ReviseHostingRequestDraftCommand command, CancellationToken cancellationToken)
    {
        var slot = await _slots.FindByIdAsync(command.DraftId, cancellationToken).ConfigureAwait(false);
        if (slot is null
            || !slot.IsHostingRequestDraft
            || slot.Owner.Id != command.ActorId.Value
            || slot.Status != ScheduleSlotStatus.Draft
            || !slot.CreationPending)
            throw new InvalidOperationException("schedule.slot_not_found");

        if (command.StartUtc.HasValue != command.EndUtc.HasValue)
            throw new InvalidOperationException("schedule.slot_invalid_time_range");

        slot.ReviseHostingRequestDraft(
            command.Title,
            command.StartUtc is { } start && command.EndUtc is { } end ? new TimeRange(start, end) : null,
            command.Capacity,
            command.Discipline,
            command.PriceKopecks,
            command.Description,
            command.Format,
            command.MeetingLink,
            command.PaymentTerms);

        await _slots.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
