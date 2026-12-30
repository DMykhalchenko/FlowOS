// SPDX-License-Identifier: Apache-2.0
using CrmClientId = FlowOS.Modules.CRM.Domain.ValueObjects.ClientId;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Compliance.Application.Commands;
using FlowOS.Modules.Compliance.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.CRM;
using FlowOS.Web.Payments;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Practitioner;

// #3478 — an order with an unsettled balance: what the studio is owed. Deliberately NOT a
// HostPaymentView with a flag — a debt is the ABSENCE of a settlement, and dressing it as a payment
// would mean every count of payments silently includes what nobody paid (canon: DebtDetail spec).
public sealed record HostDebtView(
    Guid OrderId,
    string SubjectRef,
    Guid ClientId,
    string Description,
    long AmountDueKopecks,
    long SettledKopecks,
    long OutstandingKopecks,
    DateTimeOffset CreatedAt,
    string? ClientDisplayName,
    // #3638 — a settlement attempt is already running against this order. The feed drops such a row: its
    // payment row already stands for the obligation, and DebtDetail's «Записати» would be refused here.
    bool HasSettlementInFlight,
    // #6748 — the owning studio's name; set only by the payee-scoped read (TeacherPaymentClient), like HostPaymentView.
    string? StudioName = null,
    // #9386 — when the class behind the debt ended; null for a debt that is not a booking's or whose slot is gone. «Старіші за місяць» counts from it.
    DateTimeOffset? ClassEndUtc = null,
    // #9386 — a reminder can be asked for this debt (Order.ReminderRefusal is null). False for a lapsed or expired one: it stays on the list as a debt, without «Нагадати».
    bool Remindable = true,
    // #9392 — the debt is a shop order that still waits for this money, so «Скасувати борг» cancels the order too and the sheet says so.
    bool ShopOrderWaiting = false);

// #4904 — an order that has been settled TWICE, the inverse of HostDebtView. Deliberately NOT a
// HostDebtView with a negative sign — a credit's next move (give it back / apply elsewhere / keep and
// record why) differs from a debt's, so it is its own kind (canon: CreditDetail spec).
public sealed record HostCreditView(
    Guid OrderId,
    string SubjectRef,
    Guid ClientId,
    string Description,
    long AmountDueKopecks,
    long SettledKopecks,
    // Negative by construction — see GetOverSettledOrdersQuery's own remark.
    long OutstandingKopecks,
    DateTimeOffset CreatedAt,
    string? ClientDisplayName,
    // #6748 — as HostDebtView.StudioName.
    string? StudioName = null,
    // #10828 layer 4d — as HostDebtView.ClassEndUtc: the day of the class the order is for, the sub-line of the sheet's head.
    DateTimeOffset? ClassEndUtc = null);

// #5098 — Kind carries the settlement's OWN kind (Charge/Refund/etc.), never to be confused with Status: a
// Refund-kind row reads Status "Completed" once MarkRefundConfirmed runs, identically to an ordinary
// completed charge, so Status alone cannot tell a payment received from money paid back.
public sealed record HostPaymentView(
    Guid PaymentId,
    string OrderId,
    long AmountKopecks,
    string Description,
    string Status,
    string? ClientDisplayName,
    DateTimeOffset CreatedAt,
    DateTimeOffset? AcceptedAt,
    string? AcceptedMethod,
    DateTimeOffset? RefundedAt,
    string? RefundReason,
    DateTimeOffset? RefundOwedAt,
    string Kind,
    // #5388 — a payment settled without a host present — online (Monobank/LiqPay) or an in-person POS
    // terminal charge (#2872) — settles via MarkCompleted*/MarkPosChargeCompleted, never Accept, so it
    // carries CompletedAt and no AcceptedAt. Omitting it here left PaymentDetail's settled sheet with
    // nothing to render for every such payment.
    DateTimeOffset? CompletedAt,
    // #6142 — the CRM client's own contact fields, resolved ONLY by the single-item GetAsync below (the
    // detail sheet's own fetch), never by GetInWindowAsync's batch: the feed row and the detail sheet
    // resolve the client independently, and only the sheet's fetch is widened. Trailing + defaulted so
    // every existing ToView(PaymentDto) call (the window/pending paths) is unchanged — they simply never
    // set these three, and PaymentFeedItem's own row-level ClientId stays Guid.Empty regardless
    // (PaymentsFeedSource.ToDto, #5698). ClientId is Guid.Empty for a payer with no resolvable CRM record
    // (a PlatformActor-kind payer, an erased client, or a missing one) — the same "omit, never a broken
    // link" degradation as an absent phone/email.
    Guid ClientId = default, string? ClientPhone = null, string? ClientEmail = null,
    // #6317 — PaymentDetail's record rows: when a checkout failed, and which rail took the money when no
    // host recorded a method. Both read straight off the aggregate; the window batch carries them too.
    DateTimeOffset? FailedAt = null, string? Provider = null,
    // #6322 — what the payment paid for, as a surface to go to. Resolved ONLY by GetAsync (the sheet's own
    // fetch), from the ORDER's current subject ref — never the payment's ProviderOrderRef, which still names
    // the old booking after a reschedule repointed the order. Null when the subject cannot be resolved.
    PaymentSubjectLink? Subject = null,
    // #6436 — the monobank invoice page of a checkout still in flight, so PaymentDetail can draw its QR again
    // where «Чек» lands. Resolved ONLY by GetAsync, and only while the row is Pending on monobank: a settled
    // invoice's page is not something to hand a client.
    string? MonobankPageUrl = null,
    // #6743 — the owning studio's name, set ONLY by the payee-scoped read (TeacherPaymentClient): a teacher's list
    // spans studios, so each row must say which one. Null on the tenant-scoped reads — every row there is the
    // viewer's own studio, and a constant label on every row is noise.
    string? StudioName = null,
    // #11682 — what went back on this payment already, for a row that is owed back (PaymentDto.FigureKopecks).
    long ReturnedKopecks = 0,
    // #11064 — the studio the payment belongs to, where the read spans studios (a teacher's «Оплати»): the receipt's address names it.
    Guid? TenantId = null,
    // #8702 — PaymentDto.RefundDueKopecks: how much of a row owed back is owed, when the read knows it.
    long? RefundDueKopecks = null,
    // #13873 — whose payment the row is: the CRM client or the account, as the order was keyed. The window reads carry it so «Оплати» can be narrowed to one person;
    // it is not ClientId above, which is a resolved CRM record the sheet may link to.
    Guid PayerId = default);

