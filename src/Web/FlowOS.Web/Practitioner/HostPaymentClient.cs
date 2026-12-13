// SPDX-License-Identifier: Apache-2.0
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
using CrmClientId = FlowOS.Modules.CRM.Domain.ValueObjects.ClientId;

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
    bool Remindable = true);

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
    Guid? TenantId = null);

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

// Each operation resolves its handlers/repository from a fresh DI child scope instead of
// constructor-injecting them, so overlapping calls from a page and its children never share
// (and race on) the one circuit-scoped DbContext — the hazard behind #2453/#3396. See ADR-0014, #3453.
public sealed class HostPaymentClient : IHostPaymentClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    private readonly IServiceProvider? _circuit;

    // `circuit` IS the circuit's scope: who is signed in is asked of it at the moment of a key press, not held (the scope-isolation guard refuses a held Scoped dependency, ADR-0014).
    public HostPaymentClient(IServiceScopeFactory scopeFactory, IServiceProvider? circuit = null)
    {
        _scopeFactory = scopeFactory;
        _circuit = circuit;
    }

    // D52-X39b (#11551) — who pressed the key of a manual confirmation, read from the circuit that holds this client; null when there is none to ask.
    private Task<FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId?> ConfirmingActorAsync() => SignedInActor.OfAsync(_circuit);

    public async Task<IReadOnlyList<HostPaymentView>> GetPendingAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetPendingPaymentsForHostQueryHandler>();
        var dtos = await handler.HandleAsync(
            new GetPendingPaymentsForHostQuery(new TenantId(tenantId)), cancellationToken).ConfigureAwait(false);
        return dtos.Select(dto => ToView(dto)).ToList();
    }

    public async Task<IReadOnlyList<HostPaymentView>> GetInWindowAsync(
        Guid tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetTenantPaymentsInWindowQueryHandler>();
        var dtos = await handler.HandleAsync(
            new GetTenantPaymentsInWindowQuery(new TenantId(tenantId), from, to), cancellationToken).ConfigureAwait(false);
        return dtos.Select(dto => ToView(dto)).ToList();
    }

    public async Task<IReadOnlyList<HostDebtView>> GetOutstandingInWindowAsync(
        Guid tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetOutstandingOrdersInWindowQueryHandler>();
        var dtos = await handler.HandleAsync(
            new GetOutstandingOrdersInWindowQuery(new TenantId(tenantId), from, to), cancellationToken).ConfigureAwait(false);

        var tenant = new TenantId(tenantId);
        var views = new List<HostDebtView>(dtos.Count);
        var classEnds = await DebtClassEnds.ResolveAsync(scope.ServiceProvider, tenant, [.. dtos.Select(d => d.SubjectRef)], cancellationToken).ConfigureAwait(false);

        foreach (var d in dtos)
        {
            var clientDisplayName = d.ClientDisplayName;

            // #5797 — an order provisioned before #5739 shipped has no ClientDisplayName of its own and
            // nothing re-derives it; resolved here (Web is the composition root — Payments must not
            // reference CRM) and persisted so the next read no longer needs to.
            if (string.IsNullOrWhiteSpace(clientDisplayName) && d.ClientKind == PaymentClientKind.CrmClient)
            {
                var clients = scope.ServiceProvider.GetRequiredService<IClientRepository>();
                var client = await clients.FindAsync(new CrmClientId(d.ClientId), tenant, cancellationToken).ConfigureAwait(false);
                var resolvedName = client is null ? null : $"{client.FirstName} {client.LastName}".Trim();

                if (!string.IsNullOrWhiteSpace(resolvedName))
                {
                    var backfill = scope.ServiceProvider.GetRequiredService<BackfillOrderClientDisplayNameHandler>();
                    await backfill.HandleAsync(
                        new BackfillOrderClientDisplayNameCommand(tenant, new OrderId(d.OrderId), resolvedName),
                        cancellationToken).ConfigureAwait(false);
                    clientDisplayName = resolvedName;
                }
            }

            views.Add(new HostDebtView(
                d.OrderId, d.SubjectRef, d.ClientId, d.Description,
                d.AmountDueKopecks, d.SettledKopecks, d.OutstandingKopecks, d.CreatedAt, clientDisplayName,
                d.HasSettlementInFlight, ClassEndUtc: classEnds.TryGetValue(d.SubjectRef, out var classEnd) ? classEnd : null, Remindable: d.Remindable));
        }

        return views;
    }

    public async Task<IReadOnlyList<HostCreditView>> GetOverSettledAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetOverSettledOrdersQueryHandler>();
        var dtos = await handler.HandleAsync(
            new GetOverSettledOrdersQuery(new TenantId(tenantId)), cancellationToken).ConfigureAwait(false);

        var classEnds = await DebtClassEnds.ResolveAsync(
            scope.ServiceProvider, new TenantId(tenantId), [.. dtos.Select(d => d.SubjectRef)], cancellationToken).ConfigureAwait(false);

        return dtos.Select(d => new HostCreditView(
            d.OrderId, d.SubjectRef, d.ClientId, d.Description,
            d.AmountDueKopecks, d.SettledKopecks, d.OutstandingKopecks, d.CreatedAt, d.ClientDisplayName,
            ClassEndUtc: classEnds.TryGetValue(d.SubjectRef, out var classEnd) ? classEnd : null)).ToList();
    }

    public async Task<HostCreditView?> GetCreditAsync(Guid tenantId, Guid orderId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var tenant = new TenantId(tenantId);
        var acting = await ActingPartyAsync(tenant, new OrderId(orderId), cancellationToken).ConfigureAwait(false);
        if (acting.Kind != ConnectionOwnerKind.Practitioner)
            return (await GetOverSettledAsync(tenantId, cancellationToken).ConfigureAwait(false)).FirstOrDefault(c => c.OrderId == orderId);

        var credits = await sp.GetRequiredService<GetOverSettledOrdersByPayeeQueryHandler>()
            .HandleAsync(new GetOverSettledOrdersByPayeeQuery(acting), cancellationToken).ConfigureAwait(false);
        if (credits.FirstOrDefault(c => c.OrderId == orderId && c.TenantId == tenantId) is not { } d)
            return null;

        var classEnds = await DebtClassEnds.ResolveAsync(sp, tenant, [d.SubjectRef], cancellationToken).ConfigureAwait(false);
        return new HostCreditView(
            d.OrderId, d.SubjectRef, d.ClientId, d.Description, d.AmountDueKopecks, d.SettledKopecks, d.OutstandingKopecks, d.CreatedAt, d.ClientDisplayName,
            ClassEndUtc: classEnds.TryGetValue(d.SubjectRef, out var classEnd) ? classEnd : null);
    }

    // #11704 (INV-PAY-040) — whom the person at the keys acts as on this order's money (PractitionerMoney.ActingParty); the domain refuses whoever is not its payee. Read in a unit of work of its own: a command
    // that takes a lock and reads again would be handed the instance read here, with the values of before the lock.
    private async Task<ConnectionOwner> ActingPartyAsync(TenantId tenant, OrderId orderId, CancellationToken cancellationToken)
    {
        await using var read = _scopeFactory.CreateAsyncScope();
        var order = await read.ServiceProvider.GetRequiredService<IOrderRepository>().FindAsync(orderId, tenant, cancellationToken).ConfigureAwait(false);
        return PractitionerMoney.ActingParty(tenant, order, await ConfirmingActorAsync().ConfigureAwait(false));
    }

    private async Task<ConnectionOwner> ActingPartyOfSubjectAsync(TenantId tenant, string subjectRef, CancellationToken cancellationToken)
    {
        await using var read = _scopeFactory.CreateAsyncScope();
        var order = await read.ServiceProvider.GetRequiredService<IOrderRepository>().FindBySubjectRefAsync(tenant, subjectRef, cancellationToken).ConfigureAwait(false);
        return PractitionerMoney.ActingParty(tenant, order, await ConfirmingActorAsync().ConfigureAwait(false));
    }

    private async Task<ConnectionOwner> ActingPartyOfPaymentAsync(TenantId tenant, PaymentId paymentId, CancellationToken cancellationToken)
    {
        await using var read = _scopeFactory.CreateAsyncScope();
        var payment = await read.ServiceProvider.GetRequiredService<IPaymentRepository>().FindAsync(paymentId, tenant, cancellationToken).ConfigureAwait(false);
        return payment is null ? ConnectionOwner.Studio(tenant) : await ActingPartyAsync(tenant, payment.OrderId, cancellationToken).ConfigureAwait(false);
    }

    public async Task<HostPaymentView?> GetAsync(Guid tenantId, Guid paymentId, PlatformActorId viewer, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var tenant = new TenantId(tenantId);
        var repository = scope.ServiceProvider.GetRequiredService<IPaymentRepository>();
        var payment = await repository.FindAsync(new PaymentId(paymentId), tenant, cancellationToken).ConfigureAwait(false);
        if (payment is null) return null;

        var view = ToView(await PaymentDto.FromAsync(payment, repository, cancellationToken).ConfigureAwait(false));
        if (payment is { Status: PaymentStatus.Pending, Provider: PaymentProvider.Monobank, MonobankPageUrl.Length: > 0 })
            view = view with { MonobankPageUrl = payment.MonobankPageUrl };

        var order = await scope.ServiceProvider.GetRequiredService<IOrderRepository>()
            .FindAsync(payment.OrderId, tenant, cancellationToken).ConfigureAwait(false);
        if (order is not null)
        {
            view = view with
            {
                Subject = await PaymentSubjectLinkResolver.ResolveAsync(
                    scope.ServiceProvider, tenant, order.CurrentSubjectRef, cancellationToken).ConfigureAwait(false),
            };
        }

        // #6142 — only a CRM-kind payer has a CRM record to show; a PlatformActor-kind payer degrades the
        // same way an unresolvable client does (acceptance criteria: omit, never a broken link).
        if (payment.ClientId.AsCrmClientId is { } crmClientId)
        {
            var crm = scope.ServiceProvider.GetRequiredService<ICrmAdminClient>();
            var client = await crm.GetClientAsync(tenant, crmClientId, cancellationToken).ConfigureAwait(false);

            if (client is not null && !client.IsErased)
            {
                view = view with
                {
                    ClientId = client.Id,
                    ClientPhone = string.IsNullOrWhiteSpace(client.Phone) ? null : client.Phone,
                    ClientEmail = string.IsNullOrWhiteSpace(client.Email) ? null : client.Email,
                };

                // Deferred Controls rules #2/#4 — written by the read that returns the data, and only
                // where data was actually returned; a refusal (erased/missing/non-CRM payer) writes
                // nothing.
                var disclosures = scope.ServiceProvider.GetRequiredService<RecordContactDisclosureHandler>();
                await disclosures.HandleAsync(
                    new RecordContactDisclosureCommand(tenant, viewer, DisclosedSubjectRef.ForPayment(paymentId)),
                    cancellationToken).ConfigureAwait(false);
            }
        }

        return view;
    }

    public async Task<HostClientContact?> GetOrderContactAsync(Guid tenantId, Guid orderId, PlatformActorId viewer, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var tenant = new TenantId(tenantId);
        var order = await scope.ServiceProvider.GetRequiredService<IOrderRepository>()
            .FindAsync(new OrderId(orderId), tenant, cancellationToken).ConfigureAwait(false);
        // #11704 — a practitioner's order: the CRM card is the studio's, and its contact is not handed to the payee, nor the payer's to the studio.
        if (order?.ClientId.AsCrmClientId is not { } crmClientId || PractitionerMoney.PayeeOf(order) is not null)
            return null;

        var client = await scope.ServiceProvider.GetRequiredService<ICrmAdminClient>()
            .GetClientAsync(tenant, crmClientId, cancellationToken).ConfigureAwait(false);
        if (client is null || client.IsErased)
            return null;

        // Written by the read that returns the data, as in GetAsync; a refusal above writes nothing.
        await scope.ServiceProvider.GetRequiredService<RecordContactDisclosureHandler>().HandleAsync(
            new RecordContactDisclosureCommand(tenant, viewer, DisclosedSubjectRef.ForOrder(orderId)),
            cancellationToken).ConfigureAwait(false);

        return new HostClientContact(
            client.Id,
            string.IsNullOrWhiteSpace(client.Phone) ? null : client.Phone,
            string.IsNullOrWhiteSpace(client.Email) ? null : client.Email);
    }

    // #6441 — the sheet's own bounded poll: the payment aggregate's own fields, nothing joined in. No
    // IOrderRepository read (no subject to resolve), no ICrmAdminClient read, no disclosure write — those
    // are GetAsync's job, done once when the sheet opens, not repeated on every poll tick.
    public async Task<PaymentDto?> GetStatusAsync(Guid tenantId, Guid paymentId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IPaymentRepository>();
        var payment = await repository.FindAsync(new PaymentId(paymentId), new TenantId(tenantId), cancellationToken).ConfigureAwait(false);
        return payment is null ? null : await PaymentDto.FromAsync(payment, repository, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Guid> RecordOfflineAsync(Guid tenantId, Guid clientId, string orderId, long amountKopecks, string description, string method, string? clientDisplayName, CancellationToken cancellationToken)
    {
        var tenant = new TenantId(tenantId);
        // #12088 (INV-PAY-040) — the payee of the order records its own money taken by hand; an order not created yet is the studio's own.
        var acting = await ActingPartyOfSubjectAsync(tenant, orderId, cancellationToken).ConfigureAwait(false);
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<RecordOfflinePaymentHandler>();
        var id = await handler.HandleAsync(
            new RecordOfflinePaymentCommand(
                tenant,
                acting,
                PaymentClientId.ForCrmClient(clientId),
                orderId,
                amountKopecks,
                description,
                method,
                clientDisplayName,
                await ConfirmingActorAsync().ConfigureAwait(false)),
            cancellationToken).ConfigureAwait(false);
        return id.Value;
    }

    public async Task<bool> HasTerminalRailAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var connections = await scope.ServiceProvider.GetRequiredService<IPaymentProviderConnectionRepository>()
            .GetByOwnerAsync(ConnectionOwner.Studio(new TenantId(tenantId)), cancellationToken).ConfigureAwait(false);
        return connections.Any(c => c.Status == PaymentProviderConnectionStatus.Connected && c.Provider == PaymentProvider.MonobankTerminal);
    }

    public async Task<HostTerminalChargeResult> StartTerminalChargeAsync(
        Guid tenantId, Guid clientId, string orderId, long amountKopecks, string description,
        string callbackUrlBase, string? returnUrlBase, string? clientDisplayName, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<StartMonobankTerminalChargeHandler>();
        var started = await handler.HandleAsync(
            new StartMonobankTerminalChargeCommand(
                new TenantId(tenantId),
                ConnectionOwner.Studio(new TenantId(tenantId)),
                PaymentClientId.ForCrmClient(clientId),
                orderId,
                amountKopecks,
                description,
                callbackUrlBase,
                returnUrlBase,
                clientDisplayName),
            cancellationToken).ConfigureAwait(false);
        return new HostTerminalChargeResult(started.PaymentId.Value, started.DeeplinkUrl);
    }

    public async Task<HostTerminalRefundResult> StartTerminalRefundAsync(
        Guid tenantId, Guid paymentId, string reason, string callbackUrlBase, string? returnUrlBase, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var tenant = new TenantId(tenantId);
        var acting = await ActingPartyOfPaymentAsync(tenant, new PaymentId(paymentId), cancellationToken).ConfigureAwait(false);
        var handler = scope.ServiceProvider.GetRequiredService<StartMonobankTerminalRefundHandler>();
        var started = await handler.HandleAsync(
            new StartMonobankTerminalRefundCommand(
                tenant, acting, new PaymentId(paymentId), AmountKopecks: null, reason, callbackUrlBase, returnUrlBase),
            cancellationToken).ConfigureAwait(false);
        return new HostTerminalRefundResult(started.RefundAttemptId.Value, started.DeeplinkUrl);
    }

    public async Task<string?> GetRefundUnavailableReasonAsync(Guid tenantId, Guid paymentId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<GetRefundAvailabilityHandler>()
            .HandleAsync(new GetRefundAvailabilityQuery(new TenantId(tenantId), new PaymentId(paymentId)), cancellationToken).ConfigureAwait(false);
    }

    public async Task<PaymentDto?> GetUnconfirmedRefundAsync(Guid tenantId, Guid paymentId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IPaymentRepository>();
        var attempt = await repository.FindUnconfirmedRefundOfAsync(new TenantId(tenantId), new PaymentId(paymentId), cancellationToken).ConfigureAwait(false);
        if (attempt is null)
            return null;

        var dto = PaymentDto.From(attempt);
        if (attempt.ReportedRefundKopecks is not { } reported)
            return dto;

        var original = await repository.FindAsync(new PaymentId(paymentId), new TenantId(tenantId), cancellationToken).ConfigureAwait(false);
        if (original is null)
            return dto;

        var settlements = await repository.GetByOrderAsync(original.OrderId, original.TenantId, cancellationToken).ConfigureAwait(false);
        return dto with { LeftAfterReportedKopecks = RefundLedger.LeftAfterRecording(original, settlements, reported) };
    }

    public async Task ResolveUnconfirmedRefundAsync(Guid tenantId, Guid attemptId, bool refundMade, string actorId, CancellationToken cancellationToken)
    {
        // #12064 (INV-PAY-040) — the signed-in person decides who acts on the refund's money, never the attempt id the sheet passes along.
        var tenant = new TenantId(tenantId);
        var acting = await ActingPartyOfPaymentAsync(tenant, new PaymentId(attemptId), cancellationToken).ConfigureAwait(false);
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<ResolveUnconfirmedRefundHandler>();
        await handler.HandleAsync(new ResolveUnconfirmedRefundCommand(tenant, acting, new PaymentId(attemptId), refundMade, actorId), cancellationToken).ConfigureAwait(false);
    }

    // #11731 (INV-PAY-040) — knowing the id is not enough: a practitioner's money is told to that practitioner, the studio's to a host of that studio; anyone else is answered as if there were no such payment.
    public async Task<string?> GetTerminalChargeStatusAsync(Guid tenantId, Guid paymentId, CancellationToken cancellationToken)
    {
        if (await ConfirmingActorAsync().ConfigureAwait(false) is not { } actor)
            return null;

        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var tenant = new TenantId(tenantId);
        var payment = await sp.GetRequiredService<IPaymentRepository>().FindAsync(new PaymentId(paymentId), tenant, cancellationToken).ConfigureAwait(false);
        if (payment is null)
            return null;

        var practitioner = await PractitionerMoney.PayeeOfOrderAsync(sp.GetRequiredService<IOrderRepository>(), tenant, payment.OrderId, cancellationToken).ConfigureAwait(false);
        var mayRead = practitioner is { } payee
            ? payee == actor
            : await sp.GetRequiredService<FlowOS.Web.Attendance.ITenantHostResolver>().IsHostOfTenantAsync(tenant, actor, cancellationToken).ConfigureAwait(false);
        return mayRead ? payment.Status.ToString() : null;
    }

    public async Task<Guid> RecordCompAsync(Guid tenantId, Guid clientId, string orderId, long amountKopecks, string description, string? clientDisplayName, CancellationToken cancellationToken)
    {
        var tenant = new TenantId(tenantId);
        // #12064 (INV-PAY-040) — the signed-in person decides who waives the money; an order not created yet is the studio's own, as before.
        var acting = await ActingPartyOfSubjectAsync(tenant, orderId, cancellationToken).ConfigureAwait(false);
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<RecordCompHandler>();
        var id = await handler.HandleAsync(
            new RecordCompCommand(
                tenant,
                acting,
                PaymentClientId.ForCrmClient(clientId),
                orderId,
                amountKopecks,
                description,
                clientDisplayName,
                await ConfirmingActorAsync().ConfigureAwait(false)),
            cancellationToken).ConfigureAwait(false);
        return id.Value;
    }

    public async Task AcceptAsync(Guid tenantId, Guid paymentId, string method, CancellationToken cancellationToken)
    {
        var tenant = new TenantId(tenantId);
        // #12088 (INV-PAY-040) — the payee of the order confirms money taken for it.
        var acting = await ActingPartyOfPaymentAsync(tenant, new PaymentId(paymentId), cancellationToken).ConfigureAwait(false);
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<AcceptPaymentHandler>();
        await handler.HandleAsync(new AcceptPaymentCommand(tenant, acting, new PaymentId(paymentId), method, await ConfirmingActorAsync().ConfigureAwait(false)), cancellationToken).ConfigureAwait(false);
    }

    // Layer 1 of #11261 credits a payment whose booking is still on the roster (a class that has begun is never cancelled by the lapse, #5566, so the booking of the 19.11 incident is). A booking the lapse already cancelled
    // and an order it voided need the booking and the order given back — layer 2; until then the answer is a typed refusal and the host keeps «Повернути».
    public async Task CreditLateSettlementAsync(Guid tenantId, Guid paymentId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var tenant = new TenantId(tenantId);

        // #12069 — the order's lock before the first tracked read, the same lock every refund of this row takes (SettleRefundHandler,
        // RefundByChosenWayHandler, StartMonobankTerminalRefundHandler): the check below, the booking or membership given back and the credit's save
        // happen while no refund can be started, and a refund already saved Pending is seen by the check. The credit's save releases it; a refusal
        // releases it when this per-operation scope ends.
        var payments = sp.GetRequiredService<IPaymentRepository>();
        var orders = sp.GetRequiredService<IOrderRepository>();
        var orderId = await payments.FindOrderIdAsync(new PaymentId(paymentId), tenant, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("payment.not_found");
        await orders.LockOrderAsync(tenant, orderId, cancellationToken).ConfigureAwait(false);

        var payment = await payments.FindAsync(new PaymentId(paymentId), tenant, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("payment.not_found");
        var order = await orders.FindAsync(payment.OrderId, tenant, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException(FlowOS.BuildingBlocks.Application.Errors.DomainErrorCodes.Payment.OrderNotFoundForRefund);

        // #11704 — the payee check comes before anything is given back: the steps below save before the command runs.
        var acting = PractitionerMoney.ActingParty(tenant, order, await ConfirmingActorAsync().ConfigureAwait(false));
        order.EnsureActedOnBy(acting);

        // A replay on an already credited row is not asked about its booking again.
        if (payment.CreditedAt is null)
        {
            // #12069 — the payment is asked FIRST: the booking and the purchase below are saved before the credit runs, and a refusal after them
            // (a row refunded or reversed meanwhile — a stale sheet, a second host — or a refund attempt still Pending) left a seat or a membership
            // granted against money that went back. The credit asks again under its own row version.
            var settlements = await payments.GetByOrderAsync(order.Id, tenant, cancellationToken).ConfigureAwait(false);
            payment.EnsureLateSettlementCreditable(settlements);

            if (FlowOS.Web.Payments.MembershipPurchaseOrderId.TryParsePurchaseId(order.CurrentSubjectRef, out var purchaseId))
            {
                await ReopenMembershipPurchaseAsync(sp, order, purchaseId, tenant, cancellationToken).ConfigureAwait(false);
                await sp.GetRequiredService<CreditLateSettlementHandler>()
                    .HandleAsync(new CreditLateSettlementCommand(tenant, acting, new PaymentId(paymentId), await ConfirmingActorAsync().ConfigureAwait(false)), cancellationToken).ConfigureAwait(false);
                return;
            }

            if (!BookingPaymentOrderId.TryParseBookingId(order.CurrentSubjectRef, out var bookingId))
                throw new InvalidOperationException(FlowOS.BuildingBlocks.Application.Errors.DomainErrorCodes.Payment.CreditNotSupportedForSubject);

            var bookings = sp.GetRequiredService<FlowOS.Modules.Booking.Application.Queries.IBookingRepository>();
            var booking = await bookings.FindAsync(new FlowOS.Modules.Booking.Domain.ValueObjects.BookingId(bookingId), tenant, cancellationToken).ConfigureAwait(false);
            if (booking is null)
                throw new InvalidOperationException(FlowOS.BuildingBlocks.Application.Errors.DomainErrorCodes.Payment.CreditNeedsLiveBooking);

            // Layer 2 (D52-X17a): a booking the failed payment's lapse cancelled is given back — a class that has not begun only if its seat is still free, a class that has begun without a seat check.
            // One the person, the host or the class's own cancellation ended is NOT (Booking refuses it) and stays «Повернути». The seat count and the save are one step under the slot's capacity lock.
            if (booking.Status != FlowOS.Modules.Booking.Domain.Entities.BookingStatus.Confirmed)
                await ReinstateBookingAsync(sp, bookings, booking, tenant, cancellationToken).ConfigureAwait(false);

            if (order.IsVoided)
            {
                try
                {
                    order.ReinstateAfterLateSettlement();
                }
                catch (InvalidOperationException)
                {
                    throw new InvalidOperationException(FlowOS.BuildingBlocks.Application.Errors.DomainErrorCodes.Payment.CreditNeedsLiveBooking);
                }
            }
        }

        await sp.GetRequiredService<CreditLateSettlementHandler>()
            .HandleAsync(new CreditLateSettlementCommand(tenant, acting, new PaymentId(paymentId), await ConfirmingActorAsync().ConfigureAwait(false)), cancellationToken).ConfigureAwait(false);
    }

    // Layer 3 (D52-X17a): a membership purchase the failed payment's lapse cancelled is reopened and its voided order with it; the credit event then grants the membership (MembershipOnLateSettlementCreditedHandler),
    // as «видає абонемент» on the board PaymentLateTerminal. A purchase that is already Completed holds its membership — paying it twice is not «Зарахувати»; one cancelled any other way stays cancelled. Both are refused.
    private static async Task ReopenMembershipPurchaseAsync(IServiceProvider sp, Order order, Guid purchaseId, TenantId tenant, CancellationToken cancellationToken)
    {
        var purchases = sp.GetRequiredService<FlowOS.Modules.Memberships.Application.Queries.IMembershipPurchaseRepository>();
        var purchase = await purchases.FindAsync(new FlowOS.Modules.Memberships.Domain.ValueObjects.MembershipPurchaseId(purchaseId), tenant, cancellationToken).ConfigureAwait(false);
        if (purchase is null || purchase.Status == FlowOS.Modules.Memberships.Domain.Aggregates.MembershipPurchaseStatus.Completed)
            throw new InvalidOperationException(FlowOS.BuildingBlocks.Application.Errors.DomainErrorCodes.Payment.CreditNotSupportedForSubject);

        try
        {
            purchase.ReinstateAfterLateSettlement();
            order.ReinstateAfterLateSettlement();
        }
        catch (InvalidOperationException)
        {
            throw new InvalidOperationException(FlowOS.BuildingBlocks.Application.Errors.DomainErrorCodes.Payment.CreditNotSupportedForSubject);
        }

        await purchases.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task ReinstateBookingAsync(
        IServiceProvider sp, FlowOS.Modules.Booking.Application.Queries.IBookingRepository bookings, FlowOS.Modules.Booking.Domain.Entities.Booking booking, TenantId tenant, CancellationToken cancellationToken)
    {
        var slot = (await sp.GetRequiredService<FlowOS.Modules.Scheduling.Application.Queries.GetSlotsByIdsQueryHandler>()
                .HandleAsync(new FlowOS.Modules.Scheduling.Application.Queries.GetSlotsByIdsQuery(tenant, [booking.SlotId.Value]), cancellationToken).ConfigureAwait(false))
            .FirstOrDefault()
            ?? throw new InvalidOperationException(FlowOS.BuildingBlocks.Application.Errors.DomainErrorCodes.Payment.CreditNeedsLiveBooking);
        var now = sp.GetRequiredService<TimeProvider>().GetUtcNow();
        var format = Enum.TryParse<FlowOS.BuildingBlocks.Domain.Online.ClassFormat>(slot.Format, ignoreCase: true, out var parsed) ? parsed : FlowOS.BuildingBlocks.Domain.Online.ClassFormat.InPerson;

        try
        {
            await bookings.ExecuteUnderSlotCapacityLockAsync(booking.SlotId, async ct =>
            {
                var confirmed = format == FlowOS.BuildingBlocks.Domain.Online.ClassFormat.Hybrid
                    ? (await bookings.CountConfirmedInPersonForSlotsAsync([booking.SlotId], ct).ConfigureAwait(false)).GetValueOrDefault(booking.SlotId)
                    : await bookings.CountConfirmedForSlotAsync(tenant, booking.SlotId, ct).ConfigureAwait(false);
                booking.ReinstateAfterLateSettlement(slot.CapacityTotal - confirmed, classHasBegun: slot.StartUtc <= now, now, format);
                await bookings.SaveChangesAsync(ct).ConfigureAwait(false);
                return true;
            }, cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException ex) when (ex.Message == FlowOS.BuildingBlocks.Application.Errors.DomainErrorCodes.Booking.ClassIsFull)
        {
            throw new InvalidOperationException(FlowOS.BuildingBlocks.Application.Errors.DomainErrorCodes.Payment.CreditSeatTaken);
        }
        catch (InvalidOperationException ex) when (ex.Message == "booking.not_cancelled_by_failed_payment")
        {
            throw new InvalidOperationException(FlowOS.BuildingBlocks.Application.Errors.DomainErrorCodes.Payment.CreditNeedsLiveBooking);
        }
    }

    public async Task RefundManuallyAsync(Guid tenantId, Guid paymentId, string reason, string actorId,
        string providerTransactionReference, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<RefundPaymentHandler>();
        var acting = await ActingPartyOfPaymentAsync(new TenantId(tenantId), new PaymentId(paymentId), cancellationToken).ConfigureAwait(false);
        await handler.HandleAsync(
            new RefundPaymentCommand(new TenantId(tenantId), acting, new PaymentId(paymentId), reason, actorId, providerTransactionReference),
            cancellationToken).ConfigureAwait(false);
    }

    public Task<HostSettleRefund> SettleRefundAsync(Guid tenantId, Guid paymentId, long? amountKopecks,
        string reason, CancellationToken cancellationToken)
        => SettleRefundCoreAsync(tenantId, paymentId, amountKopecks, reason, actorId: null, cancellationToken);

    public Task<HostSettleRefund> SettleRefundAsync(Guid tenantId, Guid paymentId, long? amountKopecks,
        string reason, string actorId, CancellationToken cancellationToken)
        => SettleRefundCoreAsync(tenantId, paymentId, amountKopecks, reason, actorId, cancellationToken);

    private async Task<HostSettleRefund> SettleRefundCoreAsync(Guid tenantId, Guid paymentId, long? amountKopecks,
        string reason, string? actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<RefundByChosenWayHandler>();
        var owner = await ActingPartyOfPaymentAsync(new TenantId(tenantId), new PaymentId(paymentId), cancellationToken).ConfigureAwait(false);
        var result = await handler.HandleAsync(
            new RefundByChosenWayCommand(new TenantId(tenantId), owner, new PaymentId(paymentId), amountKopecks, reason, actorId ?? owner.Id.ToString()),
            cancellationToken).ConfigureAwait(false);

        return new HostSettleRefund(ResultOf(result), result.ReturnedKopecks);
    }

    // A refund by hand is recorded as the payment's own attestation (Refunded), in cash or the way it was taken; a provider refund is a Completed attempt.
    private static HostSettleRefundResult ResultOf(RefundByChosenWayResult result)
    {
        if (result.Way is RefundDestination.Cash)
            return HostSettleRefundResult.ConfirmedInCash;

        return result.Refund.Status switch
        {
            // Accepted — a part of a hand-taken payment went back and the charge stays paid (#12298); a refund attempt row is never Accepted.
            PaymentStatus.Completed or PaymentStatus.Accepted or PaymentStatus.Refunded => result.FallbackReason switch
            {
                RefundWay.CashNotAccepted => HostSettleRefundResult.ConfirmedSameWayCashOff,
                RefundWay.CashCoversWholePaymentOnly => HostSettleRefundResult.ConfirmedSameWayPartial,
                _ => HostSettleRefundResult.Confirmed,
            },
            PaymentStatus.RefundFailed when result.Refund.FailureCode == MonobankCancelStatus.InsufficientFundsCode
                => HostSettleRefundResult.RejectedInsufficientFunds,
            PaymentStatus.RefundFailed => HostSettleRefundResult.Rejected,
            _ => HostSettleRefundResult.AwaitingVerification,
        };
    }

    public async Task RemindAsync(Guid tenantId, string subjectRef, PlatformActorId requestedBy, CancellationToken cancellationToken)
    {
        var tenant = new TenantId(tenantId);
        // #11704 (INV-PAY-040) — the signed-in person decides who asks for the money, never the id the sheet passes along; an order that is not there is the handler's «not found».
        // Its own unit of work: an order already held by the handler's would be handed back after the handler's lock with the values of before it, and the 24 h limit would be read stale.
        ConnectionOwner acting;
        await using (var read = _scopeFactory.CreateAsyncScope())
        {
            var order = await read.ServiceProvider.GetRequiredService<IOrderRepository>().FindBySubjectRefAsync(tenant, subjectRef, cancellationToken).ConfigureAwait(false);
            acting = PractitionerMoney.ActingParty(tenant, order, await ConfirmingActorAsync().ConfigureAwait(false));
        }

        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<RemindToPayHandler>()
            .HandleAsync(new RemindToPayCommand(tenant, acting, subjectRef, requestedBy), cancellationToken).ConfigureAwait(false);
    }

    // #12088 (INV-PAY-040) — the payee of the order takes its own debt off the list or cancels it.
    public async Task HideDebtAsync(Guid tenantId, Guid orderId, CancellationToken cancellationToken)
    {
        var tenant = new TenantId(tenantId);
        var acting = await ActingPartyAsync(tenant, new OrderId(orderId), cancellationToken).ConfigureAwait(false);
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<HideDebtHandler>();
        await handler.HandleAsync(new HideDebtCommand(tenant, acting, new OrderId(orderId)), cancellationToken).ConfigureAwait(false);
    }

    public async Task DismissDebtAsync(Guid tenantId, Guid orderId, CancellationToken cancellationToken)
    {
        var tenant = new TenantId(tenantId);
        var acting = await ActingPartyAsync(tenant, new OrderId(orderId), cancellationToken).ConfigureAwait(false);
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<DismissUnpaidOrderHandler>();
        await handler.HandleAsync(new DismissUnpaidOrderCommand(tenant, acting, new OrderId(orderId)), cancellationToken).ConfigureAwait(false);
    }

    public async Task RecordRefundAsync(Guid tenantId, Guid orderId, long amountKopecks, string reason, string actorId,
        CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<RecordRefundHandler>();
        var acting = await ActingPartyAsync(new TenantId(tenantId), new OrderId(orderId), cancellationToken).ConfigureAwait(false);
        await handler.HandleAsync(
            new RecordRefundCommand(new TenantId(tenantId), acting, new OrderId(orderId), amountKopecks, reason, actorId),
            cancellationToken).ConfigureAwait(false);
    }

    public async Task WriteOffRemainderAsync(Guid tenantId, Guid orderId, CancellationToken cancellationToken)
    {
        var tenant = new TenantId(tenantId);
        // INV-PAY-040 — the payee writes off its own money; the order is read in a scope of its own, before the handler's lock.
        var acting = await ActingPartyAsync(tenant, new OrderId(orderId), cancellationToken).ConfigureAwait(false);
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<WriteOffRemainderHandler>();
        await handler.HandleAsync(
            new WriteOffRemainderCommand(tenant, acting, new OrderId(orderId), await ConfirmingActorAsync().ConfigureAwait(false)),
            cancellationToken).ConfigureAwait(false);
    }

    public async Task WriteOffRemainderOfSubjectAsync(Guid tenantId, string subjectRef, CancellationToken cancellationToken)
    {
        var tenant = new TenantId(tenantId);
        // The order and its payee are read in a scope of their own, before the handler's lock (as RemindAsync); the handler reads the order again under it.
        OrderId orderId;
        ConnectionOwner acting;
        await using (var read = _scopeFactory.CreateAsyncScope())
        {
            var order = await read.ServiceProvider.GetRequiredService<IOrderRepository>().FindBySubjectRefAsync(tenant, subjectRef, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException(FlowOS.BuildingBlocks.Application.Errors.DomainErrorCodes.Payment.OrderNotFound);
            orderId = order.Id;
            acting = PractitionerMoney.ActingParty(tenant, order, await ConfirmingActorAsync().ConfigureAwait(false));
        }

        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<WriteOffRemainderHandler>().HandleAsync(
            new WriteOffRemainderCommand(tenant, acting, orderId, await ConfirmingActorAsync().ConfigureAwait(false)),
            cancellationToken).ConfigureAwait(false);
    }

    private static HostPaymentView ToView(PaymentDto dto) => new(
        dto.Id, dto.OrderId, dto.AmountKopecks, dto.Description, dto.Status,
        dto.ClientDisplayName, dto.CreatedAt, dto.AcceptedAt, dto.AcceptedMethod,
        dto.RefundedAt, dto.RefundReason, dto.RefundOwedAt, dto.Kind, dto.CompletedAt,
        FailedAt: dto.FailedAt, Provider: dto.Provider, ReturnedKopecks: dto.ReturnedKopecks);
}
