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

    public PaymentProviderConnectionsClient(
        GetPaymentProviderConnectionsQueryHandler getConnections,
        ConnectPaymentProviderHandler connect,
        RotatePaymentProviderCredentialHandler rotate,
        UpdatePayoutDestinationHandler updatePayout,
        DisconnectPaymentProviderHandler disconnect,
        GetPaymentTimingPolicyQueryHandler getPolicy,
        SetPaymentTimingPolicyHandler setPolicy)
    {
        _getConnections = getConnections;
        _connect = connect;
        _rotate = rotate;
        _updatePayout = updatePayout;
        _disconnect = disconnect;
        _getPolicy = getPolicy;
        _setPolicy = setPolicy;
    }

    public Task<PaymentTimingPolicy> GetPaymentTimingPolicyAsync(Guid tenantId, CancellationToken cancellationToken)
        => _getPolicy.HandleAsync(new GetPaymentTimingPolicyQuery(new TenantId(tenantId)), cancellationToken);

    public async Task<PaymentsAdminResult> SetPaymentTimingPolicyAsync(Guid tenantId, PaymentTimingPolicy policy, CancellationToken cancellationToken)
    {
        await _setPolicy.HandleAsync(new SetPaymentTimingPolicyCommand(new TenantId(tenantId), policy), cancellationToken);
        return PaymentsAdminResult.Ok();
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