public interface IHostPaymentClient
{
    Task<IReadOnlyList<HostPaymentView>> GetPendingAsync(Guid tenantId, CancellationToken cancellationToken);

    // The «Оплати» cell's window (#2479): every payment created in [from, to], any status. Pending ones
    // are the operator's next move; settled ones are the history below «зараз».
    Task<IReadOnlyList<HostPaymentView>> GetInWindowAsync(Guid tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);

    // #6142 — PaymentDetail's own fetch: unlike GetInWindowAsync, this resolves the payer's real CRM
    // contact (ClientId/ClientPhone/ClientEmail on the returned view) when the payer is a CRM-kind
    // client with a live, non-erased record. `viewer` is who is looking, for the disclosure-audit write
    // (docs/architecture/privacy-and-compliance.md → Deferred Controls) — written here, at the point of
    // disclosure, only when a contact was actually resolved.
    Task<HostPaymentView?> GetAsync(Guid tenantId, Guid paymentId, PlatformActorId viewer, CancellationToken cancellationToken);

    // #6441 — PaymentDetail's own bounded poll of a pending-online payment, deliberately narrower than
    // GetAsync above: the payment's own fields only, no order-subject resolution, no CRM lookup, and no
    // ContactDisclosure write (GetAsync's disclosure-audit insert is unconditional, never an upsert — a
    // poll ticking every few seconds must not multiply it once per tick for data that does not change
    // with the payment's status anyway). See docs/ui/components/PaymentDetail/spec.md → Behaviour notes.
    Task<PaymentDto?> GetStatusAsync(Guid tenantId, Guid paymentId, CancellationToken cancellationToken);

    // #3478 — what the studio is OWED in the same window the cell already shows. A separate read from
    // GetInWindowAsync because a debt is an ORDER with an unsettled balance, not a Payment: the two are
    // different kinds, and collapsing them would make a debt indistinguishable from a receipt.
    Task<IReadOnlyList<HostDebtView>> GetOutstandingInWindowAsync(Guid tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);

    // #4904 — every order this tenant has settled TWICE, tenant-wide. Deliberately not windowed like
    // GetOutstandingInWindowAsync: GetOverSettledOrdersQuery has no from/to of its own (a credit sitting
    // undetected in the ledger does not become less real for being old), and this client must not impose
    // a window the query was built to reject.
    Task<IReadOnlyList<HostCreditView>> GetOverSettledAsync(Guid tenantId, CancellationToken cancellationToken);

    // #11704 — the credit of ONE over-settled order, for whoever its «Потребує дії» row is: the studio's own, or the signed-in practitioner's when they are the order's payee. Null when it holds no excess for them.
    Task<HostCreditView?> GetCreditAsync(Guid tenantId, Guid orderId, CancellationToken cancellationToken) => throw new NotSupportedException();

