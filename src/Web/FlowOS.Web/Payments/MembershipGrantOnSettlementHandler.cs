// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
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
/// #3737 / #3820 — the money for a membership purchase landed, so the client gets their membership.
///
/// <para><b>Shared by every way money can land</b>, because the reaction is identical and the question the
/// client asks is "did I pay", not "through which provider". #3737 wired only <c>PaymentCompleted</c> —
/// raised by <c>Payment.MarkCompleted</c>, the LiqPay settlement alone — and the other three settling
/// transitions (<c>MarkCompletedByMonobank</c>, <c>Accept</c> for staff-recorded cash and comps,
/// <c>MarkPosChargeCompleted</c>) raise their own events, which reached nobody: the money was on the books
/// and the purchase stayed <c>Requested</c> forever, with no membership and no error (#3820).</para>
///
/// <para>The subclasses supply only the event type. One base rather than four copies, for the reason
/// <see cref="MembershipPurchaseCancellationHandler"/> gives on the cancellation half: four copies of this
/// much idempotency and snapshot reasoning are four chances to drift.</para>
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
///
/// <para><b>A comp grants the membership too, deliberately.</b> <c>RecordCompCommand</c> settles through
/// the same <c>Payment.Accept</c> as recorded cash, so this handler treats it as money landing even though
/// nothing changed hands. That is the intent: a comp is a staff member deciding this client is entitled,
/// and the sibling cancellation handler already reads <c>Accepted</c> as settled (it declines to void such
/// an order). What separates them — owing money back — is the refund half, not the grant half.</para>
/// </remarks>
public abstract class MembershipGrantOnSettlementHandler : IOutboxEventHandler
{
    private readonly IMembershipPurchaseRepository _purchases;
    private readonly IMembershipRepository _memberships;
    private readonly IMembershipGiftRepository _gifts;
    private readonly StudioTime _studioTime;
    private readonly ILogger _logger;

    protected MembershipGrantOnSettlementHandler(
        IMembershipPurchaseRepository purchases,
        IMembershipRepository memberships,
        IMembershipGiftRepository gifts,
        StudioTime studioTime,
        ILogger logger)
    {
        _purchases = purchases;
        _memberships = memberships;
        _gifts = gifts;
        _studioTime = studioTime;
        _logger = logger;
    }

    public abstract string EventType { get; }

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        // One payload type reads all four events: System.Text.Json ignores members the target does not
        // declare, and what the extra ones carry (a payment method, a Monobank invoice id) is provider
        // bookkeeping this reaction has no use for.
        var payload = JsonSerializer.Deserialize<SettlementPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.payment_settlement_unreadable");

        // Every consumer sees every payment, so "not mine" — a booking payment, a shop order — is the
        // ordinary answer here, not an error.
        if (!MembershipPurchaseOrderId.TryParsePurchaseId(payload.OrderId, out var purchaseId))
            return;

        var tenantId = new TenantId(payload.TenantId.Value);

        var purchase = await _purchases
            .FindAsync(new MembershipPurchaseId(purchaseId), tenantId, cancellationToken)
            .ConfigureAwait(false);

        if (purchase is null)
        {
            // #10905 — money for a membership purchase that no longer exists (or never did on this tenant): no grant, and nothing else would say so.
            _logger.LogWarning(
                "{EventType} for payment {PaymentId} (order {OrderId}, tenant {TenantId}) found no membership purchase {PurchaseId}; no membership granted.",
                EventType, payload.PaymentId.Value, payload.OrderId, tenantId.Value, purchaseId);
            return;
        }

        // The outbox delivers AT LEAST ONCE (ADR-0015), so this handler will see the same event twice and
        // the second delivery must not hand the client a second membership. The status is read here rather
        // than leaning on MembershipPurchase.Complete's idempotency, because by the time Complete could
        // refuse the duplicate the extra Membership has already been created and added.
        //
        // Since #3820 this guard also carries a case redelivery never produced: two DIFFERENT settlement
        // events on one purchase. A single Payment can raise only one of the four (each transition demands
        // IsSettleable and leaves a terminal status), but a second Payment row against the same order can —
        // a client paying cash at the desk for a checkout that then settles online. Whichever drains first
        // grants the membership; the other finds Completed here and stops.
        if (purchase.Status == MembershipPurchaseStatus.Completed)
        {
            _logger.LogInformation(
                "Ignoring {EventType} for membership purchase {PurchaseId}: already completed as membership {MembershipId}, gift {GiftId}.",
                EventType, purchaseId, purchase.MembershipId?.Value, purchase.GiftId?.Value);
            return;
        }

