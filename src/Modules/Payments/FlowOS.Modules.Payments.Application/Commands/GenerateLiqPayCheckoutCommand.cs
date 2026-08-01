using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Monetary;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Orders;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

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

    public GenerateLiqPayCheckoutHandler(
        IPaymentRepository repository, OrderProvisioner orders, ILiqPaySignatureService signature,
        IPaymentProviderCredentialResolver credentialResolver)
    {
        _repository = repository;
        _orders = orders;
        _signature = signature;
        _credentialResolver = credentialResolver;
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
            throw new InvalidOperationException("payment.liqpay_public_key_missing");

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

        // Amount in LiqPay is in major currency units (hryvnias), 2 decimal places.
        var amountHryvnias = Money.FromKopecks(command.AmountKopecks).Uah;

        var payload = new
        {
            version = 3,
            public_key = credential.PublicKey,
            // A card-on-file save requests a reusable token via action:pay + recurringbytoken:1 — this
            // is still a one-off charge, just one that also returns a token for future off-session use.
            // action:subscribe is a DIFFERENT product (a scheduled recurring-billing subscription,
            // subscribe_periodicity etc.) and must never be used here: it would silently enroll the
            // student in recurring auto-charges they never agreed to (DEC-067 correction — the decision
            // log's original prose named action:subscribe, which was a factual error in the API mechanism,
            // not a deliberate design choice).
            action = "pay",
            // #2869 — offer the wallet methods explicitly. LiqPay renders only the ones the payer's
            // device/browser supports, so apay (Apple Pay, Safari/iOS) and gpay (Google Pay, Chrome/
            // Android) appear alongside card without excluding anyone. Card stays first as the default.
            paytypes = "card,apay,gpay,privat24,liqpay",
            recurringbytoken = command.SaveCard ? 1 : (int?)null,
            amount = amountHryvnias.ToString("F2", System.Globalization.CultureInfo.InvariantCulture),
            currency = "UAH",
            description = command.Description,
            order_id = command.OrderId,
            server_url = command.CallbackUrl,
            result_url = command.ReturnUrl
        };

        var data = _signature.EncodeData(payload);
        var sig = _signature.ComputeSignature(data, credential.PlaintextCredential);

        return new LiqPayCheckoutResult(data, sig, payment.Id.Value);
    }
}
