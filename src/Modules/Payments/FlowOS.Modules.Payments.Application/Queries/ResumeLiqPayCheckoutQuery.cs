using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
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
    /// one declines, and a surface must be able to ask without handling an exception.
    /// </returns>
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

        // Unique per tenant (uq_payments_tenant_order_id), so at most one row can carry this reference.
        var attempt = settlements.SingleOrDefault(p => p.ProviderOrderRef == query.OrderId);

        // Pending only. An Expired attempt is presumed abandoned by a 24h reaper and a Completed one has
        // nothing to resume; widening this to Expired is a provider question, not a code one (#3637 follow-up).
        if (attempt is null || attempt.Status is not PaymentStatus.Pending)
            return null;

        var credential = await _credentialResolver.ResolveAsync(query.TenantId, PaymentProvider.LiqPay, cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(credential.PublicKey))
            return null;

        // Amount and description off the ATTEMPT — this is a re-render of that charge, not a fresh one priced
        // at whatever the class costs today.
        var payload = LiqPayCheckoutPayload.Build(
            credential.PublicKey, query.OrderId, attempt.AmountKopecks, attempt.Description,
            query.CallbackUrl, query.ReturnUrl, saveCard: false);

        var data = _signature.EncodeData(payload);
        var sig = _signature.ComputeSignature(data, credential.PlaintextCredential);

        return new LiqPayCheckoutResult(data, sig, attempt.Id.Value);
    }
}
