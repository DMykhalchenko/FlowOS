// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Commands;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Orders;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Booking;
using FlowOS.Web.Payments;
using FlowOS.Web.Presentation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;
using BookingId = FlowOS.Modules.Booking.Domain.ValueObjects.BookingId;
using BookingStatus = FlowOS.Modules.Booking.Domain.Entities.BookingStatus;
using BookingSubjectKind = FlowOS.Modules.Booking.Domain.ValueObjects.BookingSubjectKind;
using CrmClientId = FlowOS.Modules.CRM.Domain.ValueObjects.ClientId;
using IBookingRepository = FlowOS.Modules.Booking.Application.Queries.IBookingRepository;

namespace FlowOS.Web.Attendance;

/// <summary>
/// #6362 PR 4b — taking a walk-in's payment for the class, from the conduct surface: phase 3 of the phone door and
/// the roster's «Оплата». Every operation is refused to anyone but the conductor (DEC-147), checked here server-side;
/// the surface's key is a courtesy. #6397 — the same phase 3 for a booking made by phone before the start, against
/// the booking's own order and the audience that may add before the start. #11722 — money a practitioner is the payee
/// of (a class they hold in a rented hall) is theirs alone (INV-PAY-040, D52-X48): nobody the venue puts on the class takes it, and
/// the terminal is the one they connected themselves (D52-X49).
/// </summary>
public interface IWalkInPaymentClient
{
    /// <summary>
    /// Phase 3 opens for this walk-in or booking: the person is asked to pay. For a walk-in on a priced class that
    /// nothing covers, this stamps the request on the part FIRST and then ensures the order — so a checkout never exists
    /// for a part that could still be removed (DEC-148). A booking is not stamped and never gets an order from here: its
    /// order is the one confirmation provisions through the outbox, which this waits for. A free or covered class mints none.
    /// </summary>
    Task<WalkInPaymentState> RequestAsync(Guid slotId, ClassPaymentSubject subject, PlatformActorId actor, CancellationToken cancellationToken);

    // #6443 — description defaults to the bare class title (unchanged for every existing caller); the
    // admin class-checkout picker passes a richer title+time+instructor+hall line built from metadata this
    // client does not itself resolve. Scoped to that one new call site, per owner ruling — the roster's own
    // payment step keeps the bare title.
    Task<WalkInCheckout> OpenCheckoutAsync(
        Guid slotId, ClassPaymentSubject subject, PlatformActorId actor, long amountKopecks, string baseUrl, CancellationToken cancellationToken, string? description = null);

    Task<WalkInPaymentState> RecordCashAsync(
        Guid slotId, ClassPaymentSubject subject, PlatformActorId actor, long amountKopecks, CancellationToken cancellationToken);

    // #6424 — the T2P desk charge: starts a monobank Tap-to-Phone attempt against the same order QR/cash
    // already charge (walk-in or booking, #6397), and returns the deeplink that opens «Термінал by mono» on
    // the OPERATOR'S OWN phone (never the client's — the opposite handoff from the QR key). Retry-replaces-
    // stale-attempt (DEC-151 point 5) is entirely server-side in StartMonobankTerminalChargeHandler; this
    // caller does not track an attempt id of its own.
    Task<WalkInTerminalCharge> StartTerminalChargeAsync(
        Guid slotId, ClassPaymentSubject subject, PlatformActorId actor, long amountKopecks, string baseUrl, CancellationToken cancellationToken, string? description = null);

    // #6424 — the terminal charge's own narrow status read, for the phase's bounded poll (mirrors
    // PaymentDetail's #6441 pattern: a status-only read so a 5s tick never re-runs LoadAsync's booking/order
    // resolution). The conductor check still runs every tick — the same authorization posture every other
    // operation in this client holds. Returns null when the tenant/conductor check fails or the payment does
    // not exist, which the poll treats as "stop" the same as a resolved status.
    Task<string?> GetTerminalChargeStatusAsync(Guid slotId, Guid paymentId, PlatformActorId actor, CancellationToken cancellationToken);

    /// <summary>The roster's view: is the class priced, and what does each walk-in who was asked to pay still owe.</summary>
    Task<WalkInRosterPayments> GetRosterAsync(Guid slotId, IReadOnlyList<Guid> walkInPartIds, PlatformActorId conductor, CancellationToken cancellationToken);

    /// <summary>#12056 — what the subject's order still owes, under the same checks as <see cref="RequestAsync"/>, but reading only: no request is stamped and no order is
    /// made or awaited. Null when the actor may not act on it, the class is free, a membership covers the booking, or no order exists yet.</summary>
    Task<long?> GetOutstandingAsync(Guid slotId, ClassPaymentSubject subject, PlatformActorId actor, CancellationToken cancellationToken);
}

public enum WalkInPaymentKind { Refused, Free, Covered, Payable, Settled }

