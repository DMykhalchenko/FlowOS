// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Access;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Application.Quotas;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Security;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Payments;

// #4337 — WHOSE Pro entitlement governs a payment connection. This is NOT always the tenant, and that is the
// whole reason the type exists: `PaymentsSettingsBody` is shared verbatim between `/admin/settings` (a studio,
// SubscriptionSubject.Studio) and `/practitioner/settings`, which offers the tab only to an INDEPENDENT
// practitioner — whose subscription lives on SubscriptionSubject.Practitioner, exactly as the «Підписка» tab
// beside it reads it (SubscriptionSettingsBody → GetForPractitionerAsync). Asking the tenant subject on that
// page would tell a practitioner who is PAYING for Pro that they must upgrade, and refuse their connect.
//
// Deliberately not "Pro if either subject is Pro": a studio Host who personally holds practitioner Pro would
// then unlock the STUDIO's payment acceptance, which is a different subject's entitlement.
//
// #4545 — renamed from PaymentsSubject, because it now answers BOTH questions. Until DEC-095 it
// governed only the entitlement while every credential read and write went to the tenant, so a practitioner
// passed the gate as themselves and then edited the STUDIO's credentials. The type already carried the right
// distinction; it simply was not consulted on the half that moves money, and a name saying "Entitlement"
// is what made that split look intentional.
public readonly record struct PaymentsSubject(bool IsPractitioner, Guid Id)
{
    public static PaymentsSubject Studio(Guid tenantId) => new(false, tenantId);

    public static PaymentsSubject Practitioner(Guid actorId) => new(true, actorId);

    // The Payments-domain owner this subject is. One conversion, in one place: a second mapping of
    // (IsPractitioner, Id) onto a ConnectionOwner somewhere else is how the two halves drift apart again.
    public ConnectionOwner ToConnectionOwner() => IsPractitioner
        ? ConnectionOwner.Practitioner(new PlatformActorId(Id))
        : ConnectionOwner.Studio(new TenantId(Id));
}

public interface IPaymentProviderConnectionsClient
{
    // #4545 — every method that touches a CONNECTION takes the subject that owns it. The policy methods
    // below deliberately keep taking a tenant: a booking-payment-timing policy and a trial-class policy are
    // the studio's rules for its own room, not a property of whoever holds the rail.
    Task<IReadOnlyList<PaymentProviderConnectionDto>> GetConnectionsAsync(PaymentsSubject subject, CancellationToken cancellationToken);

    // #4337 — taking money is a Pro capability (owner decision 2026-08-23, recorded on #4333). The settings
    // body asks this before rendering a provider's connect controls, so a Free subject sees the locked
    // «Розблокувати Pro» affordance instead. Routed through the client, like ShopAdminClient.IsProAsync
    // (#3181), so the entitlement read runs in a fresh child scope and never on the circuit DbContext (ADR-0014).
    Task<bool> IsProAsync(PaymentsSubject subject, CancellationToken cancellationToken);

    // D52-X66 / DEC-433 (#12216) — the subject's online payments this month against its limit, for the counter in «Оплата» and the choice of a
    // payment method. Null while Release.Platform.ProLimits is off: the Pro gate above still answers then. A default member, so the test
    // doubles of this interface need no change.
    Task<OnlinePaymentQuotaReading?> GetOnlinePaymentQuotaAsync(PaymentsSubject subject, CancellationToken cancellationToken)
        => Task.FromResult<OnlinePaymentQuotaReading?>(null);

    // D52-X66b (#12216) — whether a door that offers a choice must leave online out: the limit is set and used up this month. False while the flag is
    // off and for a payee with no limit (Pro), so every caller asks it without knowing either.
    async Task<bool> IsOnlineLimitReachedAsync(PaymentsSubject subject, CancellationToken cancellationToken) =>
        (await GetOnlinePaymentQuotaAsync(subject, cancellationToken).ConfigureAwait(false))?.IsReached == true;

    Task<PaymentsAdminResult> ConnectAsync(
        PaymentsSubject subject, PaymentProvider provider, string credential, Guid connectedByUserId,
        CancellationToken cancellationToken);

    Task<PaymentsAdminResult> RotateAsync(
        PaymentsSubject subject, PaymentProvider provider, string newCredential, CancellationToken cancellationToken);

    // #6427/DEC-151 point 8 — MonobankTerminal's own connect/rotate: the caller supplies only the merchant
    // token, and the terminal id comes back from monobank's own terminal/list rather than being typed.
    // Ungated like every in-person rail (never routes through the online Pro/trial gate ConnectAsync does).
    Task<PaymentsAdminResult> ConnectMonobankTerminalAsync(
        PaymentsSubject subject, string merchantToken, Guid connectedByUserId, CancellationToken cancellationToken);

