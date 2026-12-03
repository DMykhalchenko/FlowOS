// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Orders;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Commands;

// #3416 / DEC-071 — the studio waives what this order owes: an invited guest, a make-good, a host who
// adds someone to their own class for free. The order is settled with NO money and, unlike the absence of
// a row, it SAYS SO — which is the whole point. An absent row means "nobody has settled this yet", and
// reading that as "free" is what offered a comped student a full online charge.
//
// Not folded into RecordOfflinePayment: that command records money that was RECEIVED away from a provider
// (cash at the desk), and a waiver receives nothing. They differ in what happened, not in how it was
// entered, so they are two commands rather than one with a kind flag.
public sealed record RecordCompCommand(
    TenantId TenantId,
    ConnectionOwner ActingParty,
    PaymentClientId ClientId,
    string OrderId,
    long AmountKopecks,
    string Description,
    string? ClientDisplayName = null,
    PlatformActorId? ConfirmedBy = null);

public sealed class RecordCompHandler
{
    // The waiver is the studio's own act, recorded at the moment it is made — there is no provider to
    // wait for, so the row is Accepted immediately, as the cash receipt is.
    private const string Method = "comp";

    private readonly IPaymentRepository _repository;
    private readonly OrderProvisioner _orders;

    public RecordCompHandler(IPaymentRepository repository, OrderProvisioner orders)
    {
        _repository = repository;
        _orders = orders;
    }

    public async Task<PaymentId> HandleAsync(RecordCompCommand command, CancellationToken cancellationToken)
    {
        var existing = await _repository
            .FindByProviderOrderRefAsync(command.TenantId, command.OrderId, cancellationToken)
            .ConfigureAwait(false);

        if (existing is not null)
            throw new InvalidOperationException(DomainErrorCodes.Payment.OrderAlreadyRecorded);

        var order = await _orders
            // #4544 — an existing order keeps its payee; a comp against one that does not exist yet is the acting party
            // writing off its own class (DEC-094 rule 1 names who is OWED, and a comp is the statement that nothing is).
            .EnsureAsync(command.TenantId, command.ActingParty, command.ClientId, command.OrderId, command.AmountKopecks, command.Description, cancellationToken, command.ClientDisplayName)
            .ConfigureAwait(false);

        // INV-PAY-040 (#12064) — a waiver forgives the payee's money, so only the payee may make it, as every sibling money command checks.
        order.EnsureActedOnBy(command.ActingParty);

        // The waiver covers what the order actually owes, not what the caller believes the price to be:
        // an order created earlier at another amount is the authority on its own balance, and settling a
        // different number would leave a remainder nobody intended.
        var payment = Payment.Create(
            command.TenantId,
            order.Id,
            order.PayerFor(command.ClientId),
            command.OrderId,
            order.AmountDueKopecks,
            command.Description,
            SettlementKind.Comp,
            command.ClientDisplayName);

        payment.Accept(Method, DateTimeOffset.UtcNow, command.ConfirmedBy);

        await _repository.AddAsync(payment, cancellationToken).ConfigureAwait(false);

        // #4671 — the existence check at the top of this handler is a READ, so two callers for the same
        // order reference can both pass it and both arrive here; the loser trips
        // uq_payments_tenant_order_id. Before this it escaped as a DbUpdateException nothing was catching —
        // an unhandled 500 with a stack trace, for what is an ordinary double-tap. It now gets the SAME
        // answer the sequential case gives one moment earlier, which is the point: the two orderings must
        // not be distinguishable to the caller. Same mechanism as #4612's on the monobank rail.
        if (!await _repository.TrySaveChangesAsync(payment, cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException(DomainErrorCodes.Payment.OrderAlreadyRecorded);

        return payment.Id;
    }
}
