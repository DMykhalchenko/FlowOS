// SPDX-License-Identifier: Apache-2.0
using BookingId = FlowOS.Modules.Booking.Domain.ValueObjects.BookingId;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Booking;

public enum OwnClassPayOutcome { Marked, NotFound, Refused }

// Refused carries the domain's own key; NotFound is the same answer for a stranger, a class that has a studio and a class that does not exist.
public sealed record OwnClassPayResult(OwnClassPayOutcome Outcome, string? Code = null)
{
    public static OwnClassPayResult Marked { get; } = new(OwnClassPayOutcome.Marked);
    public static OwnClassPayResult NotFound { get; } = new(OwnClassPayOutcome.NotFound);
    public static OwnClassPayResult Refused(string code) => new(OwnClassPayOutcome.Refused, code);
}

// #11577 (D52-X43a, boards PayOnSiteSolo / DeskPayOnSiteSolo) — the teacher whose class has NO studio marks «оплачено» on a person's seat when she was paid on the spot. The class has no order, so this is a fact on the
// booking (SetVenuelessBookingPaidOnSiteHandler), and that the class is HERS is decided here, on the server: the control being hidden is not the gate (#9891). Nothing to mark on a class with no price (a free
// class carries no mark, #5622) and nothing on a draft or a cancelled class.
public interface IOwnClassPaymentClient
{
    Task<OwnClassPayResult> MarkPaidOnSiteAsync(Guid actorId, Guid slotId, Guid bookingId, CancellationToken cancellationToken);
}
