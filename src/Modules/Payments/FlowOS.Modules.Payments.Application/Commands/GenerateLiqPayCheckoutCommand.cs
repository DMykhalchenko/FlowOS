// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Orders;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Application.Quotas;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Payments.Application.Commands;

public sealed record GenerateLiqPayCheckoutCommand(
    TenantId TenantId,
    // DEC-094 rule 1 (#4544) — the event's owner, who takes this money. Used only when no order exists
    // yet under this reference; an existing order's own payee wins, because what is owed and to whom was
    // fixed when the obligation was created.
    ConnectionOwner Payee,
    PaymentClientId ClientId,
    string OrderId,
    long AmountKopecks,
    string Description,
    string CallbackUrl,
    string ReturnUrl,
    bool SaveCard = false,
    string? ClientDisplayName = null,
    // #11962 — the payer's consented analytics visitor, kept on the attempt for the server-side conversion; null without consent.
    ConversionVisitor? Visitor = null,
    // D52-X66b (#12216) — false when the payer cannot pay on site instead (a class whose policy is Required, a membership with no on-site way): such a
    // payment is never refused at the monthly online limit, it goes through and is counted past it. True for every caller that offers an on-site way.
    bool OnSiteAlternative = true);

public sealed record LiqPayCheckoutResult(string Data, string Signature, Guid PaymentId);

public sealed class GenerateLiqPayCheckoutHandler
{
    private readonly IPaymentRepository _repository;
    private readonly OrderProvisioner _orders;
    private readonly ILiqPaySignatureService _signature;
    private readonly IPaymentProviderCredentialResolver _credentialResolver;
    private readonly IProEntitlementQuery _entitlements;
    private readonly OnlinePaymentQuota? _onlineQuota;
    private readonly ILogger<GenerateLiqPayCheckoutHandler> _logger;

    public GenerateLiqPayCheckoutHandler(
        IPaymentRepository repository, OrderProvisioner orders, ILiqPaySignatureService signature,
        IPaymentProviderCredentialResolver credentialResolver, IProEntitlementQuery entitlements,
        ILogger<GenerateLiqPayCheckoutHandler> logger, OnlinePaymentQuota? onlineQuota = null)
    {
        _repository = repository;
        _orders = orders;
        _signature = signature;
        _credentialResolver = credentialResolver;
        _entitlements = entitlements;
        _logger = logger;
        _onlineQuota = onlineQuota;
    }

