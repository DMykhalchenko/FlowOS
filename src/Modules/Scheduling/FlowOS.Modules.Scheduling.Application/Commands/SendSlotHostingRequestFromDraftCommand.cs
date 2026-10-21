// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

// D21-O3 — «Надіслати студії»: the teacher's draft of a request becomes the request the studio sees (Pending, «чекає підтвердження»). The draft is the
// teacher's own and nobody else's, so a draft that is not this requester's reads as not found — never as «someone else's». Sending files the request
// and consumes the draft in one unit of work; until then nothing about it exists for the studio (the draft raises no event and has no tenant).
// ELIGIBILITY (an Active StudioCollaboration and a linked instructor, DEC-254) is the caller's, as for SendSlotHostingRequestCommand.
public sealed record SendSlotHostingRequestFromDraftCommand(ScheduleSlotId DraftId, PlatformActorId RequesterActorId);

public sealed class SendSlotHostingRequestFromDraftHandler
{
    private readonly IScheduleSlotRepository _slots;
    private readonly ISlotHostingRequestRepository _requests;
    private readonly TimeProvider _clock;

    public SendSlotHostingRequestFromDraftHandler(IScheduleSlotRepository slots, ISlotHostingRequestRepository requests, TimeProvider clock)
    {
        _slots = slots;
        _requests = requests;
        _clock = clock;
    }

    public async Task<SlotHostingRequest> HandleAsync(SendSlotHostingRequestFromDraftCommand command, CancellationToken cancellationToken)
    {
        var draft = await _slots.FindByIdAsync(command.DraftId, cancellationToken).ConfigureAwait(false);
        if (draft is null
            || !draft.IsHostingRequestDraft
            || draft.Owner.Id != command.RequesterActorId.Value)
            throw new InvalidOperationException("schedule.slot_not_found");

        // The request validates every field it carries (SlotHostingRequest.Request); what a draft may still lack is the part it cannot be asked about.
        if (draft.TimeRange is not { } range
            || draft.Capacity is not { } capacity
            || string.IsNullOrWhiteSpace(draft.Discipline))
            throw new InvalidOperationException("schedule.hosting_request_incomplete");

        var studio = new FlowOS.BuildingBlocks.Domain.Tenancy.TenantId(draft.Organizer.Id);

        // Asking again for the same start answers with the request already Pending (SendSlotHostingRequestHandler's own rule); the draft is consumed either way.
        var request = await _requests
            .FindActivePendingAsync(studio, command.RequesterActorId, range.StartUtc, cancellationToken)
            .ConfigureAwait(false);

        if (request is null)
        {
            request = SlotHostingRequest.Request(
                studio,
                command.RequesterActorId,
                draft.Title,
                range,
                capacity,
                draft.Discipline,
                draft.PriceKopecks,
                draft.Description,
                draft.CoverImageUrl,
                draft.EventType,
                draft.Format,
                draft.MeetingLink?.Value,
                draft.ByInvitation,
                draft.PaymentTerms,
                _clock.GetUtcNow());

            await _requests.AddAsync(request, cancellationToken).ConfigureAwait(false);
        }

        await _slots.RemoveAsync(draft, cancellationToken).ConfigureAwait(false);
        await _requests.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return request;
    }
}