// OutstandingKopecks is what the order still owes; CheckoutOpen means an attempt is pending and «QR для оплати»
// resumes it rather than minting another (#3637), so the amount is not editable and cash is not taken then — the
// attempt can still settle. Otherwise the rest can always be taken at the desk, however much was paid (DEC-150).
// HasTerminalRail (#6424) — a Connected monobank-terminal connection of the money's payee (D52-X49), the same source
// HasOnlineRail reads, narrowed to one provider (see TerminalChargeSheet's canon for why PrivatBank's own terminal is out of scope).
// PractitionerPayee (#11727) — their terminal row is drawn only with a rail of their own: never «скоро», never the studio's. PayerName (#11704) — whose seat it is, for a practitioner payee only: their step
// names the person even where the class is not drawn as theirs and no list of it is read.
public sealed record WalkInPaymentState(
    WalkInPaymentKind Kind, long OutstandingKopecks = 0, bool HasOnlineRail = false, bool CheckoutOpen = false, bool HasTerminalRail = false, string? ErrorCode = null, bool CashAccepted = true,
    bool PractitionerPayee = false, string? PayerName = null)
{
    public static WalkInPaymentState Refused(string code) => new(WalkInPaymentKind.Refused, ErrorCode: code);
}

// #6424 — DeeplinkUrl is null exactly when ErrorCode is set (a refusal); PaymentId is the Start command's own
// new attempt, for the phase's poll to watch.
public sealed record WalkInTerminalCharge(Guid? PaymentId, string? DeeplinkUrl, string? ErrorCode = null);

// Qr is null for LiqPay: its handoff is a signed POST, not an address a camera can carry — the link is the payment.
public sealed record WalkInCheckout(OnlineCheckoutResult? Checkout, QrCodeSvg? Qr, string? ErrorCode = null);

// Owed holds only the walk-ins whose order exists (asked to pay); 0 = settled.
public sealed record WalkInRosterPayments(bool IsPriced, IReadOnlyDictionary<Guid, long> Owed)
{
    public static readonly WalkInRosterPayments None = new(false, new Dictionary<Guid, long>());
}

// Each operation resolves its handlers from a fresh DI child scope — ADR-0014 / #2453.
public sealed class WalkInPaymentClient : IWalkInPaymentClient
{
    private const string CashMethod = "cash";
    private const int BookingOrderPolls = 20;
    private static readonly TimeSpan BookingOrderPollInterval = TimeSpan.FromMilliseconds(500);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IAttendanceAdminClient _attendance;
    private readonly TimeProvider _clock;
    private readonly ILogger<WalkInPaymentClient> _logger;

    public WalkInPaymentClient(IServiceScopeFactory scopeFactory, IAttendanceAdminClient attendance, TimeProvider clock, ILogger<WalkInPaymentClient> logger)
    {
        _scopeFactory = scopeFactory;
        _attendance = attendance;
        _clock = clock;
        _logger = logger;
    }

    public async Task<WalkInPaymentState> RequestAsync(Guid slotId, ClassPaymentSubject subject, PlatformActorId actor, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var context = await LoadAsync(sp, slotId, subject, actor, cancellationToken).ConfigureAwait(false);
        if (context.Refusal is { } refusal)
            return WalkInPaymentState.Refused(refusal);
        var (detail, tenant) = (context.Detail!, context.Tenant);

        if (detail.PriceKopecks is not > 0)
            return new WalkInPaymentState(WalkInPaymentKind.Free);

        var order = await sp.GetRequiredService<IOrderRepository>().FindBySubjectRefAsync(tenant, context.OrderRef, cancellationToken).ConfigureAwait(false);

        if (context.Booking is { } booking)
        {
            // The membership the booking recorded (#3106) is what covers it — the same fact its order was priced by.
            if (booking.MembershipId is not null)
                return new WalkInPaymentState(WalkInPaymentKind.Covered);
            // The booking's order has ONE writer: OrderOnBookingConfirmedHandler, draining BookingConfirmed a moment after
            // the add. This step waits for it rather than provisioning its own — EnsureAsync is check-then-insert behind a
            // non-unique index, so a second writer racing the drain could leave the booking two orders, one paid and one
            // owing, and the owing one would release the paid seat (#5566).
            if (order is null && !await AwaitBookingOrderAsync(sp, context, cancellationToken).ConfigureAwait(false))
                return WalkInPaymentState.Refused("walk_in_pay.order_pending");

            return await StateAsync(sp, context, cancellationToken).ConfigureAwait(false);
        }

        // Only before any order exists: a person asked to pay once owes what their order says, whatever they hold
        // since. S7 (drawing the visit from the membership at the seal) is not built — until it is, «covered» means
        // «not charged», which is what a walk-in with a membership already was.
        if (order is null && await HoldsUsableMembershipAsync(sp, tenant, detail.SlotId, context, cancellationToken).ConfigureAwait(false))
            return new WalkInPaymentState(WalkInPaymentKind.Covered);

        // The request is saved BEFORE the order: from here on money may land for this part, so it must stay.
        await sp.GetRequiredService<RecordOwnPaymentRequestedHandler>().HandleAsync(
            new RecordOwnPaymentRequestedCommand(tenant, new ParticipantPartId(subject.Id), TrustSubjectRef.From(actor), _clock.GetUtcNow(),
                ActingAsHost: await sp.GetRequiredService<ITenantHostResolver>().IsHostOfTenantAsync(tenant, actor, cancellationToken).ConfigureAwait(false)),
            cancellationToken).ConfigureAwait(false);

        if (order is null)
            await EnsureOrderAsync(sp, context, detail.PriceKopecks.Value, cancellationToken).ConfigureAwait(false);

        return await StateAsync(sp, context, cancellationToken).ConfigureAwait(false);
    }

