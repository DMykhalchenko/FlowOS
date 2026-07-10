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

    public PaymentProviderConnectionsClient(
        GetPaymentProviderConnectionsQueryHandler getConnections,
        ConnectPaymentProviderHandler connect,
        RotatePaymentProviderCredentialHandler rotate,
        UpdatePayoutDestinationHandler updatePayout,
        DisconnectPaymentProviderHandler disconnect)
    {
        _getConnections = getConnections;
        _connect = connect;
        _rotate = rotate;
        _updatePayout = updatePayout;
        _disconnect = disconnect;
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
