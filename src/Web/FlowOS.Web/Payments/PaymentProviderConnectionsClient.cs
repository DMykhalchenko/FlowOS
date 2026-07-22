using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;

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

public sealed class PaymentProviderConnectionsClient : IPaymentProviderConnectionsClient
{
    private readonly GetPaymentProviderConnectionsQueryHandler _getConnections;
    private readonly ConnectPaymentProviderHandler _connect;
    private readonly RotatePaymentProviderCredentialHandler _rotate;
    private readonly UpdatePayoutDestinationHandler _updatePayout;
    private readonly DisconnectPaymentProviderHandler _disconnect;
    private readonly GetPaymentTimingPolicyQueryHandler _getPolicy;
    private readonly SetPaymentTimingPolicyHandler _setPolicy;
    private readonly GetTrialClassPolicyQueryHandler _getTrialPolicy;
    private readonly SetTrialClassPolicyHandler _setTrialPolicy;

    public PaymentProviderConnectionsClient(
        GetPaymentProviderConnectionsQueryHandler getConnections,
        ConnectPaymentProviderHandler connect,
        RotatePaymentProviderCredentialHandler rotate,
        UpdatePayoutDestinationHandler updatePayout,
        DisconnectPaymentProviderHandler disconnect,
        GetPaymentTimingPolicyQueryHandler getPolicy,
        SetPaymentTimingPolicyHandler setPolicy,
        GetTrialClassPolicyQueryHandler getTrialPolicy,
        SetTrialClassPolicyHandler setTrialPolicy)
    {
        _getConnections = getConnections;
        _connect = connect;
        _rotate = rotate;
        _updatePayout = updatePayout;
        _disconnect = disconnect;
        _getPolicy = getPolicy;
        _setPolicy = setPolicy;
        _getTrialPolicy = getTrialPolicy;
        _setTrialPolicy = setTrialPolicy;
    }

    public Task<PaymentTimingPolicy> GetPaymentTimingPolicyAsync(Guid tenantId, CancellationToken cancellationToken)
        => _getPolicy.HandleAsync(new GetPaymentTimingPolicyQuery(new TenantId(tenantId)), cancellationToken);

    public async Task<PaymentsAdminResult> SetPaymentTimingPolicyAsync(Guid tenantId, PaymentTimingPolicy policy, CancellationToken cancellationToken)
    {
        await _setPolicy.HandleAsync(new SetPaymentTimingPolicyCommand(new TenantId(tenantId), policy), cancellationToken);
        return PaymentsAdminResult.Ok();
    }

    public Task<TrialClassPolicyResult> GetTrialClassPolicyAsync(Guid tenantId, CancellationToken cancellationToken)
        => _getTrialPolicy.HandleAsync(new GetTrialClassPolicyQuery(new TenantId(tenantId)), cancellationToken);

    public async Task<PaymentsAdminResult> SetTrialClassPolicyAsync(
        Guid tenantId, bool enabled, TrialPricingMode mode, long? discountedPriceKopecks, CancellationToken cancellationToken)
    {
        try
        {
            await _setTrialPolicy.HandleAsync(
                new SetTrialClassPolicyCommand(new TenantId(tenantId), enabled, mode, discountedPriceKopecks), cancellationToken);
            return PaymentsAdminResult.Ok();
        }
        catch (InvalidOperationException ex)
        {
            // The aggregate re-guards the mode/price invariants (trial.free_mode_forbids_price /
            // trial.discounted_price_required); surface the key rather than a 500.
            return PaymentsAdminResult.Fail(ex.Message);
        }
    }

    public Task<IReadOnlyList<PaymentProviderConnectionDto>> GetConnectionsAsync(Guid tenantId, CancellationToken cancellationToken)
        => _getConnections.HandleAsync(new GetPaymentProviderConnectionsQuery(new TenantId(tenantId)), cancellationToken);

    public async Task<PaymentsAdminResult> ConnectAsync(
        Guid tenantId, PaymentProvider provider, string credential, Guid connectedByUserId, CancellationToken cancellationToken)
    {
        try
        {
            await _connect.HandleAsync(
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
        try
        {
            await _rotate.HandleAsync(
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
        try
        {
            await _updatePayout.HandleAsync(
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
        try
        {
            await _disconnect.HandleAsync(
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
