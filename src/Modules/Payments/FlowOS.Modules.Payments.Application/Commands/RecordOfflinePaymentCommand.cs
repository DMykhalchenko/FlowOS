// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Orders;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Commands;

// Host records that a client paid offline (cash / POS / manual online) for a booking.
// Creates the Payment and immediately marks it Accepted in one step, since the money has
// already been received at the time of recording.
public sealed record RecordOfflinePaymentCommand(
    TenantId TenantId,
    PaymentClientId ClientId,
    string OrderId,
    long AmountKopecks,
    string Description,
    string Method,
    string? ClientDisplayName = null);

public sealed class RecordOfflinePaymentHandler
{
    private readonly IPaymentRepository _repository;
    private readonly OrderProvisioner _orders;

    public RecordOfflinePaymentHandler(IPaymentRepository repository, OrderProvisioner orders)
    {
        _repository = repository;
        _orders = orders;
    }

    public async Task<PaymentId> HandleAsync(RecordOfflinePaymentCommand command, CancellationToken cancellationToken)
    {
        var existing = await _repository
            .FindByProviderOrderRefAsync(command.TenantId, command.OrderId, cancellationToken)
            .ConfigureAwait(false);

        if (existing is not null)
            throw new InvalidOperationException("payment.order_already_recorded");

        var order = await _orders
            // #4544 — an existing order keeps the payee it was created with, so cash taken at the desk
            // for a practitioner's class still settles THEIR obligation. Studio(...) applies only when this
            // receipt is the first thing to name the order at all, which is a host recording a collection
            // of the venue's own (DEC-094 rule 3 — money at the studio is the free path).
            .EnsureAsync(command.TenantId, ConnectionOwner.Studio(command.TenantId), command.ClientId, command.OrderId, command.AmountKopecks, command.Description, cancellationToken)
            .ConfigureAwait(false);

        var payment = Payment.Create(
            command.TenantId,
            order.Id,
            command.ClientId,
            command.OrderId,
            command.AmountKopecks,
            command.Description,
            SettlementKind.Cash,
            command.ClientDisplayName);

        payment.Accept(command.Method, DateTimeOffset.UtcNow);

        await _repository.AddAsync(payment, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return payment.Id;
    }
}
