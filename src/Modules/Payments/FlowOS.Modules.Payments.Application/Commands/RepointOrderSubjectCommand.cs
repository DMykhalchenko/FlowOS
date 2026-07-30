using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;

namespace FlowOS.Modules.Payments.Application.Commands;

// ADR-0017 / DEC-070 step 2 — the subject an order stands for has moved (a rescheduled booking is a new
// booking id). The order does not move: it appends the new reference and keeps the trail.
//
// Nothing is settled, refunded or minted here. That is the entire point — the caller that used to record a
// second settled row (#3443) now records nothing at all, because the money never went anywhere.
public sealed record RepointOrderSubjectCommand(TenantId TenantId, string FromSubjectRef, string ToSubjectRef);

public sealed class RepointOrderSubjectHandler
{
    private readonly IOrderRepository _orders;

    public RepointOrderSubjectHandler(IOrderRepository orders) => _orders = orders;

    public async Task HandleAsync(RepointOrderSubjectCommand command, CancellationToken cancellationToken)
    {
        var order = await _orders
            .FindBySubjectRefAsync(command.TenantId, command.FromSubjectRef, cancellationToken)
            .ConfigureAwait(false);

        // No order for the old subject — the ordinary case for a booking that never reached checkout, not
        // an error: an order is created by the first settlement attempt, not by the booking.
        if (order is null)
            return;

        order.RepointSubject(command.ToSubjectRef, DateTimeOffset.UtcNow);
        await _orders.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
