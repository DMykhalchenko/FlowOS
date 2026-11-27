// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Payments.Application.Commands;

// ConfirmedBy: the person behind ActingParty who pressed the key (D52-X39b), carried to the event.
public sealed record AcceptPaymentCommand(TenantId TenantId, ConnectionOwner ActingParty, PaymentId PaymentId, string Method, PlatformActorId? ConfirmedBy = null);

public sealed class AcceptPaymentHandler
{
    private readonly IPaymentRepository _repository;
    private readonly IOrderRepository _orders;
    private readonly ILogger<AcceptPaymentHandler>? _logger;

    public AcceptPaymentHandler(IPaymentRepository repository, IOrderRepository orders, ILogger<AcceptPaymentHandler>? logger = null)
    {
        _repository = repository;
        _orders = orders;
        _logger = logger;
    }

    public async Task HandleAsync(AcceptPaymentCommand command, CancellationToken cancellationToken)
    {
        var payment = await _repository.FindAsync(command.PaymentId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("payment.not_found");

        await EnsureActedOnByPayeeAsync(payment, command, cancellationToken).ConfigureAwait(false);

        var previous = payment.Status;
        payment.Accept(command.Method, DateTimeOffset.UtcNow, command.ConfirmedBy);

        // #5064 — unlike a background sweep or a webhook, this is a HOST clicking a button: a lost race
        // against another writer (a webhook settling the row, the expiry sweep presuming it abandoned)
        // means the host is asserting something about a row that changed for a reason they have not seen.
        // Silently reloading and replaying Accept() here would accept a payment the host no longer has
        // full context on — surfaced instead, so the UI can ask them to refresh and look again.
        if (!await _repository.TrySaveConcurrentlyAsync(payment, cancellationToken).ConfigureAwait(false))
        {
            _logger?.LogWarning(
                "Host accept of payment {PaymentId} (order {OrderId}, tenant {TenantId}) by {ActingParty} via {Method} lost a race: the row changed while it was {PreviousStatus}.",
                payment.Id, payment.OrderId, command.TenantId.Value, command.ActingParty, command.Method, previous);
            throw new InvalidOperationException(DomainErrorCodes.Payment.ConcurrentModification);
        }

        // #10905 — a host's manual accept settles money by hand; who did it, by which method and from which status is the record a later webhook is judged against.
        _logger?.LogInformation(
            "Payment {PaymentId} (order {OrderId}, tenant {TenantId}, provider {Provider}) accepted by {ActingParty} via {Method}: {PreviousStatus} -> {PaymentStatus} (trigger: host action).",
            payment.Id, payment.OrderId, command.TenantId.Value, payment.Provider, command.ActingParty, command.Method, previous, payment.Status);
    }

    // INV-PAY-040 (#9066) — enforced where the money moves, not in the Web client that happens to call it.
    private async Task EnsureActedOnByPayeeAsync(Payment payment, AcceptPaymentCommand command, CancellationToken cancellationToken)
    {
        var order = await _orders.FindAsync(payment.OrderId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException(DomainErrorCodes.Payment.OrderNotFoundForRefund);
        order.EnsureActedOnBy(command.ActingParty);
    }
}