    // #10828 layer 4d — the credit sheet's contact row («Зв'язатися»: phone, e-mail, the client card), the same disclosure as
    // GetAsync's but for an ORDER, because an over-settled order has no single payment to name. Null when the payer is not a
    // live CRM client (a person without a card, an erased or missing one): the row is then not drawn. Writes the disclosure audit
    // only when a contact was returned, exactly like GetAsync. Default null so a fake of this interface needs no stub.
    Task<HostClientContact?> GetOrderContactAsync(Guid tenantId, Guid orderId, PlatformActorId viewer, CancellationToken cancellationToken) =>
        Task.FromResult<HostClientContact?>(null);

    Task<Guid> RecordOfflineAsync(Guid tenantId, Guid clientId, string orderId, long amountKopecks, string description, string method, string? clientDisplayName, CancellationToken cancellationToken);

    // #6424 — the desk record sheet's T2P method: unlike RecordOfflineAsync this does not settle immediately,
    // it starts an async monobank Tap-to-Phone attempt and returns the deeplink that opens «Термінал by mono»
    // on the operator's own phone. Refusals (no rail connected, a live attempt already in progress, the
    // platform integratorId not configured) bubble as InvalidOperationException, same as RecordOfflineAsync's
    // own callers already handle.
    Task<bool> HasTerminalRailAsync(Guid tenantId, CancellationToken cancellationToken);

    // #10937 M5 — the host's «Повернути» for a Tap-to-Phone charge (boards RefundSheetTerminal, PaymentDetailTerminal): starts the refund attempt through the terminal and returns the deeplink that opens
    // «Термінал by mono» on the operator's phone. The refund settles later, on the bank's own status (ConfirmMonobankTerminalRefundCommand); until then the original row reads «повертається».
    Task<HostTerminalRefundResult> StartTerminalRefundAsync(
        Guid tenantId, Guid paymentId, string reason, string callbackUrlBase, string? returnUrlBase, CancellationToken cancellationToken);

    // #10937 layer 7 (boards RefundUnconfirmed, DeskRefundUnconfirmed) — the refund attempt of this payment that the provider could not confirm for the configured time and that waits for the host's decision,
    // or null. Default null so a fake of this interface needs no stub.
    Task<PaymentDto?> GetUnconfirmedRefundAsync(Guid tenantId, Guid paymentId, CancellationToken cancellationToken) => Task.FromResult<PaymentDto?>(null);

    // #7600 — why a refund of this payment cannot be made (the error code the refund would refuse with), or null when it can. Default null so a fake of this interface needs no stub.
    Task<string?> GetRefundUnavailableReasonAsync(Guid tenantId, Guid paymentId, CancellationToken cancellationToken) => Task.FromResult<string?>(null);

    // #10937 layer 7 — the host's choice: «Повернення пройшло» (`refundMade`) or «Не пройшло». The actor is recorded on the attempt. Default refuses so a fake that is never asked needs no stub.
    Task ResolveUnconfirmedRefundAsync(Guid tenantId, Guid attemptId, bool refundMade, string actorId, CancellationToken cancellationToken) => throw new NotSupportedException();

    Task<HostTerminalChargeResult> StartTerminalChargeAsync(
        Guid tenantId, Guid clientId, string orderId, long amountKopecks, string description,
        string callbackUrlBase, string? returnUrlBase, string? clientDisplayName, CancellationToken cancellationToken);

    // The same narrow status-only read WalkInPaymentClient's own poll uses (#6424) — never GetAsync, which
    // re-runs order/CRM resolution and the disclosure-audit write on every tick.
    Task<string?> GetTerminalChargeStatusAsync(Guid tenantId, Guid paymentId, CancellationToken cancellationToken);

    // #3416 — the studio waives what this order owes (an invited guest, a make-good, one of their own).
    // Distinct from RecordOffline, which records money RECEIVED: a waiver receives nothing, and the row
    // exists precisely so «free» stops reading as «nobody has settled this yet».
    Task<Guid> RecordCompAsync(Guid tenantId, Guid clientId, string orderId, long amountKopecks, string description, string? clientDisplayName, CancellationToken cancellationToken);
    Task AcceptAsync(Guid tenantId, Guid paymentId, string method, CancellationToken cancellationToken);

    // #3419 ruling #5 — the manual-override path: a host attesting a refund happened out of band, via the
    // provider's own back-office dashboard. No provider call. No UI surface calls this yet (PaymentDetail
    // spec) — it exists for support tooling and is exercised directly at the application layer.
    Task RefundManuallyAsync(Guid tenantId, Guid paymentId, string reason, string actorId, string providerTransactionReference, CancellationToken cancellationToken);

