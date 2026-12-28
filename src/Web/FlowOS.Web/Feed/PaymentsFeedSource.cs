// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Leasing;
using FlowOS.Web.Payments;
using FlowOS.Web.Practitioner;

namespace FlowOS.Web.Feed;

// «Оплати» (#2326; widened onto the feed's own time axis by #2479). The cell is a WINDOW over the
// tenant's payments, every status — not a pending-only to-do list:
//
//   pending  → above «зараз»: the operator's next move (Accept), newest first;
//   settled  → below it: history (accepted · failed · refunded), the scroll-back that used to be a
//              separate /admin/payments table with a status filter.
//
// That is the same law Актуальне already carries (future commitments above, the past below), applied
// to payments — not a new mechanism. A payment's STATUS is what places it on the axis and decides its
// next move, which is why the source must not filter by status: doing so would throw away the fact the
// cell is built on (#2443 — the row's context slot was uninformative precisely because the status was
// constant here).
internal sealed class PaymentsFeedSource
{
    private readonly IHostPaymentClient _payments;
    private readonly IRentChargeClient _rentCharges;

    public PaymentsFeedSource(IHostPaymentClient payments, IRentChargeClient rentCharges)
    {
        _payments = payments;
        _rentCharges = rentCharges;
    }

    public async Task<IReadOnlyList<IEventFeedItem>> GetAsync(
        TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        var payments = await _payments
            .GetInWindowAsync(tenantId.Value, from, to, cancellationToken).ConfigureAwait(false);

        // #3478 — money the studio has NOT received belongs in the same list as money it has. Until now
        // this cell read Payment rows only, so a participant who owes for a class appeared in no money
        // view at all: the debt was an inference across three modules rather than a row. Debt rows are
        // merged here rather than given a section of their own — two competing places to look is how a
        // debt goes unnoticed, which is the defect (canon: components/DebtDetail/spec.md).
        var debts = await _payments
            .GetOutstandingInWindowAsync(tenantId.Value, from, to, cancellationToken).ConfigureAwait(false);

        // #3638 — ONE OBLIGATION IS ONE ROW. A Pending payment settles nothing by design (an attempt in
        // flight is not a payment), so its order is still outstanding and BOTH queries returned it: the
        // host saw «Очікує» and «Не оплачено» for one student's one unpaid class — and, because the two
        // rows name the client through different id spaces (booking.client_id is the CRM client,
        // payments.client_id the linked actor), they did not even read as the same person.
        //
        // The payment row is kept because it carries the live attempt and the move that follows it. The
        // debt row is dropped because its key CANNOT WORK here: DebtDetail's «Записати» calls
        // RecordOfflineAsync under the order's subject ref, and RecordOfflinePaymentHandler refuses with
        // payment.checkout_still_open while an attempt under it is in flight (DEC-150). So this removes a
        // key that would be offered and then refused (§6b), not information.
        //
        // Nothing has to put the debt back: once the attempt expires or fails it settles nothing and is
        // no longer in flight, so the order returns to this list on the next read.
        //
        // #4642 — rent the studio is OWED, the landlord half of DEC-096. Merged the same way debts are:
        // one list of what needs attention, not a separate place a receivable can go unnoticed. The
        // window is applied INSIDE the client (it resolves payer names only for the windowed rows) —
        // resolving a name for every row in the landlord's whole history before throwing most of them
        // away would be real, avoidable work on every load.
        var rentCharges = await _rentCharges
            .GetForLandlordAsync(tenantId, from, to, cancellationToken).ConfigureAwait(false);

        // #4904 — money the studio collected TWICE for one order. Merged the same way debts and rent
        // charges are: one list, not a fourth competing place to look (canon: components/CreditDetail
        // /spec.md). Deliberately NOT passed `from`/`to`: GetOverSettledOrdersQuery has no window of its
        // own, and a credit does not age out the way a debt does (see the query's own remark).
        var credits = await _payments
            .GetOverSettledAsync(tenantId.Value, cancellationToken).ConfigureAwait(false);

        // #5698 — Payment/Debt/Credit deliberately stay face-less: each row's subject is the settlement
        // RECORD (a status, an amount owed, an over-settlement), not necessarily one identifiable payer —
        // PaymentFeedItem's own view doesn't even carry a client id (see ToDto below). RentChargeFeedItem is
        // the one payment-family row whose eyebrow names an entity (the payer), and its face rides in on the
        // DTO already (RentChargeDto.PayerFaceRef, resolved by RentChargeClient.GetForLandlordAsync).
        return payments.Select(p => (IEventFeedItem)new PaymentFeedItem(ToDto(p)))
            .Concat(debts.Where(d => !d.HasSettlementInFlight).Select(d => (IEventFeedItem)new DebtFeedItem(d)))
            .Concat(rentCharges.Select(r => (IEventFeedItem)new RentChargeFeedItem(r, r.PayerFaceRef)))
            .Concat(credits.Select(c => (IEventFeedItem)new CreditFeedItem(c)))
            .OrderByDescending(i => i.FeedTime)
            .ToList();
    }

    // #7354 (D18-H4) — «Оплати → Оренда»: the head's two figures first, then every charge still Due (newest first), then the month's history. The month and the figures are
    // the client's, read in the studio's zone; a failed read degrades the view to empty like every source of the cell (the caller's SafeLoadAsync).
    public async Task<IReadOnlyList<IEventFeedItem>> GetRentLedgerAsync(TenantId tenantId, CancellationToken cancellationToken)
    {
        var ledger = await _rentCharges.GetLedgerAsync(tenantId, cancellationToken).ConfigureAwait(false);
        return
        [
            new RentLedgerSummaryItem(ledger.DueTotalKopecks, ledger.SettledInMonthKopecks, ledger.Year, ledger.MonthNumber),
            .. ledger.Due.OrderByDescending(c => c.RecordedAt).Select(c => (IEventFeedItem)new RentLedgerRowItem(c)),
            .. ledger.Month.OrderByDescending(c => c.SettledAt ?? c.WaivedAt ?? c.CancelledAt ?? c.RecordedAt).Select(c => (IEventFeedItem)new RentLedgerRowItem(c)),
        ];
    }

    // HostPaymentView (the Web-layer client's own view) deliberately doesn't carry ClientId — the only
    // PaymentDto field PaymentFeedItem never reads is ClientId, so a placeholder Guid.Empty here is
    // inert, not a lossy conversion. FailureCode still has no HostPaymentView equivalent;
    // FailedAt and Provider do since #6317, which renders them on PaymentDetail's record rows. Widen
    // HostPaymentView rather than reaching past it (#2479).
    private static PaymentDto ToDto(HostPaymentView view) => new(
        view.PaymentId, view.OrderId, ClientId: Guid.Empty, view.AmountKopecks,
        view.Description, view.Status, view.CreatedAt,
        view.CompletedAt, view.FailedAt, FailureCode: null,
        view.ClientDisplayName, view.AcceptedAt, view.AcceptedMethod,
        view.RefundedAt, view.RefundReason, view.RefundOwedAt, view.Kind, view.Provider, ReturnedKopecks: view.ReturnedKopecks, RefundDueKopecks: view.RefundDueKopecks);
}
