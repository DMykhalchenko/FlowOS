// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Orders;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Queries;

/// <summary>
/// #3637 — hands a payer BACK the checkout they already have, re-derived from the attempt that exists under
/// this subject reference. A query, not a command: it writes nothing — no payment row, no order, no event.
/// </summary>
/// <remarks>
/// <para>
/// It exists because an online payment is single-shot by construction. The provider-facing reference is
/// unique per tenant (ADR-0017 — it is the key a callback matches on), so once
/// <c>GenerateLiqPayCheckoutHandler</c> has written a row under it, every later attempt to open a checkout
/// for that booking is refused with <c>payment.order_id_exists</c>. Before this query that refusal had no
/// counterpart: a student who left the page mid-checkout could never pay for the class again, on any
/// surface, while the seat stayed held and the order stayed owed.
/// </para>
/// <para>
/// The safety of the whole thing rests on it being the SAME payment, not a new one aimed at the same debt:
/// the amount and description come off the existing row rather than from the caller, so a class whose price
/// changed after the student reserved cannot silently restate what they owe — the same rule
/// <c>OrderProvisioner.EnsureAsync</c> follows for the order itself.
/// </para>
/// </remarks>
public sealed record ResumeLiqPayCheckoutQuery(
    TenantId TenantId, string OrderId, string CallbackUrl, string ReturnUrl);

public sealed class ResumeLiqPayCheckoutHandler
{
    private readonly IPaymentRepository _payments;
    private readonly IOrderRepository _orders;
    private readonly ILiqPaySignatureService _signature;
    private readonly IPaymentProviderCredentialResolver _credentialResolver;

    public ResumeLiqPayCheckoutHandler(
        IPaymentRepository payments, IOrderRepository orders, ILiqPaySignatureService signature,
        IPaymentProviderCredentialResolver credentialResolver)
    {
        _payments = payments;
        _orders = orders;
        _signature = signature;
        _credentialResolver = credentialResolver;
    }

    /// <returns>
    /// The existing checkout, or <c>null</c> when there is nothing to resume — no order, no attempt under
    /// this reference, an attempt that is no longer Pending, or a debt already settled. Null is an ordinary
    /// answer here, not a failure: the caller's other route (opening a first checkout) covers the cases this
    /// one declines.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    /// #3881 — the ONE case that is not an ordinary null: a demo tenant's declared placeholder credential
    /// (<c>payment.liqpay_demo_credential</c>), and whatever the credential resolver itself throws
    /// (<c>payment.provider_not_connected</c>) — which it always could, so no caller was ever exception-free
    /// here. A null tells the caller nothing it can show a visitor, and the resulting «спробуйте трохи
    /// згодом» is a promise that tenant will never keep; a code can be said out loud. Callers already catch
    /// <see cref="InvalidOperationException"/> around this call (BookingPage, EventDetail).
    /// </exception>
    public async Task<LiqPayCheckoutResult?> HandleAsync(ResumeLiqPayCheckoutQuery query, CancellationToken cancellationToken)
    {
        var order = await _orders.FindBySubjectRefAsync(query.TenantId, query.OrderId, cancellationToken).ConfigureAwait(false);
        if (order is null)
            return null;

        var settlements = await _payments.GetByOrderAsync(order.Id, query.TenantId, cancellationToken).ConfigureAwait(false);

        // The debt, not the row, decides whether anything is still owed. A rescheduled booking's order carries
        // settlements keyed to the booking it replaced, and paying it twice is #3414 — so this asks the balance
        // in the same words GenerateLiqPayCheckoutHandler does rather than trusting the attempt's own status.
        if (order.IsSettled(settlements.Select(SettlementLine.From)))
            return null;

        // #3655 — the MOST RECENT attempt UNDER THIS SUBJECT REF, not an exact provider-ref string match:
        // since a retried checkout (GenerateLiqPayCheckoutHandler) now mints its own reference distinct from
        // the subject ref, no row's ProviderOrderRef equals `query.OrderId` past the first attempt.
        // `LiqPayAttemptReference.BelongsTo` recognises both the first attempt and any retry under it, while
        // still excluding rows left on this order under a PREVIOUS subject ref (#3443 — a reschedule).
        // `GetByOrderAsync` is already ordered by CreatedAt, so the last matching element is the newest.
        var attempt = settlements.LastOrDefault(p => LiqPayAttemptReference.BelongsTo(p.ProviderOrderRef, query.OrderId));

        // Pending only. An Expired attempt is presumed abandoned by a 24h reaper and a Completed one has
        // nothing to resume; recovering an Expired attempt goes through GenerateLiqPayCheckoutHandler now
        // (#3655), which mints a fresh attempt rather than resuming the stale one — whether LiqPay would
        // still honour a day-old hosted checkout remains a provider question this repository cannot answer.
        if (attempt is null || attempt.Status is not PaymentStatus.Pending)
            return null;

        // #5047 — this handler re-signs a LiqPay payload; a Pending attempt minted by
        // GenerateOnlineCheckoutHandler through monobank instead carries no LiqPay-shaped data to re-sign,
        // and resolving a LiqPay credential for it would either throw `payment.provider_not_connected`
        // (the exact refusal #5047 reports, on this second path) or — worse, if the payee also has LiqPay
        // connected — hand back a checkout for the wrong rail entirely. monobank has no stored page URL to
        // hand back verbatim (unlike LiqPay's payload, which is re-derived from the row, a monobank
        // invoice's hosted URL exists only in the MonobankInvoiceCreated event this repository does not
        // replay), so resuming one is a distinct, not-yet-built capability — null here, same as "nothing to
        // resume", rather than a wrong or broken checkout.
        if (attempt.Provider is not (null or PaymentProvider.LiqPay))
            return null;

        // #4544 — the order's own payee (DEC-094 rule 1), which is what makes this the SAME charge rather
        // than a second one: a resumed checkout re-signed with a different party's key would be a payload
        // LiqPay cannot match to the attempt it already holds.
        var credential = await _credentialResolver.ResolveAsync(order.Payee, PaymentProvider.LiqPay, cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(credential.PublicKey))
            return null;

        // #3881 — a demo tenant's placeholder is refused here too, and THROWS where the line above returns
        // null: a resumed checkout that silently produces nothing renders «спробуйте трохи згодом», which
        // is a promise this tenant will never keep. The callers catch InvalidOperationException and map the
        // code to honest copy; returning null gives them nothing to map. (The empty-key case one line up
        // has the same flaw and is deliberately left alone — it belongs to a misconfigured real studio,
        // not to this fixture, and changing it here would hide a fix behind a demo-tenant bug.)
        if (LiqPayCredential.IsPlaceholderKey(credential.PublicKey))
            throw new InvalidOperationException(DomainErrorCodes.Payment.LiqPayDemoCredential);

        // Amount and description off the ATTEMPT — this is a re-render of that charge, not a fresh one priced
        // at whatever the class costs today. Same #3655 reasoning as Generate: LiqPay must be handed back
        // the reference IT was given (the attempt's own ProviderOrderRef), not the subject ref, or the
        // resumed checkout's callback would resolve to the wrong row (or none).
        var payload = LiqPayCheckoutPayload.Build(
            credential.PublicKey, attempt.ProviderOrderRef, attempt.AmountKopecks, attempt.Description,
            query.CallbackUrl, query.ReturnUrl, saveCard: false);

        var data = _signature.EncodeData(payload);
        var sig = _signature.ComputeSignature(data, credential.PlaintextCredential);

        return new LiqPayCheckoutResult(data, sig, attempt.Id.Value);
    }
}
