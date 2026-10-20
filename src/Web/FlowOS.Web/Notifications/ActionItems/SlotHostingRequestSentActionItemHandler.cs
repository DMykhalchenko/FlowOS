// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Events;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Notifications.ActionItems;

// DEC-249 D21-K1 (#7422) — a teacher asked to run a class in this studio: «Підтвердити / Відхилити» is the
// studio's to answer. The recipient is the space (the item is for whoever acts for it); the subject is the
// request. The deadline is the class start — SlotHostingRequest.Confirm refuses a class that has begun, so a
// request nobody answered by then can no longer be confirmed and its item closes as expired
// (ActionItemExpiryWorker) rather than staying in the studio's list for good. Mirrors HallRentalRequested.
internal sealed class SlotHostingRequestSentActionItemHandler : ActionItemOutboxHandler<SlotHostingRequestSent>
{
    public override string EventType => typeof(SlotHostingRequestSent).FullName!;

    private readonly CreateActionItemHandler _create;
    private readonly ISlotHostingRequestRepository _requests;
    private readonly TimeProvider _time;

    public SlotHostingRequestSentActionItemHandler(
        CreateActionItemHandler create, ISlotHostingRequestRepository requests, TimeProvider time)
    {
        _create = create;
        _requests = requests;
        _time = time;
    }

    protected override async Task HandleAsync(SlotHostingRequestSent domainEvent, CancellationToken cancellationToken)
    {
        // At-least-once delivery may replay this after the request was already decided; make the item only while
        // it is still Pending, so a redelivered opening never reopens a resolved one.
        var request = await _requests.FindAsync(domainEvent.TenantId, domainEvent.RequestId, cancellationToken).ConfigureAwait(false);
        if (request is not { Status: SlotHostingStatus.Pending })
            return;

        await _create.HandleAsync(
            new CreateActionItemCommand(
                domainEvent.TenantId,
                ActionItemRecipient.ForSpace(domainEvent.TenantId),
                ActionItemType.SlotHostingRequest,
                ActionItemSubjectKind.SlotHostingRequest,
                domainEvent.RequestId.Value,
                VisibleFromUtc: domainEvent.OccurredAt,
                DeadlineUtc: domainEvent.StartUtc,
                ClassStartsAtUtc: domainEvent.StartUtc,
                Now: _time.GetUtcNow()),
            cancellationToken).ConfigureAwait(false);
    }
}
