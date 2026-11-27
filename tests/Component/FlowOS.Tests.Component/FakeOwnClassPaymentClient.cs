// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Booking;

namespace FlowOS.Tests.Component;

// The mark «оплачено» of a class that has no studio — a test sets the answer; the default is NotFound, which is what anyone but the owner gets.
internal sealed class FakeOwnClassPaymentClient(OwnClassPayResult? answer = null) : IOwnClassPaymentClient
{
    public List<(Guid SlotId, Guid BookingId)> Marked { get; } = [];

    public Task<OwnClassPayResult> MarkPaidOnSiteAsync(Guid actorId, Guid slotId, Guid bookingId, CancellationToken cancellationToken)
    {
        Marked.Add((slotId, bookingId));
        return Task.FromResult(answer ?? OwnClassPayResult.NotFound);
    }
}