    public async Task<LiqPayCheckoutResult> HandleAsync(GenerateLiqPayCheckoutCommand command, CancellationToken cancellationToken)
    {
        // #3392 — resolved before the payload so the real per-tenant public key can be embedded directly;
        // a missing one refuses instead of shipping a placeholder LiqPay would reject.
        //
        // #3408 — and refuses BEFORE the Payment row is created. Committing the row first meant every
        // refusal stranded a Pending payment, and the next attempt then found that row and returned no
        // checkout at all: one misconfigured studio turned a loud, fixable error into a booking that
        // silently could not be paid, and reconnecting the provider did not clear it.
        // #4544 — the rail is the EVENT OWNER's, not the venue's (DEC-094 rule 1). Read off the order
        // when one already exists, so a charge, its callback and any later refund all run through the one
        // connection the obligation names; the command's payee is the fallback for the first attempt on a
        // booking whose order has not been provisioned yet (the outbox handler may still be draining).
        var existingOrder = await _orders.FindAsync(command.TenantId, command.OrderId, cancellationToken).ConfigureAwait(false);
        var payee = existingOrder?.Payee ?? command.Payee;

        // #4564 — DEC-094 rule 3/7 (owner ruling 2026-08-27, DEC-099): Pro prices EARNING online, not
        // merely holding a connection. Gated only for a BRAND-NEW obligation (no order exists yet under
        // this reference) — a lapsed payee cannot open a new one. An order that already exists is an
        // obligation the client already owes; refusing to let it be paid strands the CLIENT; not the
        // subject who lapsed, which is not what rule 3 asks for. LiqPay is an online-only rail by
        // construction (there is no LiqPay POS terminal), so no separate online/offline branch is needed
        // here the way ConnectAsync (#4337) needs one for PrivatBank's terminal.
        if (await MustCheckOnlineChargeAsync(existingOrder, command.TenantId, cancellationToken).ConfigureAwait(false))
            await EnsureNewOnlineOrderAllowedAsync(payee, command.OnSiteAlternative, cancellationToken).ConfigureAwait(false);

        var credential = await _credentialResolver.ResolveAsync(payee, PaymentProvider.LiqPay, cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(credential.PublicKey))
        {
            // The UI shows this refusal with the same copy as "never connected" (EventDetail.razor) — a
            // connection row that IS Connected but stores an incomplete/legacy-shape credential is
            // otherwise indistinguishable from that, and would leave no trace to tell them apart (#3668).
            _logger.LogWarning(
                "Payments: payee {PayeeKind}:{PayeeId} (tenant {TenantId}) has a Connected LiqPay connection with no public key in its stored credential — refusing checkout",
                payee.Kind, payee.Id, command.TenantId.Value);
            throw new InvalidOperationException(DomainErrorCodes.Payment.LiqPayPublicKeyMissing);
        }

        // #3881 — and refuses a DEMO tenant's declared placeholder here, for the same reason and one step
        // further: a key that is merely wrong is LiqPay's to reject, but a key WE seeded is ours. Without
        // this, an anonymous visitor who found `demo-stand` through the ordinary public catalog was posted
        // off FlowOS to a raw `public_key_not_found` page on liqpay.ua — Ukrainian regardless of their
        // locale, a technical error code in the URL, and no way back. Refused before the order and the
        // payment row, like the check above, so a refusal leaves nothing for the next attempt to trip on.
        if (LiqPayCredential.IsPlaceholderKey(credential.PublicKey))
        {
            _logger.LogInformation(
                "Payments: payee {PayeeKind}:{PayeeId} (tenant {TenantId}) is connected to LiqPay with a seeded placeholder credential — refusing checkout (demo tenant)",
                payee.Kind, payee.Id, command.TenantId.Value);
            throw new InvalidOperationException(DomainErrorCodes.Payment.LiqPayDemoCredential);
        }

        // The order is provisioned only after the credential check above has passed, for the same reason
        // the payment row is (#3408): a refusal must leave nothing behind for the next attempt to trip on.
        // Idempotent by subject ref (returns the existing order as-is if one is already there), so calling
        // it before we know whether this is a first attempt or a retry is harmless.
        var order = await _orders
            .EnsureAsync(command.TenantId, payee, command.ClientId, command.OrderId, command.AmountKopecks, command.Description, cancellationToken, command.ClientDisplayName)
            .ConfigureAwait(false);

        // #3655 — refuse only a LIVE attempt UNDER THIS SUBJECT REF, not any attempt ever made under this
        // booking. Before this, a Payment row's provider-facing reference WAS the booking's subject ref, so
        // the very first checkout permanently claimed that ref: once PaymentExpiryWorker flipped it to
        // Expired, every later attempt hit this refusal forever, on every surface, with the seat still held
        // and the order still owed. Scoped to THIS ref (not merely "the order's newest row") so a
        // rescheduled-but-unpaid order (#3443 — rows on this order under the PREVIOUS subject ref) is not
        // mistaken for a live attempt on the new one. `GetByOrderAsync` is ordered by CreatedAt, so the last
        // matching element is the most recent attempt under this ref.
        var existingAttempts = await _repository.GetByOrderAsync(order.Id, command.TenantId, cancellationToken).ConfigureAwait(false);
        var mostRecentAttempt = existingAttempts.LastOrDefault(p => LiqPayAttemptReference.BelongsTo(p.ProviderOrderRef, command.OrderId));
        if (mostRecentAttempt is { Status: PaymentStatus.Pending })
            throw new InvalidOperationException("payment.order_id_exists");

        // #3443 — the order may already be settled while THIS subject reference is untouched: that is
        // exactly what a rescheduled booking looks like, since the money sits on rows keyed to the booking
        // it replaced and the duplicate-reference guard above sees nothing. Until now the only thing
        // standing between that and a second full charge was a Web-layer boolean deciding whether to show
        // the key (#3414 was that boolean being wrong). A studio's constitutional promise — never charge a
        // student twice for one class — cannot rest on a UI affordance, so the balance refuses here too.
        order.EnsureChargeable(command.AmountKopecks, existingAttempts.Select(SettlementLine.From));

        // #3655 — the FIRST attempt under a booking keeps provider ref == subject ref, unchanged (every
        // existing caller, test, and support query assumes this for the common case). Only a RETRY — the
        // most recent attempt existing and not Pending, i.e. Expired or Failed — mints its own distinct
        // reference (ADR-0017's "keeping its own unique provider-facing reference"), because reusing the
        // old one would collide with `uq_payments_tenant_order_id` on the very row this refusal just walked
        // past.
        var providerOrderRef = mostRecentAttempt is null
            ? command.OrderId
            : LiqPayAttemptReference.NewRetryRef(command.OrderId);

        var payment = Payment.Create(command.TenantId, order.Id, order.PayerFor(command.ClientId), providerOrderRef,
            command.AmountKopecks, command.Description, provider: PaymentProvider.LiqPay,
            clientDisplayName: command.ClientDisplayName);
        if (command.Visitor is { } visitor)
            payment.RecordConversionVisitor(visitor);
        await _repository.AddAsync(payment, cancellationToken).ConfigureAwait(false);

        // #4612 — the duplicate guard above is a READ, so two concurrent FIRST attempts for one booking
        // both find no prior attempt, both keep provider ref == subject ref (the line above), and both
        // arrive here. The loser trips uq_payments_tenant_order_id, and before this it escaped as a
        // DbUpdateException: an unhandled 500 on the rail that carries client prepay, where a double-tap
        // on «Оплатити» is the ordinary case rather than an edge one. It now gets the same refusal the
        // sequential duplicate gets, twelve lines up.
        //
        // A RETRY cannot reach this: it mints its own reference, which is what that branch exists for.
        if (!await _repository.TrySaveChangesAsync(payment, cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException(DomainErrorCodes.Payment.OrderIdExists);

        // #3637 — shared with the resume path so the two payloads cannot drift apart; a resumed checkout is
        // only the SAME charge for as long as it is byte-identical to the one first issued.
        //
        // #3655 — the order_id LiqPay is handed here MUST be the provider ref, not the subject ref: LiqPay
        // echoes this value back verbatim on its callback, and ProcessLiqPayCallbackHandler resolves the
        // Payment row by matching on it. Sending the subject ref on a retried attempt would make its
        // callback resolve to nothing (or to the wrong row).
        var payload = LiqPayCheckoutPayload.Build(
            credential.PublicKey, providerOrderRef, command.AmountKopecks, command.Description,
            command.CallbackUrl, command.ReturnUrl, command.SaveCard);

        var data = _signature.EncodeData(payload);
        var sig = _signature.ComputeSignature(data, credential.PlaintextCredential);

        return new LiqPayCheckoutResult(data, sig, payment.Id.Value);
    }

    // The ORDER PAYEE's entitlement (DEC-094 rule 7), not the tenant's — a practitioner-owned connection
    // (DEC-095) has no tenant to read.
    // D52-X66 / DEC-433 (#12216) — which charges are checked. Flag off: only a brand-new order (the Pro gate, unchanged). Flag on: every order that has
    // no online attempt yet, so the limit holds for an order the outbox provisioned before anyone paid; an order with one is a started payment.
    private async Task<bool> MustCheckOnlineChargeAsync(Order? existingOrder, TenantId tenant, CancellationToken cancellationToken)
    {
        if (existingOrder is null)
            return true;

        if (_onlineQuota is not { LimitsOn: true })
            return false;

        var attempts = await _repository.GetByOrderAsync(existingOrder.Id, tenant, cancellationToken).ConfigureAwait(false);
        return !attempts.Any(OnlinePaymentQuota.IsOnlineAttempt);
    }

    // D52-X66 / DEC-433 (#12216) — the quota answers both ways: with Release.Platform.ProLimits off it is the Pro gate above, on it is the monthly
    // online-payment limit. A handler built without one (the test doubles that predate it) keeps the Pro gate.
    private async Task EnsureNewOnlineOrderAllowedAsync(ConnectionOwner payee, bool onSiteAlternative, CancellationToken cancellationToken)
    {
        if (_onlineQuota is not null)
        {
            await _onlineQuota.EnsureNewOnlineOrderAllowedAsync(payee, onSiteAlternative, cancellationToken).ConfigureAwait(false);
            return;
        }

        var isPro = payee.Kind == ConnectionOwnerKind.Studio
            ? await _entitlements.IsProAsync(new TenantId(payee.Id), cancellationToken).ConfigureAwait(false)
            : await _entitlements.IsProAsync(new PlatformActorId(payee.Id), cancellationToken).ConfigureAwait(false);
        if (!isPro)
            throw new InvalidOperationException(DomainErrorCodes.Platform.ProRequired);
    }
}
