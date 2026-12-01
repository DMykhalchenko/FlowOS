// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Commands;

// #7329 (A7) — the payee's manual «Нагадати» for ONE unpaid order. The order is named by the subject reference the caller already holds
// ("booking-<guid>" for a booking), the way every other path here reaches it, and it is read in the tenant the caller supplies: that
// tenant must come from the signed-in session, never from a request field (the rows are tenant-owned). Within the tenant only the order's
// payee may ask for its money (INV-PAY-040): `ActingParty` is derived on the server and the order refuses anyone else — the studio of a
// rented hall on a practitioner's order. `RequestedBy` is the person who asked, kept on the event for audit.
//
// It never moves money and sends nothing itself: it records that a reminder was asked (the rate limit, per order) and announces it; the
// Notifications handler in Web turns the announcement into the message to the payer.
public sealed record RemindToPayCommand(TenantId TenantId, ConnectionOwner ActingParty, string SubjectRef, PlatformActorId RequestedBy);

public sealed class RemindToPayHandler
{
    private readonly IOrderRepository _orders;
    private readonly IPaymentRepository _payments;
    private readonly TimeProvider _clock;

    public RemindToPayHandler(IOrderRepository orders, IPaymentRepository payments, TimeProvider clock)
    {
        _orders = orders;
        _payments = payments;
        _clock = clock;
    }

    public async Task HandleAsync(RemindToPayCommand command, CancellationToken cancellationToken)
    {
        // The 24 h limit is a read followed by a write: take the order's lock first, so two requests at the same moment take turns and the
        // second sees the first (a double tap, or two hosts).
        await _orders.LockSubjectAsync(command.TenantId, command.SubjectRef, cancellationToken).ConfigureAwait(false);

        var order = await _orders.FindBySubjectRefAsync(command.TenantId, command.SubjectRef, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("payment.order_not_found");
        order.EnsureActedOnBy(command.ActingParty);

        var settlements = await _payments.GetByOrderAsync(order.Id, command.TenantId, cancellationToken).ConfigureAwait(false);

        order.RequestReminder(settlements.Select(SettlementLine.From), command.RequestedBy, _clock.GetUtcNow());

        await _orders.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
