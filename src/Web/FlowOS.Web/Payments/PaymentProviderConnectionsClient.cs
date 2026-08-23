// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;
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
public readonly record struct PaymentsEntitlementSubject(bool IsPractitioner, Guid Id)
{
    public static PaymentsEntitlementSubject Studio(Guid tenantId) => new(false, tenantId);

    public static PaymentsEntitlementSubject Practitioner(Guid actorId) => new(true, actorId);
}

public interface IPaymentProviderConnectionsClient
{
    Task<IReadOnlyList<PaymentProviderConnectionDto>> GetConnectionsAsync(Guid tenantId, CancellationToken cancellationToken);

    // #4337 — taking money is a Pro capability (owner decision 2026-08-23, recorded on #4333). The settings
    // body asks this before rendering a provider's connect controls, so a Free subject sees the locked
    // «Розблокувати Pro» affordance instead. Routed through the client, like ShopAdminClient.IsProAsync
    // (#3181), so the entitlement read runs in a fresh child scope and never on the circuit DbContext (ADR-0014).
    Task<bool> IsProAsync(PaymentsEntitlementSubject subject, CancellationToken cancellationToken);

    Task<PaymentsAdminResult> ConnectAsync(
        Guid tenantId, PaymentProvider provider, string credential, Guid connectedByUserId,
        PaymentsEntitlementSubject subject, CancellationToken cancellationToken);

    Task<PaymentsAdminResult> RotateAsync(
        Guid tenantId, PaymentProvider provider, string newCredential, CancellationToken cancellationToken);

    Task<PaymentsAdminResult> UpdatePayoutAsync(
        Guid tenantId, PaymentProvider provider, string maskedAccountDisplay, string? recipientDisplayName, CancellationToken cancellationToken);

    Task<PaymentsAdminResult> DisconnectAsync(Guid tenantId, PaymentProvider provider, CancellationToken cancellationToken);

    // #2949 — the studio's booking payment-timing policy (required/optional/off). Read defaults to Off.
    Task<PaymentTimingPolicy> GetPaymentTimingPolicyAsync(Guid tenantId, CancellationToken cancellationToken);
    Task<PaymentsAdminResult> SetPaymentTimingPolicyAsync(Guid tenantId, PaymentTimingPolicy policy, CancellationToken cancellationToken);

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

    public PaymentProviderConnectionsClient(IServiceScopeFactory scopeFactory)
    {
        _scopeFactory = scopeFactory;
    }

    public async Task<PaymentTimingPolicy> GetPaymentTimingPolicyAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetPaymentTimingPolicyQueryHandler>();
        return await handler.HandleAsync(new GetPaymentTimingPolicyQuery(new TenantId(tenantId)), cancellationToken).ConfigureAwait(false);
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

    public async Task<bool> IsProAsync(PaymentsEntitlementSubject subject, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await IsProAsync(scope, subject, cancellationToken).ConfigureAwait(false);
    }

    private static Task<bool> IsProAsync(
        AsyncServiceScope scope, PaymentsEntitlementSubject subject, CancellationToken cancellationToken)
    {
        var entitlements = scope.ServiceProvider.GetRequiredService<IProEntitlementQuery>();
        return subject.IsPractitioner
            ? entitlements.IsProAsync(new PlatformActorId(subject.Id), cancellationToken)
            : entitlements.IsProAsync(new TenantId(subject.Id), cancellationToken);
    }

    public async Task<IReadOnlyList<PaymentProviderConnectionDto>> GetConnectionsAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetPaymentProviderConnectionsQueryHandler>();
        return await handler.HandleAsync(new GetPaymentProviderConnectionsQuery(new TenantId(tenantId)), cancellationToken).ConfigureAwait(false);
    }

    public async Task<PaymentsAdminResult> ConnectAsync(
        Guid tenantId, PaymentProvider provider, string credential, Guid connectedByUserId,
        PaymentsEntitlementSubject subject, CancellationToken cancellationToken)
    {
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
        if (provider.IsOnline()
            && !await IsProAsync(scope, subject, cancellationToken).ConfigureAwait(false))
            return PaymentsAdminResult.Fail("platform.pro_required");

        var handler = scope.ServiceProvider.GetRequiredService<ConnectPaymentProviderHandler>();
        try
        {
            await handler.HandleAsync(
                new ConnectPaymentProviderCommand(new TenantId(tenantId), provider, credential, null, connectedByUserId),
                cancellationToken).ConfigureAwait(false);
            return PaymentsAdminResult.Ok();
        }
        catch (InvalidOperationException ex)
        {
            return PaymentsAdminResult.Fail(ex.Message);
        }
    }

    public async Task<PaymentsAdminResult> RotateAsync(
        Guid tenantId, PaymentProvider provider, string newCredential, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<RotatePaymentProviderCredentialHandler>();
        try
        {
            await handler.HandleAsync(
                new RotatePaymentProviderCredentialCommand(new TenantId(tenantId), provider, newCredential),
                cancellationToken).ConfigureAwait(false);
            return PaymentsAdminResult.Ok();
        }
        catch (InvalidOperationException ex)
        {
            return PaymentsAdminResult.Fail(ex.Message);
        }
    }

    public async Task<PaymentsAdminResult> UpdatePayoutAsync(
        Guid tenantId, PaymentProvider provider, string maskedAccountDisplay, string? recipientDisplayName, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<UpdatePayoutDestinationHandler>();
        try
        {
            await handler.HandleAsync(
                new UpdatePayoutDestinationCommand(new TenantId(tenantId), provider, new PayoutDestination(maskedAccountDisplay, recipientDisplayName)),
                cancellationToken).ConfigureAwait(false);
            return PaymentsAdminResult.Ok();
        }
        catch (InvalidOperationException ex)
        {
            return PaymentsAdminResult.Fail(ex.Message);
        }
    }

    public async Task<PaymentsAdminResult> DisconnectAsync(Guid tenantId, PaymentProvider provider, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<DisconnectPaymentProviderHandler>();
        try
        {
            await handler.HandleAsync(
                new DisconnectPaymentProviderCommand(new TenantId(tenantId), provider),
                cancellationToken).ConfigureAwait(false);
            return PaymentsAdminResult.Ok();
        }
        catch (InvalidOperationException ex)
        {
            return PaymentsAdminResult.Fail(ex.Message);
        }
    }
}
