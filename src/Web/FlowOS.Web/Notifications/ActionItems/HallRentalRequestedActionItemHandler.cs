// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.Events;
using FlowOS.Modules.Leasing.Domain.Rentals;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;

namespace FlowOS.Web.Notifications.ActionItems;

// D18-H1 (#7360) — a teacher asked for a window of a hall: «Підтвердити» is the host's to answer. The recipient is the space (the item is for whoever acts for
// it), the subject is the request. The item opens only while the request is still Pending: under Auto confirmation the request is confirmed in the same unit
// of work as the asking, so by the time this runs there is nothing for the host to do and no item is made (D16-R3).
//
// The deadline is the start of the window: HallRentalRequest.Confirm refuses a window that has begun, so a request nobody answered by then can no longer be
// confirmed and its item closes as expired (ActionItemExpiryWorker) instead of staying in the host's list for good.
internal sealed class HallRentalRequestedActionItemHandler : ActionItemOutboxHandler<HallRentalRequested>
{
    public override string EventType => typeof(HallRentalRequested).FullName!;

    private readonly CreateActionItemHandler _create;
    private readonly IHallRentalRequestRepository _requests;
    private readonly TimeProvider _time;

    public HallRentalRequestedActionItemHandler(CreateActionItemHandler create, IHallRentalRequestRepository requests, TimeProvider time)
    {
        _create = create;
        _requests = requests;
        _time = time;
    }

    protected override async Task HandleAsync(HallRentalRequested domainEvent, CancellationToken cancellationToken)
    {
        var request = await _requests.FindAsync(domainEvent.TenantId, domainEvent.RequestId, cancellationToken).ConfigureAwait(false);
        if (request is not { Status: HallRentalStatus.Pending })
            return;

        await _create.HandleAsync(
            new CreateActionItemCommand(
                domainEvent.TenantId,
                ActionItemRecipient.ForSpace(domainEvent.TenantId),
                ActionItemType.HallRentalRequest,
                ActionItemSubjectKind.HallRentalRequest,
                domainEvent.RequestId.Value,
                VisibleFromUtc: domainEvent.OccurredAt,
                DeadlineUtc: domainEvent.WindowStartUtc,
                ClassStartsAtUtc: null,
                Now: _time.GetUtcNow()),
            cancellationToken).ConfigureAwait(false);
    }
}
