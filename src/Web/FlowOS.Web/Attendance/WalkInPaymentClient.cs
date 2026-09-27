// SPDX-License-Identifier: Apache-2.0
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
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Booking;
using FlowOS.Web.Payments;
using FlowOS.Web.Presentation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Attendance;

/// <summary>
/// #6362 PR 4b — taking a walk-in's payment for the class, from the conduct surface: phase 3 of the phone door and
/// the roster's «Оплата». Every operation is refused to anyone but the conductor (DEC-147), checked here server-side;
/// the surface's key is a courtesy.
/// </summary>
public interface IWalkInPaymentClient
{
    /// <summary>
    /// Phase 3 opens for this walk-in: the conductor asks them to pay. On a priced class that nothing covers, this
    /// stamps the request on the part FIRST and then ensures the order — so a checkout never exists for a part that
    /// could still be removed (DEC-148). A free or membership-covered class stamps nothing and mints no order.
    /// </summary>
    Task<WalkInPaymentState> RequestAsync(Guid slotId, Guid partId, PlatformActorId conductor, CancellationToken cancellationToken);

    Task<WalkInCheckout> OpenCheckoutAsync(
        Guid slotId, Guid partId, PlatformActorId conductor, long amountKopecks, string baseUrl, CancellationToken cancellationToken);

    Task<WalkInPaymentState> RecordCashAsync(
        Guid slotId, Guid partId, PlatformActorId conductor, long amountKopecks, CancellationToken cancellationToken);

    /// <summary>The roster's view: is the class priced, and what does each walk-in who was asked to pay still owe.</summary>
    Task<WalkInRosterPayments> GetRosterAsync(Guid slotId, IReadOnlyList<Guid> walkInPartIds, PlatformActorId conductor, CancellationToken cancellationToken);
}

public enum WalkInPaymentKind { Refused, Free, Covered, Payable, Settled }