    public async Task<WalkInCheckout> OpenCheckoutAsync(
        Guid slotId, ClassPaymentSubject subject, PlatformActorId actor, long amountKopecks, string baseUrl, CancellationToken cancellationToken, string? description = null)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var context = await LoadAsync(sp, slotId, subject, actor, cancellationToken).ConfigureAwait(false);
        if (context.Refusal is { } refusal)
            return new WalkInCheckout(null, null, refusal);
        var (detail, tenant, orderRef) = (context.Detail!, context.Tenant, context.OrderRef);

        var liqPayCallbackUrl = $"{baseUrl}/payments/callback?tenantId={tenant.Value}";
        var monobankWebHookUrl = $"{baseUrl}/payments/mono/callback";
        // #6438 (owner ruling 2026-09-27) — the payer returns to the event card of what they paid for, not a
        // neutral page: a signed-out payer hits /me/event's own [Authorize] sign-in gate (RedirectToSignIn),
        // which preserves this URL as its own returnUrl and lands them back here once signed in.
        var returnUrl = BuildEventReturnUrl(baseUrl, slotId);

        // Asked-for first: for a walk-in this is what makes the part unremovable, and an order minted by RequestAsync is
        // the only order this path charges against. A booking's order is its own, provisioned at confirmation.
        var requested = await PaymentRequestedAsync(sp, context, cancellationToken).ConfigureAwait(false);
        var existing = await sp.GetRequiredService<GetPaymentStatusByOrderIdQueryHandler>()
            .HandleAsync(new GetPaymentStatusByOrderIdQuery(tenant, orderRef), cancellationToken).ConfigureAwait(false);
        if (!requested || existing.OutstandingKopecks is null)
            return new WalkInCheckout(null, null, "payment.order_not_found");

        switch (await CheckoutResumption.TryResumeAsync(sp, tenant, orderRef, existing, liqPayCallbackUrl, returnUrl, cancellationToken).ConfigureAwait(false))
        {
            case CheckoutResumption.Outcome.Resumed resumed:
                return new WalkInCheckout(resumed.Checkout, QrFor(resumed.Checkout));
            case CheckoutResumption.Outcome.StillLive:
                return new WalkInCheckout(null, null, "payment.checkout_still_open");
            case CheckoutResumption.Outcome.Proceed proceed:
                existing = proceed.Status;
                break;
        }

        if (!existing.CanOpenCheckout)
            return new WalkInCheckout(null, null, "payment.order_already_settled");
        if (amountKopecks <= 0)
            return new WalkInCheckout(null, null, "payment.amount_invalid");
        // The order refuses this too (Order.EnsureChargeable); asked here so the step says it before a provider is called.
        if (amountKopecks > existing.OutstandingKopecks)
            return new WalkInCheckout(null, null, "payment.amount_exceeds_outstanding");

