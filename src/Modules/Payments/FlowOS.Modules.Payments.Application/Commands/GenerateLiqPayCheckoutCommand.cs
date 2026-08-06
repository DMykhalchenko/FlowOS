using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Orders;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Payments.Application.Commands;

public sealed record GenerateLiqPayCheckoutCommand(
    TenantId TenantId,
    PaymentClientId ClientId,
    string OrderId,
    long AmountKopecks,
    string Description,
    string CallbackUrl,
    string ReturnUrl,
    bool SaveCard = false);

public sealed record LiqPayCheckoutResult(string Data, string Signature, Guid PaymentId);

public sealed class GenerateLiqPayCheckoutHandler
{
    private readonly IPaymentRepository _repository;
    private readonly OrderProvisioner _orders;
    private readonly ILiqPaySignatureService _signature;
    private readonly IPaymentProviderCredentialResolver _credentialResolver;
    private readonly ILogger<GenerateLiqPayCheckoutHandler> _logger;

    public GenerateLiqPayCheckoutHandler(
        IPaymentRepository repository, OrderProvisioner orders, ILiqPaySignatureService signature,
        IPaymentProviderCredentialResolver credentialResolver, ILogger<GenerateLiqPayCheckoutHandler> logger)
    {
        _repository = repository;
        _orders = orders;
        _signature = signature;
        _credentialResolver = credentialResolver;
        _logger = logger;
    }

    public async Task<LiqPayCheckoutResult> HandleAsync(GenerateLiqPayCheckoutCommand command, CancellationToken cancellationToken)
    {
        var existing = await _repository.FindByProviderOrderRefAsync(command.TenantId, command.OrderId, cancellationToken).ConfigureAwait(false);
        if (existing is not null)
            throw new InvalidOperationException("payment.order_id_exists");

        // #3392 — resolved before the payload so the real per-tenant public key can be embedded directly;
        // a missing one refuses instead of shipping a placeholder LiqPay would reject.
        //
        // #3408 — and refuses BEFORE the Payment row is created. Committing the row first meant every
        // refusal stranded a Pending payment, and the next attempt then found that row and returned no
        // checkout at all: one misconfigured studio turned a loud, fixable error into a booking that
        // silently could not be paid, and reconnecting the provider did not clear it.
        var credential = await _credentialResolver.ResolveAsync(command.TenantId, PaymentProvider.LiqPay, cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(credential.PublicKey))
        {
            // The UI shows this refusal with the same copy as "never connected" (EventDetail.razor) — a
            // connection row that IS Connected but stores an incomplete/legacy-shape credential is
            // otherwise indistinguishable from that, and would leave no trace to tell them apart (#3668).
            _logger.LogWarning(
                "Payments: tenant {TenantId} has a Connected LiqPay connection with no public key in its stored credential — refusing checkout",
                command.TenantId.Value);
            throw new InvalidOperationException("payment.liqpay_public_key_missing");
        }

        // The order is provisioned only after the credential check above has passed, for the same reason
        // the payment row is (#3408): a refusal must leave nothing behind for the next attempt to trip on.
        var order = await _orders
            .EnsureAsync(command.TenantId, command.ClientId, command.OrderId, command.AmountKopecks, command.Description, cancellationToken)
            .ConfigureAwait(false);

        // #3443 — the order may already be settled while THIS subject reference is untouched: that is
        // exactly what a rescheduled booking looks like, since the money sits on rows keyed to the booking
        // it replaced and the duplicate-reference guard above sees nothing. Until now the only thing
        // standing between that and a second full charge was a Web-layer boolean deciding whether to show
        // the key (#3414 was that boolean being wrong). A studio's constitutional promise — never charge a
        // student twice for one class — cannot rest on a UI affordance, so the balance refuses here too.
        var settlements = await _repository.GetByOrderAsync(order.Id, command.TenantId, cancellationToken).ConfigureAwait(false);
        if (order.IsSettled(settlements.Select(SettlementLine.From)))
            throw new InvalidOperationException(DomainErrorCodes.Payment.OrderAlreadySettled);

        var payment = Payment.Create(command.TenantId, order.Id, command.ClientId, command.OrderId,
            command.AmountKopecks, command.Description, provider: PaymentProvider.LiqPay);
        await _repository.AddAsync(payment, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        // #3637 — shared with the resume path so the two payloads cannot drift apart; a resumed checkout is
        // only the SAME charge for as long as it is byte-identical to the one first issued.
        var payload = LiqPayCheckoutPayload.Build(
            credential.PublicKey, command.OrderId, command.AmountKopecks, command.Description,
            command.CallbackUrl, command.ReturnUrl, command.SaveCard);

        var data = _signature.EncodeData(payload);
        var sig = _signature.ComputeSignature(data, credential.PlaintextCredential);

        return new LiqPayCheckoutResult(data, sig, payment.Id.Value);
    }
}