    Task<PaymentsAdminResult> RotateMonobankTerminalAsync(
        PaymentsSubject subject, string merchantToken, CancellationToken cancellationToken);

    Task<PaymentsAdminResult> UpdatePayoutAsync(
        PaymentsSubject subject, PaymentProvider provider, string maskedAccountDisplay, string? recipientDisplayName, CancellationToken cancellationToken);

    Task<PaymentsAdminResult> DisconnectAsync(PaymentsSubject subject, PaymentProvider provider, CancellationToken cancellationToken);

    // #2949 — the studio's booking payment-timing policy (required/optional/off). Read defaults to Off.
    Task<PaymentTimingPolicy> GetPaymentTimingPolicyAsync(Guid tenantId, CancellationToken cancellationToken);
    Task<PaymentsAdminResult> SetPaymentTimingPolicyAsync(Guid tenantId, PaymentTimingPolicy policy, CancellationToken cancellationToken);

    // #11745 — the timing of a class a TEACHER owns in a hall: the teacher's own word first, the hall's when she has not set one. A studio's class (no practitioner) is the studio's alone.
    Task<PaymentTimingPolicy> GetEffectivePaymentTimingPolicyAsync(Guid tenantId, Guid? practitionerActorId, CancellationToken cancellationToken)
        => GetPaymentTimingPolicyAsync(tenantId, cancellationToken);

    // #3262 — the studio's trial-class policy: enable a Free trial for newcomers. Read defaults to disabled.
    // Discounted mode is storable (A1's VO) but not applied until Feature B, so the UI ships Free only.
    Task<TrialClassPolicyResult> GetTrialClassPolicyAsync(Guid tenantId, CancellationToken cancellationToken);
    Task<PaymentsAdminResult> SetTrialClassPolicyAsync(Guid tenantId, bool enabled, TrialPricingMode mode, long? discountedPriceKopecks, CancellationToken cancellationToken);
}

public sealed record PaymentsAdminResult(bool Success, string? ErrorCode = null)
{
    public static PaymentsAdminResult Ok() => new(true);
    public static PaymentsAdminResult Fail(string errorCode) => new(false, errorCode);
}

