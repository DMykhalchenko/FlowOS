using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Payments;

/// <summary>
/// #3737 — the money for a membership purchase landed, so the client gets their membership.
///
/// <para><b>The first consumer of <c>PaymentCompleted</c> in the codebase.</b> The event has been raised
/// and drained since ADR-0015, and reached nobody (#3639); this closes that gap for one event type, not
/// for all of them.</para>
/// </summary>
/// <remarks>
/// <para>Web layer, for the reason every outbox consumer here is: Payments must not reference Memberships
/// and Memberships must not reference Payments, and this reaction needs both (#1904).</para>
///
/// <para><b>The membership is created through the ordinary <see cref="Membership.Create"/> factory</b>
/// (owner ruling on #3642) — byte-for-byte the same kind of row a staff member creates by hand. Nothing
/// downstream learns that purchases exist, which is the point: no consumption rule, admin view or CRM
/// query needs a second case for "bought online".</para>
///
/// <para><b>Every term comes from the purchase's frozen SNAPSHOT, never from the live plan.</b> The plan
/// can be re-priced or withdrawn between the client pressing "buy" and their payment landing, and reading
/// it here would grant terms the client never saw while charging the price they did.</para>
/// </remarks>
public sealed class MembershipOnPaymentCompletedHandler : IOutboxEventHandler
{
    private readonly IMembershipPurchaseRepository _purchases;
    private readonly IMembershipRepository _memberships;
    private readonly StudioTime _studioTime;
    private readonly ILogger<MembershipOnPaymentCompletedHandler> _logger;

    public MembershipOnPaymentCompletedHandler(
        IMembershipPurchaseRepository purchases,
        IMembershipRepository memberships,
        StudioTime studioTime,
        ILogger<MembershipOnPaymentCompletedHandler> logger)
    {
        _purchases = purchases;
        _memberships = memberships;
        _studioTime = studioTime;
        _logger = logger;
    }

    public string EventType => "FlowOS.Modules.Payments.Domain.Events.PaymentCompleted";

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<PaymentCompletedPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.payment_completed_unreadable");

        // Every consumer sees every payment, so "not mine" — a booking payment, a shop order — is the
        // ordinary answer here, not an error.
        if (!MembershipPurchaseOrderId.TryParsePurchaseId(payload.OrderId, out var purchaseId))
            return;

        var tenantId = new TenantId(payload.TenantId.Value);

        var purchase = await _purchases
            .FindAsync(new MembershipPurchaseId(purchaseId), tenantId, cancellationToken)
            .ConfigureAwait(false);

        if (purchase is null)
            return;

        // The outbox delivers AT LEAST ONCE (ADR-0015), so this handler will see the same event twice and
        // the second delivery must not hand the client a second membership. The status is read here rather
        // than leaning on MembershipPurchase.Complete's idempotency, because by the time Complete could
        // refuse the duplicate the extra Membership has already been created and added.
        if (purchase.Status == MembershipPurchaseStatus.Completed)
        {
            _logger.LogInformation(
                "Ignoring PaymentCompleted for membership purchase {PurchaseId}: already completed as membership {MembershipId}.",
                purchaseId, purchase.MembershipId?.Value);
            return;
        }

        // Money landed on a purchase that was already abandoned — a completion racing a failure/expiry
        // notice, or a provider settling after our expiry window (Payment.IsSettleable admits Expired, so a
        // late LiqPay callback genuinely can do this). The aggregate refuses it
        // (membership.purchase_cancelled) and that refusal is honoured as a no-op rather than a throw: an
        // outbox handler that throws jams this row's retries forever while the drainer re-delivers it.
        //
        // NOTHING AUTOMATICALLY REFUNDS THIS, and the warning says so rather than naming a path that would
        // handle it. PaymentRefundOwedOnOrderVoidedHandler already ran when the order was voided, at which
        // point there were no settlements to owe back; no consumer re-examines a voided order after a later
        // completion. So this log line is currently the ONLY trace — deliberately a warning, and #3821 is
        // the missing reaction (a settlement landing on a VOIDED order should raise refund-owed, which is
        // not membership-specific). Do not soften it to Information on the assumption that something
        // downstream catches it.
        if (purchase.Status == MembershipPurchaseStatus.Cancelled)
        {
            _logger.LogWarning(
                "PaymentCompleted arrived for membership purchase {PurchaseId}, which is already cancelled ({Reason}) — no membership granted and NO refund is recorded automatically; this client has paid for nothing until someone acts.",
                purchaseId, purchase.CancellationReason);
            return;
        }

        // The day the client PAID, as the studio counts days — not the day this row happened to drain.
        //
        // Both halves of that matter. Studio-zone (#3058) because `DateTime.UtcNow.Date` is a different day
        // for three hours every Kyiv evening, so a membership bought at 22:30 would start and expire a day
        // early. StudioTime is reused rather than re-derived; the ReleaseSeatOnPaymentExpiryHandler /
        // PaymentExpiryWorker pair the DoD asked about turned out to carry no studio-local-today mechanism
        // at all — both work in raw UTC instants, because a TTL is a duration and never asks what day it is.
        //
        // And the PAYMENT's instant, not `Today`, because the drain is not the purchase: a payment landing
        // at 23:58 whose row drains after midnight — an ordinary retry after a transient failure, and
        // OutboxDrainer retries up to 5 times — would issue a one-day pass for TOMORROW, unusable for the
        // class it was bought for. Anchoring here makes the window as deterministic as PurchasedAt below;
        // a redelivery re-computes the same days rather than whatever days it drains on.
        //
        // The window itself is NOT converted to a studio wall-clock instant: a membership boundary is a
        // DAY LABEL, not a moment (#3066/#3077), and converting it would move a one-day pass onto the
        // previous UTC day. Only the question "which day is it" is zone-sensitive.
        var firstDay = DateOnly.FromDateTime(_studioTime.ToDisplay(payload.OccurredAt).Date);
        var (validFrom, validUntil) = purchase.ValidityWindowFrom(firstDay);

        var membership = Membership.Create(
            tenantId,
            purchase.ClientId,
            purchase.PlanName,
            purchase.InitialVisits,
            validFrom,
            validUntil,
            purchase.IsUnlimited,
            // #3744 — the acquisition MOMENT, and it breaks the tie when two of this client's memberships
            // expire on the same day. The payment's own timestamp, not UtcNow: a redelivered or slowly
            // drained event must not order this purchase after one that was genuinely bought later.
            purchasedAt: payload.OccurredAt);

        await _memberships.AddAsync(membership, cancellationToken).ConfigureAwait(false);
        purchase.Complete(membership.Id, DateTimeOffset.UtcNow);

        // ONE SaveChanges for both aggregates, deliberately. Both repositories resolve the same scoped
        // MembershipsDbContext, so this is a single transaction: the membership exists iff the purchase
        // records it. Saving them separately would open a window where a crash leaves a membership the
        // purchase does not know about — and the redelivery that follows would create a SECOND one, since
        // the status guard above would still read Requested.
        await _purchases.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        _logger.LogInformation(
            "Membership purchase {PurchaseId} completed — membership {MembershipId} granted, valid {ValidFrom:yyyy-MM-dd}..{ValidUntil:yyyy-MM-dd}.",
            purchaseId, membership.Id.Value, validFrom, validUntil);
    }

    private sealed record PaymentCompletedPayload(
        GuidValue TenantId, GuidValue PaymentId, string OrderId, DateTimeOffset OccurredAt);

    private sealed record GuidValue(Guid Value);
}