        var payer = await PayerAsync(sp, context, cancellationToken).ConfigureAwait(false);
        try
        {
            var checkout = await sp.GetRequiredService<GenerateOnlineCheckoutHandler>().HandleAsync(
                new GenerateOnlineCheckoutCommand(
                    tenant, context.Payee, payer, orderRef, amountKopecks, description ?? detail.Title,
                    liqPayCallbackUrl, monobankWebHookUrl, returnUrl,
                    ClientDisplayName: await DisplayNameAsync(sp, context, cancellationToken).ConfigureAwait(false)),
                cancellationToken).ConfigureAwait(false);
            return new WalkInCheckout(checkout, QrFor(checkout));
        }
        catch (InvalidOperationException ex) when (FlowOS.BuildingBlocks.Application.Errors.DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            // A refusal is an answer, not an error — but the surface turns it into a sentence and nothing else would record
            // WHICH one, so it is logged (found live: a provider refusal read only as «не вдалося»).
            _logger.LogInformation("Class checkout for {SubjectKind} {SubjectId} on slot {SlotId} refused: {Code}", subject.Kind, subject.Id, slotId, ex.Message);
            return new WalkInCheckout(null, null, ex.Message);
        }
    }

    public async Task<WalkInPaymentState> RecordCashAsync(
        Guid slotId, ClassPaymentSubject subject, PlatformActorId actor, long amountKopecks, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var context = await LoadAsync(sp, slotId, subject, actor, cancellationToken).ConfigureAwait(false);
        if (context.Refusal is { } refusal)
            return WalkInPaymentState.Refused(refusal);
        var (detail, tenant, orderRef) = (context.Detail!, context.Tenant, context.OrderRef);

        if (!await PaymentRequestedAsync(sp, context, cancellationToken).ConfigureAwait(false))
            return WalkInPaymentState.Refused("payment.order_not_found");
        if (amountKopecks <= 0)
            return WalkInPaymentState.Refused("payment.amount_invalid");

        // The payments side refuses each of these too (RecordOfflinePayment, DEC-150); asked here so the step says it
        // before anything is written.
        var before = await StateAsync(sp, context, cancellationToken).ConfigureAwait(false);
        if (before.Kind is not WalkInPaymentKind.Payable)
            return WalkInPaymentState.Refused(DomainErrorCodes.Payment.OrderAlreadySettled);
        if (!before.CashAccepted)
            return WalkInPaymentState.Refused(DomainErrorCodes.Payment.CashNotAccepted);
        if (before.CheckoutOpen)
            return WalkInPaymentState.Refused(DomainErrorCodes.Payment.CheckoutStillOpen);
        if (amountKopecks > before.OutstandingKopecks)
            return WalkInPaymentState.Refused(DomainErrorCodes.Payment.AmountExceedsOutstanding);

        // The desk marker (DEC-071/072): the teacher's word that money changed hands. It settles the order, and by
        // DEC-148 it never wakes a walk-in — only a provider's settlement does.
        try
        {
            var payer = await PayerAsync(sp, context, cancellationToken).ConfigureAwait(false);
            await sp.GetRequiredService<RecordOfflinePaymentHandler>().HandleAsync(
                new RecordOfflinePaymentCommand(
                    tenant, context.Payee, payer, orderRef, amountKopecks, detail.Title, CashMethod,
                    await DisplayNameAsync(sp, context, cancellationToken).ConfigureAwait(false), ConfirmedBy: actor),
                cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException ex) when (FlowOS.BuildingBlocks.Application.Errors.DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            _logger.LogInformation("Class cash for {SubjectKind} {SubjectId} on slot {SlotId} refused: {Code}", subject.Kind, subject.Id, slotId, ex.Message);
            return WalkInPaymentState.Refused(ex.Message);
        }

        return await StateAsync(sp, context, cancellationToken).ConfigureAwait(false);
    }

    public async Task<WalkInTerminalCharge> StartTerminalChargeAsync(
        Guid slotId, ClassPaymentSubject subject, PlatformActorId actor, long amountKopecks, string baseUrl, CancellationToken cancellationToken, string? description = null)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var context = await LoadAsync(sp, slotId, subject, actor, cancellationToken).ConfigureAwait(false);
        if (context.Refusal is { } refusal)
            return new WalkInTerminalCharge(null, null, refusal);
        var (detail, tenant, orderRef) = (context.Detail!, context.Tenant, context.OrderRef);

        if (!await PaymentRequestedAsync(sp, context, cancellationToken).ConfigureAwait(false))
            return new WalkInTerminalCharge(null, null, "payment.order_not_found");
        if (amountKopecks <= 0)
            return new WalkInTerminalCharge(null, null, "payment.amount_invalid");

        // The payments side refuses each of these too (Order.EnsureChargeable, InitiatePosCharge); asked here
        // so the step says it before anything is written — the same posture RecordCashAsync already takes.
        var before = await StateAsync(sp, context, cancellationToken).ConfigureAwait(false);
        if (before.Kind is not WalkInPaymentKind.Payable)
            return new WalkInTerminalCharge(null, null, DomainErrorCodes.Payment.OrderAlreadySettled);
        if (before.CheckoutOpen)
            return new WalkInTerminalCharge(null, null, DomainErrorCodes.Payment.CheckoutStillOpen);
        if (amountKopecks > before.OutstandingKopecks)
            return new WalkInTerminalCharge(null, null, DomainErrorCodes.Payment.AmountExceedsOutstanding);

        var payer = await PayerAsync(sp, context, cancellationToken).ConfigureAwait(false);
        var trimmedBase = baseUrl.TrimEnd('/');
        try
        {
            var started = await sp.GetRequiredService<StartMonobankTerminalChargeHandler>().HandleAsync(
                new StartMonobankTerminalChargeCommand(
                    tenant, context.Payee, payer, orderRef, amountKopecks, description ?? detail.Title,
                    $"{trimmedBase}/payments/mono-terminal/callback",
                    $"{trimmedBase}/payments/mono-terminal/return",
                    await DisplayNameAsync(sp, context, cancellationToken).ConfigureAwait(false)),
                cancellationToken).ConfigureAwait(false);
            return new WalkInTerminalCharge(started.PaymentId.Value, started.DeeplinkUrl);
        }
        catch (InvalidOperationException ex) when (FlowOS.BuildingBlocks.Application.Errors.DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            _logger.LogInformation("Class terminal charge for {SubjectKind} {SubjectId} on slot {SlotId} refused: {Code}", subject.Kind, subject.Id, slotId, ex.Message);
            return new WalkInTerminalCharge(null, null, ex.Message);
        }
    }

    public async Task<string?> GetTerminalChargeStatusAsync(Guid slotId, Guid paymentId, PlatformActorId actor, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var detail = await sp.GetRequiredService<GetEventDetailHandler>()
            .HandleAsync(new GetEventDetailQuery(new ScheduleSlotId(slotId)), cancellationToken).ConfigureAwait(false);
        if (detail?.TenantId is not { } tenantGuid)
            return null;

        var tenant = new TenantId(tenantGuid);
        var payment = await sp.GetRequiredService<IPaymentRepository>()
            .FindAsync(new PaymentId(paymentId), tenant, cancellationToken).ConfigureAwait(false);
        if (payment is null)
            return null;

        // The rule of LoadAsync: a practitioner's money is read by that practitioner, who need not conduct the class; the rest by its conductor.
        var practitioner = detail.Owner.Kind == SlotOwnerKind.Practitioner
            ? await PractitionerMoney.PayeeOfOrderAsync(sp.GetRequiredService<IOrderRepository>(), tenant, payment.OrderId, cancellationToken).ConfigureAwait(false)
            : null;
        var mayRead = practitioner is { } payee
            ? payee == actor
            : await _attendance.MayConductAsync(tenantGuid, slotId, actor.Value, cancellationToken).ConfigureAwait(false);
        return mayRead ? payment.Status.ToString() : null;
    }

    public async Task<long?> GetOutstandingAsync(Guid slotId, ClassPaymentSubject subject, PlatformActorId actor, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var context = await LoadAsync(sp, slotId, subject, actor, cancellationToken).ConfigureAwait(false);
        if (context.Refusal is not null || context.Detail!.PriceKopecks is not > 0 || context.Booking?.MembershipId is not null)
            return null;

        var status = await sp.GetRequiredService<GetPaymentStatusByOrderIdQueryHandler>()
            .HandleAsync(new GetPaymentStatusByOrderIdQuery(context.Tenant, context.OrderRef), cancellationToken).ConfigureAwait(false);
        return status.OutstandingKopecks is { } outstanding ? Math.Max(0, outstanding) : null;
    }

    public async Task<WalkInRosterPayments> GetRosterAsync(
        Guid slotId, IReadOnlyList<Guid> walkInPartIds, PlatformActorId conductor, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var detail = await sp.GetRequiredService<GetEventDetailHandler>()
            .HandleAsync(new GetEventDetailQuery(new ScheduleSlotId(slotId)), cancellationToken).ConfigureAwait(false);
        if (detail?.TenantId is not { } tenantGuid)
            return WalkInRosterPayments.None;
        var rented = detail.Owner.Kind == SlotOwnerKind.Practitioner;
        var ownRented = rented && detail.Owner.Id == conductor.Value;
        if (!ownRented && !await _attendance.MayConductAsync(tenantGuid, slotId, conductor.Value, cancellationToken).ConfigureAwait(false))
            return WalkInRosterPayments.None;
        if (detail.PriceKopecks is not > 0)
            return WalkInRosterPayments.None;

        var tenant = new TenantId(tenantGuid);
        var status = sp.GetRequiredService<GetPaymentStatusByOrderIdQueryHandler>();
        var owed = new Dictionary<Guid, long>();
        var occurrence = walkInPartIds.Count == 0
            ? null
            : await sp.GetRequiredService<IActOccurrenceRepository>()
                .FindByPartAsync(new ParticipantPartId(walkInPartIds[0]), tenant, cancellationToken).ConfigureAwait(false);
        foreach (var partId in walkInPartIds)
        {
            // #7328 — keyed by the PART either way (that is what the roster row holds); a walk-in who holds a booking owes
            // the booking's order, the one «Оплата» will charge.
            var part = occurrence?.Parts.FirstOrDefault(p => p.Id.Value == partId);
            var bookingId = part?.Subject is { } partSubject
                ? await ConfirmedBookingIdForAsync(sp, tenant, slotId, partSubject, cancellationToken).ConfigureAwait(false)
                : null;
            var orderRef = bookingId is { } held ? BookingPaymentOrderId.For(held) : WalkInPaymentOrderId.For(partId);
            // #11722 — what a practitioner is owed is not told to anyone else on the roster.
            if (rented && !MayActOn(await PayeeAsync(sp, tenant, detail, orderRef, cancellationToken).ConfigureAwait(false), conductor))
                continue;
            var view = await status.HandleAsync(new GetPaymentStatusByOrderIdQuery(tenant, orderRef), cancellationToken).ConfigureAwait(false);
            if (view.OutstandingKopecks is { } outstanding)
                owed[partId] = Math.Max(0, outstanding);
        }

        return rented && !ownRented && owed.Count == 0 ? WalkInRosterPayments.None : new WalkInRosterPayments(true, owed);
    }

    // Person: the walk-in's platform subject (default when the walk-in is DEC-057's surrogate — see
    // SurrogateClientId instead). Booking: the confirmed booking whose order this charges (#6397).
    // SurrogateClientId (#6365): set instead of Person for a walk-in whose Subject carries no platform
    // actor at all — an anonymous visitor's own CRM ClientId. Membership/payer/display-name resolve
    // against this id directly, the same way a booking's payer already resolves against its ClientId,
    // never through an actor link that does not exist for this subject.
    private sealed record Context(
        EventDetailDto? Detail, TenantId Tenant, ClassPaymentSubject Subject, string OrderRef, PlatformActorId Person, BookingAggregate? Booking,
        Guid? SurrogateClientId, string? Refusal, ConnectionOwner Payee = default)
    {
        public static Context Refuse(string code) => new(null, default, default, string.Empty, default, null, null, code);
    }

    // Whom the money of one order belongs to: the order says so once it exists; before that, the class's owner. A studio's own class needs no read — its money is the studio's,
    // and the payments side refuses the studio on an order that says otherwise.
    private static async Task<ConnectionOwner> PayeeAsync(IServiceProvider sp, TenantId tenant, EventDetailDto detail, string orderRef, CancellationToken cancellationToken)
    {
        if (detail.Owner.Kind != SlotOwnerKind.Practitioner)
            return detail.Owner.ToPayee();
        var order = await sp.GetRequiredService<IOrderRepository>().FindBySubjectRefAsync(tenant, orderRef, cancellationToken).ConfigureAwait(false);
        return order?.Payee ?? detail.Owner.ToPayee();
    }

    // INV-PAY-040 — a practitioner's money is acted on by that practitioner and nobody else.
    private static bool MayActOn(ConnectionOwner payee, PlatformActorId actor) => payee.Kind != ConnectionOwnerKind.Practitioner || payee.Id == actor.Value;

    private async Task<Context> LoadAsync(
        IServiceProvider sp, Guid slotId, ClassPaymentSubject subject, PlatformActorId actor, CancellationToken cancellationToken)
    {
        var detail = await sp.GetRequiredService<GetEventDetailHandler>()
            .HandleAsync(new GetEventDetailQuery(new ScheduleSlotId(slotId)), cancellationToken).ConfigureAwait(false);
        if (detail?.TenantId is not { } tenantGuid)
            return Context.Refuse("schedule.slot_not_found");
        var tenant = new TenantId(tenantGuid);

        return subject.Kind == ClassPaymentSubjectKind.Booking
            ? await LoadBookingAsync(sp, detail, tenant, subject.Id, actor, cancellationToken).ConfigureAwait(false)
            : await LoadWalkInAsync(sp, detail, tenant, subject.Id, actor, cancellationToken).ConfigureAwait(false);
    }

    // The three checks every walk-in operation shares: the class exists, the caller conducts it (server-side — DEC-147),
    // and the part is a walk-in on THIS class. Payment is not a roster edit, so a sealed class is not refused.
    private async Task<Context> LoadWalkInAsync(
        IServiceProvider sp, EventDetailDto detail, TenantId tenant, Guid partId, PlatformActorId actor, CancellationToken cancellationToken)
    {
        var payee = await PayeeAsync(sp, tenant, detail, WalkInPaymentOrderId.For(partId), cancellationToken).ConfigureAwait(false);
        if (payee.Kind == ConnectionOwnerKind.Practitioner)
        {
            if (!MayActOn(payee, actor))
                return Context.Refuse(DomainErrorCodes.Payment.ActorNotPayee);
        }
        else if (!await _attendance.MayConductAsync(tenant.Value, detail.SlotId, actor.Value, cancellationToken).ConfigureAwait(false))
        {
            return Context.Refuse("act.not_conductor");
        }

        var occurrence = await sp.GetRequiredService<IActOccurrenceRepository>()
            .FindByPartAsync(new ParticipantPartId(partId), tenant, cancellationToken).ConfigureAwait(false);
        var part = occurrence?.Parts.FirstOrDefault(p => p.Id.Value == partId);
        // #6365 — the domain guard this mirrors (ActOccurrence.WalkInPart) does not require platform-rootedness
        // either: DEC-057's surrogate walk-in is Role.Student/CommitKind.WalkIn like any other, just with no
        // platform actor behind it. Requiring IsPlatformRooted here refused every surrogate walk-in's payment
        // outright (found live) — a stricter rule than the domain's own, invented in the Web layer.
        if (occurrence is null || occurrence.SlotId.Value != detail.SlotId
            || part is not { Role: ActRole.Student, CommitKind: CommitKind.WalkIn, Subject: { } subject })
            return Context.Refuse("act.own_payment_only_for_walk_in");

        // #7328 / DEC-211 — a payment is always bound to a booking. A walk-in the conductor admitted holds one, and then THAT
        // order is the debt: charging the part as well would leave the booking's order owing forever beside a paid second one.
        // Only a walk-in with no booking (the phone door, #6362) keeps its part's own order.
        if (await ConfirmedBookingIdForAsync(sp, tenant, detail.SlotId, subject, cancellationToken).ConfigureAwait(false) is { } bookingId)
            return await LoadBookingAsync(sp, detail, tenant, bookingId, actor, cancellationToken).ConfigureAwait(false);

        return subject.IsPlatformRooted
            ? new Context(detail, tenant, ClassPaymentSubject.WalkIn(partId), WalkInPaymentOrderId.For(partId), PlatformActorId.From(subject.Opaque), null, null, null, payee)
            : new Context(detail, tenant, ClassPaymentSubject.WalkIn(partId), WalkInPaymentOrderId.For(partId), default, null, subject.Opaque, null, payee);
    }

    // #7328 — the confirmed booking this part's person holds on the class, through the one rule that decides it
    // (WalkInBookingMatch). The person is a CRM client either way: a surrogate part's subject IS the client id, and a platform
    // actor resolves to the client linked to it.
    private static async Task<Guid?> ConfirmedBookingIdForAsync(
        IServiceProvider sp, TenantId tenant, Guid slotId, TrustSubjectRef subject, CancellationToken cancellationToken)
    {
        var clientId = subject.IsPlatformRooted
            ? (await sp.GetRequiredService<FlowOS.Web.CRM.ICrmAdminClient>()
                .GetClientByActorAsync(tenant, subject.Opaque, cancellationToken).ConfigureAwait(false))?.Id
            : subject.Opaque;

        var bookings = await sp.GetRequiredService<IBookingRepository>()
            .GetBySlotAsync(tenant, new FlowOS.Modules.Booking.Domain.ValueObjects.SlotId(slotId), cancellationToken).ConfigureAwait(false);
        var confirmed = bookings.Where(b => b.Status == BookingStatus.Confirmed).ToList();

        var byClient = WalkInBookingMatch.BookingIdFor(
            confirmed.Where(b => b.SubjectKind == BookingSubjectKind.Client).Select(b => new ConfirmedSlotBooking(b.Id.Value, b.SubjectId)),
            clientId);
        if (byClient is not null || !subject.IsPlatformRooted)
            return byClient;

        // #7480 — a practitioner's class in a rented hall is booked by the person's own actor: no CRM client to resolve, and
        // without this match the person would pay by their part — a second order beside the booking's (the #7908 shape).
        return WalkInBookingMatch.BookingIdFor(
            confirmed.Where(b => b.SubjectKind == BookingSubjectKind.PlatformActor).Select(b => new ConfirmedSlotBooking(b.Id.Value, b.SubjectId)),
            subject.Opaque);
    }

    // #6397 — a Host of the studio or the class's teacher, at any time, or the class's conductor; and a CONFIRMED booking
    // of a studio client on THIS class. Not the add audience's clock split: payment is not a roster edit, and a Host who
    // added someone a minute before the start must not lose the step to the start itself. A cancelled booking owes nothing.
    private async Task<Context> LoadBookingAsync(
        IServiceProvider sp, EventDetailDto detail, TenantId tenant, Guid bookingId, PlatformActorId actor, CancellationToken cancellationToken)
    {
        if (detail.Status == "Cancelled")
            return Context.Refuse("schedule.slot_cancelled");
        var payee = await PayeeAsync(sp, tenant, detail, BookingPaymentOrderId.For(bookingId), cancellationToken).ConfigureAwait(false);
        if (payee.Kind == ConnectionOwnerKind.Practitioner)
        {
            if (!MayActOn(payee, actor))
                return Context.Refuse(DomainErrorCodes.Payment.ActorNotPayee);
        }
        else if (!(detail.InstructorActorId == actor.Value
            || await sp.GetRequiredService<ITenantHostResolver>().IsHostOfTenantAsync(tenant, actor, cancellationToken).ConfigureAwait(false)
            || await _attendance.MayConductAsync(tenant.Value, detail.SlotId, actor.Value, cancellationToken).ConfigureAwait(false)))
        {
            return Context.Refuse("act.not_conductor");
        }

        var booking = await sp.GetRequiredService<IBookingRepository>()
            .FindAsync(new BookingId(bookingId), tenant, cancellationToken).ConfigureAwait(false);
        if (booking is not { Status: BookingStatus.Confirmed } || booking.SlotId.Value != detail.SlotId)
            return Context.Refuse("booking.not_found");

        return new Context(detail, tenant, ClassPaymentSubject.Booking(bookingId), BookingPaymentOrderId.For(bookingId), default, booking, null, null, payee);
    }

    private static async Task<bool> PaymentRequestedAsync(IServiceProvider sp, Context context, CancellationToken cancellationToken)
    {
        if (context.Booking is not null)
            return true;
        var partId = context.Subject.Id;
        var occurrence = await sp.GetRequiredService<IActOccurrenceRepository>()
            .FindByPartAsync(new ParticipantPartId(partId), context.Tenant, cancellationToken).ConfigureAwait(false);
        return occurrence?.Parts.FirstOrDefault(p => p.Id.Value == partId)?.OwnPaymentRequestedAt is not null;
    }

    // Bounded: two drain ticks. Past that the outbox is behind for a reason this step cannot fix, and the step says so.
    private async Task<bool> AwaitBookingOrderAsync(IServiceProvider sp, Context context, CancellationToken cancellationToken)
    {
        var orders = sp.GetRequiredService<IOrderRepository>();
        for (var attempt = 0; attempt < BookingOrderPolls; attempt++)
        {
            await Task.Delay(BookingOrderPollInterval, _clock, cancellationToken).ConfigureAwait(false);
            if (await orders.FindBySubjectRefAsync(context.Tenant, context.OrderRef, cancellationToken).ConfigureAwait(false) is not null)
                return true;
        }

        return false;
    }

    private static async Task EnsureOrderAsync(IServiceProvider sp, Context context, long amountKopecks, CancellationToken cancellationToken)
    {
        var detail = context.Detail!;
        var payer = await PayerAsync(sp, context, cancellationToken).ConfigureAwait(false);
        await sp.GetRequiredService<OrderProvisioner>().EnsureAsync(
            context.Tenant, context.Payee, payer, context.OrderRef, amountKopecks, detail.Title, cancellationToken,
            await DisplayNameAsync(sp, context, cancellationToken).ConfigureAwait(false)).ConfigureAwait(false);
        await sp.GetRequiredService<IOrderRepository>().SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    // A booking's payer is its CRM client — what OrderOnBookingConfirmedHandler resolves — so both writers of the one
    // order name the same party. #6365 — a surrogate walk-in's payer is its own CRM client for the same reason: it
    // has no platform actor to resolve one from.
    private static Task<PaymentClientId> PayerAsync(IServiceProvider sp, Context context, CancellationToken cancellationToken)
    {
        var resolver = sp.GetRequiredService<IPaymentPayerResolver>();
        return context.Booking is { SubjectKind: BookingSubjectKind.PlatformActor } rented
            ? resolver.ResolveFromActorAsync(context.Tenant, PlatformActorId.From(rented.SubjectId), cancellationToken)
            : context.Booking is { } booking
            ? resolver.ResolveFromCrmClientAsync(context.Tenant, booking.ClientId.Value, cancellationToken)
            : context.SurrogateClientId is { } surrogateClientId
                ? resolver.ResolveFromCrmClientAsync(context.Tenant, surrogateClientId, cancellationToken)
                : resolver.ResolveFromActorAsync(context.Tenant, context.Person, cancellationToken);
    }

    private static async Task<WalkInPaymentState> StateAsync(IServiceProvider sp, Context context, CancellationToken cancellationToken)
    {
        var (detail, tenant, orderRef) = (context.Detail!, context.Tenant, context.OrderRef);
        var status = await sp.GetRequiredService<GetPaymentStatusByOrderIdQueryHandler>()
            .HandleAsync(new GetPaymentStatusByOrderIdQuery(tenant, orderRef), cancellationToken).ConfigureAwait(false);
        var outstanding = status.OutstandingKopecks ?? detail.PriceKopecks ?? 0;
        if (outstanding <= 0)
            return new WalkInPaymentState(WalkInPaymentKind.Settled);

        var connections = await sp.GetRequiredService<IPaymentProviderConnectionRepository>()
            .GetByOwnerAsync(context.Payee, cancellationToken).ConfigureAwait(false);
        var hasOnlineRail = connections.Any(c => c.Status == PaymentProviderConnectionStatus.Connected && c.Provider.IsOnline());
        var hasTerminalRail = connections.Any(c => c.Status == PaymentProviderConnectionStatus.Connected && c.Provider == PaymentProvider.MonobankTerminal);

        // DEC-260 D23-K7 — «приймаємо готівку»: with it off the desk offers no cash. It is the studio's word about its own money: it binds no practitioner payee (D52-X48).
        // #11745 — a practitioner payee's cash is her OWN word (not set = accepted), never the hall's.
        var cashAccepted = context.Payee.Kind == ConnectionOwnerKind.Practitioner
            ? (await sp.GetRequiredService<GetPractitionerPaymentPolicyQueryHandler>()
                .HandleAsync(new GetPractitionerPaymentPolicyQuery(new PlatformActorId(context.Payee.Id)), cancellationToken).ConfigureAwait(false)).CashAccepted ?? true
            : (await sp.GetRequiredService<GetTenantPaymentSettingsQueryHandler>()
                .HandleAsync(new GetTenantPaymentSettingsQuery(tenant), cancellationToken).ConfigureAwait(false)).CashAccepted;

        var practitioner = context.Payee.Kind == ConnectionOwnerKind.Practitioner;
        return new WalkInPaymentState(
            WalkInPaymentKind.Payable, outstanding, hasOnlineRail, status.CanResumeCheckout, hasTerminalRail, CashAccepted: cashAccepted,
            PractitionerPayee: practitioner, PayerName: practitioner ? await PayerNameAsync(sp, context, cancellationToken).ConfigureAwait(false) : null);
    }

    // The studio's card of the person where there is one, as the order itself is named; a person who booked by the actor route may have none, and is then named from their profile.
    private static async Task<string?> PayerNameAsync(IServiceProvider sp, Context context, CancellationToken cancellationToken)
    {
        if (await DisplayNameAsync(sp, context, cancellationToken).ConfigureAwait(false) is { Length: > 0 } named)
            return named;

        if (context.Booking is not { SubjectKind: BookingSubjectKind.PlatformActor } booked)
            return null;

        var profile = await sp.GetRequiredService<FlowOS.Web.Student.IStudentClient>()
            .GetOwnProfileAsync(PlatformActorId.From(booked.SubjectId), cancellationToken).ConfigureAwait(false);
        return profile?.DisplayName?.Trim();
    }

    // #6365 — a surrogate walk-in's client IS its subject (SurrogateClientId), found directly rather than
    // through an actor link it never had. DEC-057 gives it no membership to hold anyway (a fresh, contact-
    // less CRM record), but the read must still name the RIGHT client rather than silently matching none.
    private static async Task<bool> HoldsUsableMembershipAsync(IServiceProvider sp, TenantId tenant, Guid slotId, Context context, CancellationToken cancellationToken)
    {
        var clients = sp.GetRequiredService<IClientRepository>();
        var client = context.SurrogateClientId is { } surrogateClientId
            ? await clients.FindAsync(new CrmClientId(surrogateClientId), tenant, cancellationToken).ConfigureAwait(false)
            : await clients.FindByLinkedActorAsync(tenant, context.Person, cancellationToken).ConfigureAwait(false);
        return client is not null
            && await sp.GetRequiredService<UsableMembershipLookup>().FindForAsync(tenant, client.Id.Value, slotId, cancellationToken).ConfigureAwait(false) is not null;
    }

    private static async Task<string?> DisplayNameAsync(IServiceProvider sp, Context context, CancellationToken cancellationToken)
    {
        var clients = sp.GetRequiredService<IClientRepository>();
        var client = context.Booking is { SubjectKind: BookingSubjectKind.PlatformActor } rented
            ? await clients.FindByLinkedActorAsync(context.Tenant, PlatformActorId.From(rented.SubjectId), cancellationToken).ConfigureAwait(false)
            : context.Booking is { } booking
            ? await clients.FindAsync(new CrmClientId(booking.ClientId.Value), context.Tenant, cancellationToken).ConfigureAwait(false)
            : context.SurrogateClientId is { } surrogateClientId
                ? await clients.FindAsync(new CrmClientId(surrogateClientId), context.Tenant, cancellationToken).ConfigureAwait(false)
                : await clients.FindByLinkedActorAsync(context.Tenant, context.Person, cancellationToken).ConfigureAwait(false);
        return client is null ? null : $"{client.FirstName} {client.LastName}".Trim();
    }

    private static QrCodeSvg? QrFor(OnlineCheckoutResult checkout)
        => checkout.Provider == PaymentProvider.Monobank && !string.IsNullOrWhiteSpace(checkout.MonobankRedirectUrl)
            ? QrCodeSvg.Encode(checkout.MonobankRedirectUrl)
            : null;

    // #6438 — shared by both online rails (GenerateOnlineCheckoutHandler threads ReturnUrl through to whichever
    // one is Connected), so fixing it once here fixes it for LiqPay and Monobank alike.
    // internal, not private — FlowOS.Tests.Component exercises this directly (InternalsVisibleTo).
    internal static string BuildEventReturnUrl(string baseUrl, Guid slotId) => $"{baseUrl}/me/event/{slotId}";
}