    // D52-X17 / #11261 — the host's «Зарахувати» of a payment that arrived after a refusal (RefundOwed, LateSettlementAfterFailure): the payment is kept as paid. Refusals bubble as InvalidOperationException with a payment.* code:
    // the order's booking is already off the roster, or the order is not a class booking (a membership, a shop order and a walk-in stay «Повернути» only — owner, D52-X17a). Default refuses so a fake that is never asked needs no stub.
    Task CreditLateSettlementAsync(Guid tenantId, Guid paymentId, CancellationToken cancellationToken) => throw new NotSupportedException();

    // #3419 — the host-facing "Повернути" action: calls the real IRefundProvider. Returns the outcome so
    // the caller can distinguish confirmed-success (row is now Refunded), confirmed-rejection, and the
    // ambiguous case (row stays RefundOwed, retry or the reconciliation worker resolves it later).
    Task<HostSettleRefund> SettleRefundAsync(Guid tenantId, Guid paymentId, long? amountKopecks, string reason, CancellationToken cancellationToken);

    // DEC-260 — a cash refund is an attestation, so it records WHO made it: the acting admin, not the studio. The overload without an actor
    // stays for callers that have none; the real client answers it with the studio's id.
    Task<HostSettleRefund> SettleRefundAsync(Guid tenantId, Guid paymentId, long? amountKopecks, string reason, string actorId, CancellationToken cancellationToken)
        => SettleRefundAsync(tenantId, paymentId, amountKopecks, reason, cancellationToken);

    // #8757 — the «Нагадати» pill of a debt row (#7329): ask for ONE reminder to the payer of the order named by `subjectRef`. Never moves money; the Notifications
    // handler turns the announcement into the message. Refusals (too soon, nothing to remind about) bubble as InvalidOperationException with a payment.* code.
    Task RemindAsync(Guid tenantId, string subjectRef, PlatformActorId requestedBy, CancellationToken cancellationToken);

    // #9386 — takes an unpaid order off «Потребує дії» without recording a payment (a test class, a class that no longer matters): Order.Void under the reason `host.dismissed`.
    // Refused with payment.order_has_settlements once money is collected against it. A default so a test double that does not care stays valid.
    Task DismissDebtAsync(Guid tenantId, Guid orderId, CancellationToken cancellationToken) => throw new NotSupportedException();

    // #9386 — «Прибрати»: takes an unpaid order off «Потребує дії» WITHOUT a payment and WITHOUT cancelling the debt (the order still owes the money). A default so a test double stays valid.
    Task HideDebtAsync(Guid tenantId, Guid orderId, CancellationToken cancellationToken) => throw new NotSupportedException();

    // DEC-430 (#12087) — the payee writes off what a part-paid order still owes: one WriteOff row for exactly the remainder, so the order reads settled. Refused with
    // payment.checkout_still_open while an attempt can still settle, payment.order_already_settled when nothing is owed. A default so a test double stays valid.
    Task WriteOffRemainderAsync(Guid tenantId, Guid orderId, CancellationToken cancellationToken) => throw new NotSupportedException();

    // #12087 (D52-X61) — the same write-off from the feed's sheet, which knows the booking's subject reference rather than the order. A default so a test double stays valid.
    Task WriteOffRemainderOfSubjectAsync(Guid tenantId, string subjectRef, CancellationToken cancellationToken) => throw new NotSupportedException();

    // #5883 — records a refund the host has already returned away from FlowOS (cash at the studio) against
    // an over-settled ORDER. No provider call; the ledger reads the refund and the credit disappears.
    Task RecordRefundAsync(Guid tenantId, Guid orderId, long amountKopecks, string reason, string actorId, CancellationToken cancellationToken);
}

public enum HostSettleRefundResult
{
    Confirmed,
    Rejected,
    AwaitingVerification,

    // DEC-260 D23-O2 — appended: the refund was confirmed by the way the studio chose («Куди повертаємо»), or by the same way
    // as the charge because the chosen one could not be honoured; the sheet says which.
    ConfirmedInCash,
    ConfirmedSameWayCashOff,
    ConfirmedSameWayPartial,

    // #11291 — appended: monobank refused the cancel because the acquiring balance cannot cover it; the sheet names the cause and the two ways out.
    RejectedInsufficientFunds,
}

// #6424 — the Start command's own new attempt, for the sheet's poll to watch.
public sealed record HostTerminalChargeResult(Guid PaymentId, string DeeplinkUrl);

// #10937 M5 — the refund attempt the terminal Start command wrote, and the link that opens it on the operator's phone.
public sealed record HostTerminalRefundResult(Guid RefundAttemptId, string DeeplinkUrl);

// A payer's CRM card id and the contact the card holds; either contact may be absent, and the row draws only what is there.
public sealed record HostClientContact(Guid ClientId, string? Phone, string? Email);
