// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;
using BookingId = FlowOS.Modules.Booking.Domain.ValueObjects.BookingId;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;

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

public sealed class OwnClassPaymentClient : IOwnClassPaymentClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public OwnClassPaymentClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<OwnClassPayResult> MarkPaidOnSiteAsync(Guid actorId, Guid slotId, Guid bookingId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var slot = await sp.GetRequiredService<IScheduleSlotRepository>().FindByIdAsync(new ScheduleSlotId(slotId), cancellationToken).ConfigureAwait(false);
        if (slot is null || slot.TenantId is not null || slot.Owner.Kind != SlotOwnerKind.Practitioner || slot.Owner.Id != actorId
            || slot.Status is ScheduleSlotStatus.Draft or ScheduleSlotStatus.Cancelled)
            return OwnClassPayResult.NotFound;

        if (slot.PriceKopecks is not > 0)
            return OwnClassPayResult.Refused("booking.invalid_transition");

        try
        {
            await sp.GetRequiredService<SetVenuelessBookingPaidOnSiteHandler>()
                .HandleAsync(new SetVenuelessBookingPaidOnSiteCommand(new BookingId(bookingId), new BookingSlotId(slotId), Paid: true), cancellationToken)
                .ConfigureAwait(false);
            return OwnClassPayResult.Marked;
        }
        catch (InvalidOperationException ex) when (ex.Message == "booking.not_found")
        {
            return OwnClassPayResult.NotFound;
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            return OwnClassPayResult.Refused(ex.Message);
        }
    }
}