// Each operation resolves its handler from a fresh DI child scope instead of constructor-injecting
// them, so overlapping calls from a page and its children never share (and race on) the one
// circuit-scoped DbContext — the hazard behind #2453. See ADR-0014, StudioSettingsClient.
public sealed class PaymentProviderConnectionsClient : IPaymentProviderConnectionsClient
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ISpaceOwnerGuard _owner;

    public PaymentProviderConnectionsClient(IServiceScopeFactory scopeFactory, ISpaceOwnerGuard owner)
    {
        _scopeFactory = scopeFactory;
        _owner = owner;
    }

    // DEC-257 / #7435 — the payment providers are the OWNER's: an administrator passes every studio gate and is refused HERE, on the server, with a
    // typed error. A practitioner's own connection (a person, not a space) has no owner/administrator split and is not asked.
    private async Task<PaymentsAdminResult?> RefuseNonOwnerAsync(PaymentsSubject subject, CancellationToken cancellationToken)
        => !subject.IsPractitioner && !await _owner.IsOwnerOfAsync(new TenantId(subject.Id), cancellationToken).ConfigureAwait(false)
            ? PaymentsAdminResult.Fail(SpaceAccessErrors.OwnerOnly)
            : null;

    public async Task<PaymentTimingPolicy> GetPaymentTimingPolicyAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetPaymentTimingPolicyQueryHandler>();
        return await handler.HandleAsync(new GetPaymentTimingPolicyQuery(new TenantId(tenantId)), cancellationToken).ConfigureAwait(false);
    }

    public async Task<PaymentTimingPolicy> GetEffectivePaymentTimingPolicyAsync(Guid tenantId, Guid? practitionerActorId, CancellationToken cancellationToken)
    {
        if (practitionerActorId is { } actor)
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var own = await scope.ServiceProvider.GetRequiredService<GetPractitionerPaymentPolicyQueryHandler>()
                .HandleAsync(new GetPractitionerPaymentPolicyQuery(new PlatformActorId(actor)), cancellationToken).ConfigureAwait(false);
            if (own.TimingPolicy is { } timing)
                return timing;
        }

        return await GetPaymentTimingPolicyAsync(tenantId, cancellationToken).ConfigureAwait(false);
    }

    public async Task<PaymentsAdminResult> SetPaymentTimingPolicyAsync(Guid tenantId, PaymentTimingPolicy policy, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<SetPaymentTimingPolicyHandler>();
        await handler.HandleAsync(new SetPaymentTimingPolicyCommand(new TenantId(tenantId), policy), cancellationToken).ConfigureAwait(false);
        return PaymentsAdminResult.Ok();
    }

    public async Task<TrialClassPolicyResult> GetTrialClassPolicyAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetTrialClassPolicyQueryHandler>();
        return await handler.HandleAsync(new GetTrialClassPolicyQuery(new TenantId(tenantId)), cancellationToken).ConfigureAwait(false);
    }

    public async Task<PaymentsAdminResult> SetTrialClassPolicyAsync(
        Guid tenantId, bool enabled, TrialPricingMode mode, long? discountedPriceKopecks, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<SetTrialClassPolicyHandler>();
        try
        {
            await handler.HandleAsync(
                new SetTrialClassPolicyCommand(new TenantId(tenantId), enabled, mode, discountedPriceKopecks), cancellationToken).ConfigureAwait(false);
            return PaymentsAdminResult.Ok();
        }
        catch (InvalidOperationException ex)
        {
            // The aggregate re-guards the mode/price invariants (trial.free_mode_forbids_price /
            // trial.discounted_price_required); surface the key rather than a 500.
            return PaymentsAdminResult.Fail(ex.Message);
        }
    }

    public async Task<bool> IsProAsync(PaymentsSubject subject, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await IsProAsync(scope, subject, cancellationToken).ConfigureAwait(false);
    }

    private static Task<bool> IsProAsync(
        AsyncServiceScope scope, PaymentsSubject subject, CancellationToken cancellationToken)
    {
        var entitlements = scope.ServiceProvider.GetRequiredService<IProEntitlementQuery>();
        return subject.IsPractitioner
            ? entitlements.IsProAsync(new PlatformActorId(subject.Id), cancellationToken)
            : entitlements.IsProAsync(new TenantId(subject.Id), cancellationToken);
    }

    public async Task<OnlinePaymentQuotaReading?> GetOnlinePaymentQuotaAsync(PaymentsSubject subject, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var quota = scope.ServiceProvider.GetRequiredService<OnlinePaymentQuota>();
        if (!quota.LimitsOn)
            return null;

        return await quota.ReadAsync(subject.ToConnectionOwner(), cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<PaymentProviderConnectionDto>> GetConnectionsAsync(PaymentsSubject subject, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetPaymentProviderConnectionsQueryHandler>();
        return await handler.HandleAsync(new GetPaymentProviderConnectionsQuery(subject.ToConnectionOwner()), cancellationToken).ConfigureAwait(false);
    }

    public async Task<PaymentsAdminResult> ConnectAsync(
        PaymentsSubject subject, PaymentProvider provider, string credential, Guid connectedByUserId,
        CancellationToken cancellationToken)
    {
        if (await RefuseNonOwnerAsync(subject, cancellationToken).ConfigureAwait(false) is { } refused)
            return refused;

        await using var scope = _scopeFactory.CreateAsyncScope();

        // #4337 — THE boundary for this rule, not the markup. PaymentsSettingsBody drives this client over
        // the Blazor circuit and no HTTP endpoint connects a provider, so there is no request pipeline to
        // hang a ProEntitlementEndpointFilter on; this method is the one choke point every UI path crosses.
        // Same error code as that filter, so the two gates answer with one vocabulary. Rotate/Disconnect are
        // deliberately NOT gated: they act on a connection a Pro tenant already made, and a downgraded studio
        // must always be able to rotate a leaked secret and to disconnect (packaging-pricing-entitlement-ux.md
        // — a downgrade never destroys existing data and never traps the tenant).
        //
        // ONLINE rails only (owner ruling 2026-08-23, on this PR): what Pro prices is accepting money from a
        // payer who is not in the room. PrivatBank's «Термінал» is a card handed over at the desk — the same
        // «Оплата в студії» the free plan already offers, in plastic instead of cash — so gating it would
        // charge for the thing the free plan is defined by.
        // #4901 — connecting the FIRST online provider is itself an act that needs Pro, so it is one of the
        // trial's triggers: a subject refused above has never had a subscription and may never have chosen
        // one, rather than having declined it. EnsureTrialAsync is idempotent (a lapsed subject gets nothing),
        // so this never re-grants a trial that already ran out.
        //
        // D52-X66 / DEC-433 items 5 and 7 (#12216) — with Release.Platform.ProLimits on, connecting is free and starts no trial: the limit is
        // counted where money is taken (OnlinePaymentQuota), and the trial starts only when the person chooses it.
        var limitsOn = scope.ServiceProvider.GetRequiredService<IReleaseFlagGate>().IsEnabled(ReleaseFlags.PlatformProLimits);
        if (provider.IsOnline()
            && !limitsOn
            && !await IsProAsync(scope, subject, cancellationToken).ConfigureAwait(false))
        {
            var trials = scope.ServiceProvider.GetRequiredService<IProTrialGrantService>();
            var granted = subject.IsPractitioner
                ? await trials.EnsureTrialAsync(new PlatformActorId(subject.Id), cancellationToken).ConfigureAwait(false)
                : await trials.EnsureTrialAsync(new TenantId(subject.Id), cancellationToken).ConfigureAwait(false);
            if (!granted)
                return PaymentsAdminResult.Fail(DomainErrorCodes.Platform.ProRequired);
        }

        var handler = scope.ServiceProvider.GetRequiredService<ConnectPaymentProviderHandler>();
        try
        {
            await handler.HandleAsync(
                new ConnectPaymentProviderCommand(subject.ToConnectionOwner(), provider, credential, null, connectedByUserId),
                cancellationToken).ConfigureAwait(false);
            return PaymentsAdminResult.Ok();
        }
        catch (InvalidOperationException ex)
        {
            return PaymentsAdminResult.Fail(ex.Message);
        }
    }

    public async Task<PaymentsAdminResult> RotateAsync(
        PaymentsSubject subject, PaymentProvider provider, string newCredential, CancellationToken cancellationToken)
    {
        if (await RefuseNonOwnerAsync(subject, cancellationToken).ConfigureAwait(false) is { } refused)
            return refused;

        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<RotatePaymentProviderCredentialHandler>();
        try
        {
            await handler.HandleAsync(
                new RotatePaymentProviderCredentialCommand(subject.ToConnectionOwner(), provider, newCredential),
                cancellationToken).ConfigureAwait(false);
            return PaymentsAdminResult.Ok();
        }
        catch (InvalidOperationException ex)
        {
            return PaymentsAdminResult.Fail(ex.Message);
        }
    }

    public async Task<PaymentsAdminResult> ConnectMonobankTerminalAsync(
        PaymentsSubject subject, string merchantToken, Guid connectedByUserId, CancellationToken cancellationToken)
    {
        if (await RefuseNonOwnerAsync(subject, cancellationToken).ConfigureAwait(false) is { } refused)
            return refused;

        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<ConnectMonobankTerminalHandler>();
        try
        {
            await handler.HandleAsync(
                new ConnectMonobankTerminalCommand(subject.ToConnectionOwner(), merchantToken, connectedByUserId),
                cancellationToken).ConfigureAwait(false);
            return PaymentsAdminResult.Ok();
        }
        catch (InvalidOperationException ex)
        {
            return PaymentsAdminResult.Fail(ex.Message);
        }
    }

    public async Task<PaymentsAdminResult> RotateMonobankTerminalAsync(
        PaymentsSubject subject, string merchantToken, CancellationToken cancellationToken)
    {
        if (await RefuseNonOwnerAsync(subject, cancellationToken).ConfigureAwait(false) is { } refused)
            return refused;

        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<RotateMonobankTerminalCredentialHandler>();
        try
        {
            await handler.HandleAsync(
                new RotateMonobankTerminalCredentialCommand(subject.ToConnectionOwner(), merchantToken),
                cancellationToken).ConfigureAwait(false);
            return PaymentsAdminResult.Ok();
        }
        catch (InvalidOperationException ex)
        {
            return PaymentsAdminResult.Fail(ex.Message);
        }
    }

    public async Task<PaymentsAdminResult> UpdatePayoutAsync(
        PaymentsSubject subject, PaymentProvider provider, string maskedAccountDisplay, string? recipientDisplayName, CancellationToken cancellationToken)
    {
        if (await RefuseNonOwnerAsync(subject, cancellationToken).ConfigureAwait(false) is { } refused)
            return refused;

        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<UpdatePayoutDestinationHandler>();
        try
        {
            await handler.HandleAsync(
                new UpdatePayoutDestinationCommand(subject.ToConnectionOwner(), provider, new PayoutDestination(maskedAccountDisplay, recipientDisplayName)),
                cancellationToken).ConfigureAwait(false);
            return PaymentsAdminResult.Ok();
        }
        catch (InvalidOperationException ex)
        {
            return PaymentsAdminResult.Fail(ex.Message);
        }
    }

    public async Task<PaymentsAdminResult> DisconnectAsync(PaymentsSubject subject, PaymentProvider provider, CancellationToken cancellationToken)
    {
        if (await RefuseNonOwnerAsync(subject, cancellationToken).ConfigureAwait(false) is { } refused)
            return refused;

        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<DisconnectPaymentProviderHandler>();
        try
        {
            await handler.HandleAsync(
                new DisconnectPaymentProviderCommand(subject.ToConnectionOwner(), provider),
                cancellationToken).ConfigureAwait(false);
            return PaymentsAdminResult.Ok();
        }
        catch (InvalidOperationException ex)
        {
            return PaymentsAdminResult.Fail(ex.Message);
        }
    }
}
