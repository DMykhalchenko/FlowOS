// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

// DEC-249 D21-K1 — a teacher sends a studio a request to run a class there. RequesterActorId must come from the
// signed-in session, never a request field. The proposed class carries the wizard's spec WITHOUT a hall: the
// confirming studio assigns one of its own halls at Confirm (owner decision 2026-10-20), so a teacher never names
// a foreign studio's hall.
//
// ELIGIBILITY is the caller's: whether this teacher may organise in this studio — an ACTIVE StudioCollaboration,
// and a linked (account-bearing) instructor, DEC-254 — is validated in the Web/Application composition, because
// Scheduling cannot see those relations (aggregates.md; the same boundary SlotOrganizer's `allowed` choices
// follow). This handler validates only the proposed class and files the request.
public sealed record SendSlotHostingRequestCommand(
    TenantId StudioTenant,
    PlatformActorId RequesterActorId,
    string Title,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    int Capacity,
    string Discipline,
    long? PriceKopecks = null,
    string? Description = null,
    string? CoverImageUrl = null,
    ScheduleEventType EventType = ScheduleEventType.Class,
    ClassFormat Format = ClassFormat.InPerson,
    string? MeetingLink = null,
    bool ByInvitation = false,
    PaymentTerms? PaymentTerms = null);

public sealed class SendSlotHostingRequestHandler
{
    private readonly ISlotHostingRequestRepository _requests;
    private readonly TimeProvider _clock;

    public SendSlotHostingRequestHandler(ISlotHostingRequestRepository requests, TimeProvider clock)
    {
        _requests = requests;
        _clock = clock;
    }

    public async Task<SlotHostingRequest> HandleAsync(SendSlotHostingRequestCommand command, CancellationToken cancellationToken)
    {
        var now = _clock.GetUtcNow();

        // Asking again for the same proposed start — the sheet closed and reopened — answers with the request
        // already Pending and files no second row (mirrors HallRentalRequest #8008). The existing request is
        // returned UNCHANGED: a resubmit is not an edit, so a changed title/price/capacity on the same start does
        // not overwrite what the studio is already looking at. Editing a live request is a cancel-then-resend, a
        // distinction the teacher's confirm/edit surface (#7431) makes explicit rather than this idempotency
        // guard guessing it. Declined/Cancelled/Expired ones do not count: asking after them is a new request.
        var existing = await _requests
            .FindActivePendingAsync(command.StudioTenant, command.RequesterActorId, command.StartUtc, cancellationToken)
            .ConfigureAwait(false);
        if (existing is not null)
            return existing;

        var request = SlotHostingRequest.Request(
            command.StudioTenant,
            command.RequesterActorId,
            command.Title,
            new TimeRange(command.StartUtc, command.EndUtc),
            command.Capacity,
            command.Discipline,
            command.PriceKopecks,
            command.Description,
            command.CoverImageUrl,
            command.EventType,
            command.Format,
            command.MeetingLink,
            command.ByInvitation,
            command.PaymentTerms,
            now);

        await _requests.AddAsync(request, cancellationToken).ConfigureAwait(false);
        await _requests.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return request;
    }
}
