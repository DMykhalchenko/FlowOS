// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Payments;

public interface IPaymentProviderConnectionsClient
{
    Task<IReadOnlyList<PaymentProviderConnectionDto>> GetConnectionsAsync(Guid tenantId, CancellationToken cancellationToken);

    Task<PaymentsAdminResult> ConnectAsync(
        Guid tenantId, PaymentProvider provider, string credential, Guid connectedByUserId, CancellationToken cancellationToken);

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

    public async Task<IReadOnlyList<PaymentProviderConnectionDto>> GetConnectionsAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetPaymentProviderConnectionsQueryHandler>();
        return await handler.HandleAsync(new GetPaymentProviderConnectionsQuery(new TenantId(tenantId)), cancellationToken).ConfigureAwait(false);
    }

    public async Task<PaymentsAdminResult> ConnectAsync(
        Guid tenantId, PaymentProvider provider, string credential, Guid connectedByUserId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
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