        // Money landed on a purchase that was already abandoned — a completion racing a failure/expiry
        // notice, or a provider settling after our expiry window (Payment.IsSettleable admits Expired, so a
        // late LiqPay callback genuinely can do this). The aggregate refuses it
        // (membership.purchase_cancelled) and that refusal is honoured as a no-op rather than a throw: an
        // outbox handler that throws jams this row's retries forever while the drainer re-delivers it.
        //
        // This handler records no refund itself — it must stay free of Payments' repositories. The obligation
        // is written by two siblings that react to the same event: #3821's PaymentRefundOwedOnSettlementOfVoidedOrder
        // family when the ORDER is voided, and #8657's PaymentRefundOwedOnSettlementOfCancelledMembershipPurchase
        // family when the purchase was cancelled with its order left standing. Each marks the payment
        // RefundOwed, which raises the host alert. Do not soften this to Information: the client has paid for
        // nothing, and this is the line that says which purchase.
        if (purchase.Status == MembershipPurchaseStatus.Cancelled)
        {
            _logger.LogWarning(
                "{EventType} arrived for membership purchase {PurchaseId}, which is already cancelled ({Reason}) — no membership granted; the payments handlers record the refund obligation, so check this order's payment is RefundOwed.",
                EventType, purchaseId, purchase.CancellationReason);
            return;
        }

        var completedAt = DateTimeOffset.UtcNow;

        // D52-X39 (#11551) — a gift: the payer gets no membership. The gift is issued from the purchase's snapshot, valid from the payment's instant, and saved with the purchase for the same reason the
        // membership is below. Never gated by the release flag: money that landed is honoured whatever the flag says now.
        if (purchase.IsGift)
        {
            var gift = purchase.IssueGift(GiftCode.New(), payload.OccurredAt, completedAt,
                payload.ConfirmedBy is { } by ? new PlatformActorId(by.Value) : null);
            await _gifts.AddAsync(gift, cancellationToken).ConfigureAwait(false);
            await _purchases.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            _logger.LogInformation(
                "Membership purchase {PurchaseId} completed after {EventType} — gift {GiftId} issued, valid until {ValidUntil:yyyy-MM-dd}.",
                purchaseId, EventType, gift.Id.Value, gift.ValidUntil);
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
        var (validFrom, validUntil, termStartLatestOn) = purchase.TermWindowFrom(firstDay);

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
            purchasedAt: payload.OccurredAt,
            scope: purchase.Scope,
            pauseDaysAllowed: purchase.PauseDaysAllowed,
            termStartLatestOn: termStartLatestOn,
            sourcePlanId: purchase.PlanId.Value);

        await _memberships.AddAsync(membership, cancellationToken).ConfigureAwait(false);
        purchase.Complete(membership.Id, completedAt);

        // ONE SaveChanges for both aggregates, deliberately. Both repositories resolve the same scoped
        // MembershipsDbContext, so this is a single transaction: the membership exists iff the purchase
        // records it. Saving them separately would open a window where a crash leaves a membership the
        // purchase does not know about — and the redelivery that follows would create a SECOND one, since
        // the status guard above would still read Requested.
        await _purchases.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        _logger.LogInformation(
            "Membership purchase {PurchaseId} completed after {EventType} — membership {MembershipId} granted, valid {ValidFrom:yyyy-MM-dd}..{ValidUntil:yyyy-MM-dd}.",
            purchaseId, EventType, membership.Id.Value, validFrom, validUntil);
    }

    private sealed record SettlementPayload(
        GuidValue TenantId, GuidValue PaymentId, string OrderId, DateTimeOffset OccurredAt, GuidValue? ConfirmedBy = null);

    private sealed record GuidValue(Guid Value);
}