// OutstandingKopecks is what the order still owes; CheckoutOpen means an attempt is pending and «QR для оплати»
// resumes it rather than minting another (#3637), so the amount is not editable then. CashAvailable: nothing has
// been recorded under this order yet — the desk path records ONE settlement per order reference (#4671's double-tap
// guard; DebtDetail refuses a partial for the same reason), so once anything is recorded, the rest goes online.
public sealed record WalkInPaymentState(
    WalkInPaymentKind Kind, long OutstandingKopecks = 0, bool HasOnlineRail = false, bool CheckoutOpen = false, string? ErrorCode = null,
    bool CashAvailable = false)
{
    public static WalkInPaymentState Refused(string code) => new(WalkInPaymentKind.Refused, ErrorCode: code);
}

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

    public async Task<WalkInPaymentState> RequestAsync(Guid slotId, Guid partId, PlatformActorId conductor, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var context = await LoadAsync(sp, slotId, partId, conductor, cancellationToken).ConfigureAwait(false);
        if (context.Refusal is { } refusal)
            return WalkInPaymentState.Refused(refusal);
        var (detail, tenant, person) = (context.Detail!, context.Tenant, context.Person);

        if (detail.PriceKopecks is not > 0)
            return new WalkInPaymentState(WalkInPaymentKind.Free);

        var orderRef = WalkInPaymentOrderId.For(partId);
        var order = await sp.GetRequiredService<IOrderRepository>().FindBySubjectRefAsync(tenant, orderRef, cancellationToken).ConfigureAwait(false);

        // Only before any order exists: a person asked to pay once owes what their order says, whatever they hold
        // since. S7 (#6398 — drawing the visit from the membership at the seal) is now built, on the membership
        // ParticipantPart.MembershipId recorded at admission, not this read: this is a fresh, independent check of
        // whether they hold a usable membership RIGHT NOW, at the moment payment is requested, which may differ
        // from what was true at admission (a membership bought or expired in between) — deliberately, since this
        // decides whether to charge money today, not what the seal will draw on later.
        if (order is null && await HoldsUsableMembershipAsync(sp, tenant, person, cancellationToken).ConfigureAwait(false))
            return new WalkInPaymentState(WalkInPaymentKind.Covered);

        // The request is saved BEFORE the order: from here on money may land for this part, so it must stay.
        await sp.GetRequiredService<RecordOwnPaymentRequestedHandler>().HandleAsync(
            new RecordOwnPaymentRequestedCommand(tenant, new ParticipantPartId(partId), TrustSubjectRef.From(conductor), _clock.GetUtcNow()),
            cancellationToken).ConfigureAwait(false);

        if (order is null)
        {
            var payer = await sp.GetRequiredService<IPaymentPayerResolver>().ResolveFromActorAsync(tenant, person, cancellationToken).ConfigureAwait(false);
            await sp.GetRequiredService<OrderProvisioner>().EnsureAsync(
                tenant, detail.Owner.ToPayee(), payer, orderRef, detail.PriceKopecks.Value, detail.Title, cancellationToken,
                await DisplayNameAsync(sp, tenant, person, cancellationToken).ConfigureAwait(false)).ConfigureAwait(false);
            await sp.GetRequiredService<IOrderRepository>().SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        return await StateAsync(sp, tenant, detail, orderRef, cancellationToken).ConfigureAwait(false);
    }

    public async Task<WalkInCheckout> OpenCheckoutAsync(
        Guid slotId, Guid partId, PlatformActorId conductor, long amountKopecks, string baseUrl, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var context = await LoadAsync(sp, slotId, partId, conductor, cancellationToken).ConfigureAwait(false);
        if (context.Refusal is { } refusal)
            return new WalkInCheckout(null, null, refusal);
        var (detail, tenant, person) = (context.Detail!, context.Tenant, context.Person);

        var orderRef = WalkInPaymentOrderId.For(partId);
        var liqPayCallbackUrl = $"{baseUrl}/payments/callback?tenantId={tenant.Value}";
        var monobankWebHookUrl = $"{baseUrl}/payments/mono/callback";
        // The payer scans on their own phone and may be signed out; the provider shows its own receipt, so the
        // return is a neutral page, never an admin route.
        var returnUrl = $"{baseUrl}/";

        // Asked-for first: this is what makes the part unremovable, and an order minted by RequestAsync is the only
        // order this path charges against.
        var requested = await OwnPaymentRequestedAsync(sp, tenant, partId, cancellationToken).ConfigureAwait(false);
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

        var payer = await sp.GetRequiredService<IPaymentPayerResolver>().ResolveFromActorAsync(tenant, person, cancellationToken).ConfigureAwait(false);
        try
        {
            var checkout = await sp.GetRequiredService<GenerateOnlineCheckoutHandler>().HandleAsync(
                new GenerateOnlineCheckoutCommand(
                    tenant, detail.Owner.ToPayee(), payer, orderRef, amountKopecks, detail.Title,
                    liqPayCallbackUrl, monobankWebHookUrl, returnUrl,
                    ClientDisplayName: await DisplayNameAsync(sp, tenant, person, cancellationToken).ConfigureAwait(false)),
                cancellationToken).ConfigureAwait(false);
            return new WalkInCheckout(checkout, QrFor(checkout));
        }
        catch (InvalidOperationException ex) when (FlowOS.BuildingBlocks.Application.Errors.DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            // A refusal is an answer, not an error — but the surface turns it into a sentence and nothing else would record
            // WHICH one, so it is logged (found live: a provider refusal read only as «не вдалося»).
            _logger.LogInformation("Walk-in checkout for part {PartId} on slot {SlotId} refused: {Code}", partId, slotId, ex.Message);
            return new WalkInCheckout(null, null, ex.Message);
        }
    }

    public async Task<WalkInPaymentState> RecordCashAsync(
        Guid slotId, Guid partId, PlatformActorId conductor, long amountKopecks, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var context = await LoadAsync(sp, slotId, partId, conductor, cancellationToken).ConfigureAwait(false);
        if (context.Refusal is { } refusal)
            return WalkInPaymentState.Refused(refusal);
        var (detail, tenant, person) = (context.Detail!, context.Tenant, context.Person);

        var orderRef = WalkInPaymentOrderId.For(partId);
        if (!await OwnPaymentRequestedAsync(sp, tenant, partId, cancellationToken).ConfigureAwait(false))
            return WalkInPaymentState.Refused("payment.order_not_found");
        if (amountKopecks <= 0)
            return WalkInPaymentState.Refused("payment.amount_invalid");

        // A partial cash payment leaves the rest to be paid online — and one desk settlement per order is all the
        // payments model records (CashAvailable). With no online rail there would be no way left to take the rest, so
        // cash must then cover all of it.
        var before = await StateAsync(sp, tenant, detail, orderRef, cancellationToken).ConfigureAwait(false);
        if (before is not { Kind: WalkInPaymentKind.Payable, CashAvailable: true })
            return WalkInPaymentState.Refused("payment.order_already_recorded");
        if (!before.HasOnlineRail && amountKopecks < before.OutstandingKopecks)
            return WalkInPaymentState.Refused("walk_in_pay.cash_must_cover_all");

        // The desk marker (DEC-071/072): the conductor's word that money changed hands. It settles the order, and by
        // DEC-148 it never wakes a walk-in — only a provider's settlement does.
        try
        {
            var payer = await sp.GetRequiredService<IPaymentPayerResolver>().ResolveFromActorAsync(tenant, person, cancellationToken).ConfigureAwait(false);
            await sp.GetRequiredService<RecordOfflinePaymentHandler>().HandleAsync(
                new RecordOfflinePaymentCommand(
                    tenant, payer, orderRef, amountKopecks, detail.Title, CashMethod,
                    await DisplayNameAsync(sp, tenant, person, cancellationToken).ConfigureAwait(false)),
                cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException ex) when (FlowOS.BuildingBlocks.Application.Errors.DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            _logger.LogInformation("Walk-in cash for part {PartId} on slot {SlotId} refused: {Code}", partId, slotId, ex.Message);
            return WalkInPaymentState.Refused(ex.Message);
        }

        return await StateAsync(sp, tenant, detail, orderRef, cancellationToken).ConfigureAwait(false);
    }

    public async Task<WalkInRosterPayments> GetRosterAsync(
        Guid slotId, IReadOnlyList<Guid> walkInPartIds, PlatformActorId conductor, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var detail = await sp.GetRequiredService<GetEventDetailHandler>()
            .HandleAsync(new GetEventDetailQuery(new ScheduleSlotId(slotId)), cancellationToken).ConfigureAwait(false);
        if (detail?.TenantId is not { } tenantGuid
            || !await _attendance.MayConductAsync(tenantGuid, slotId, conductor.Value, cancellationToken).ConfigureAwait(false))
            return WalkInRosterPayments.None;
        if (detail.PriceKopecks is not > 0)
            return WalkInRosterPayments.None;

        var tenant = new TenantId(tenantGuid);
        var status = sp.GetRequiredService<GetPaymentStatusByOrderIdQueryHandler>();
        var owed = new Dictionary<Guid, long>();
        foreach (var partId in walkInPartIds)
        {
            var view = await status.HandleAsync(new GetPaymentStatusByOrderIdQuery(tenant, WalkInPaymentOrderId.For(partId)), cancellationToken).ConfigureAwait(false);
            if (view.OutstandingKopecks is { } outstanding)
                owed[partId] = Math.Max(0, outstanding);
        }

        return new WalkInRosterPayments(true, owed);
    }

    private sealed record Context(EventDetailDto? Detail, TenantId Tenant, PlatformActorId Person, string? Refusal);

    // The three checks every operation shares: the class exists, the caller conducts it (server-side — DEC-147), and
    // the part is a walk-in on THIS class. Payment is not a roster edit, so a sealed class is not refused.
    private async Task<Context> LoadAsync(IServiceProvider sp, Guid slotId, Guid partId, PlatformActorId conductor, CancellationToken cancellationToken)
    {
        var detail = await sp.GetRequiredService<GetEventDetailHandler>()
            .HandleAsync(new GetEventDetailQuery(new ScheduleSlotId(slotId)), cancellationToken).ConfigureAwait(false);
        if (detail?.TenantId is not { } tenantGuid)
            return new Context(null, default, default, "schedule.slot_not_found");
        if (!await _attendance.MayConductAsync(tenantGuid, slotId, conductor.Value, cancellationToken).ConfigureAwait(false))
            return new Context(null, default, default, "act.not_conductor");

        var tenant = new TenantId(tenantGuid);
        var occurrence = await sp.GetRequiredService<IActOccurrenceRepository>()
            .FindByPartAsync(new ParticipantPartId(partId), tenant, cancellationToken).ConfigureAwait(false);
        var part = occurrence?.Parts.FirstOrDefault(p => p.Id.Value == partId);
        if (occurrence is null || occurrence.SlotId.Value != slotId
            || part is not { Role: ActRole.Student, CommitKind: CommitKind.WalkIn, Subject: { IsPlatformRooted: true } subject })
            return new Context(null, default, default, "act.own_payment_only_for_walk_in");

        return new Context(detail, tenant, PlatformActorId.From(subject.Opaque), null);
    }

    private static async Task<bool> OwnPaymentRequestedAsync(IServiceProvider sp, TenantId tenant, Guid partId, CancellationToken cancellationToken)
    {
        var occurrence = await sp.GetRequiredService<IActOccurrenceRepository>()
            .FindByPartAsync(new ParticipantPartId(partId), tenant, cancellationToken).ConfigureAwait(false);
        return occurrence?.Parts.FirstOrDefault(p => p.Id.Value == partId)?.OwnPaymentRequestedAt is not null;
    }

    private static async Task<WalkInPaymentState> StateAsync(
        IServiceProvider sp, TenantId tenant, EventDetailDto detail, string orderRef, CancellationToken cancellationToken)
    {
        var status = await sp.GetRequiredService<GetPaymentStatusByOrderIdQueryHandler>()
            .HandleAsync(new GetPaymentStatusByOrderIdQuery(tenant, orderRef), cancellationToken).ConfigureAwait(false);
        var outstanding = status.OutstandingKopecks ?? detail.PriceKopecks ?? 0;
        if (outstanding <= 0)
            return new WalkInPaymentState(WalkInPaymentKind.Settled);

        var connections = await sp.GetRequiredService<IPaymentProviderConnectionRepository>()
            .GetByOwnerAsync(detail.Owner.ToPayee(), cancellationToken).ConfigureAwait(false);
        var hasOnlineRail = connections.Any(c => c.Status == PaymentProviderConnectionStatus.Connected && c.Provider.IsOnline());

        return new WalkInPaymentState(
            WalkInPaymentKind.Payable, outstanding, hasOnlineRail, status.CanResumeCheckout, CashAvailable: !status.HasAttemptUnderThisRef);
    }

    private static async Task<bool> HoldsUsableMembershipAsync(IServiceProvider sp, TenantId tenant, PlatformActorId person, CancellationToken cancellationToken)
    {
        var client = await sp.GetRequiredService<IClientRepository>().FindByLinkedActorAsync(tenant, person, cancellationToken).ConfigureAwait(false);
        return client is not null
            && await sp.GetRequiredService<UsableMembershipLookup>().FindForAsync(tenant, client.Id.Value, cancellationToken).ConfigureAwait(false) is not null;
    }

    private static async Task<string?> DisplayNameAsync(IServiceProvider sp, TenantId tenant, PlatformActorId person, CancellationToken cancellationToken)
    {
        var client = await sp.GetRequiredService<IClientRepository>().FindByLinkedActorAsync(tenant, person, cancellationToken).ConfigureAwait(false);
        return client is null ? null : $"{client.FirstName} {client.LastName}".Trim();
    }

    private static QrCodeSvg? QrFor(OnlineCheckoutResult checkout)
        => checkout.Provider == PaymentProvider.Monobank && !string.IsNullOrWhiteSpace(checkout.MonobankRedirectUrl)
            ? QrCodeSvg.Encode(checkout.MonobankRedirectUrl)
            : null;
}
