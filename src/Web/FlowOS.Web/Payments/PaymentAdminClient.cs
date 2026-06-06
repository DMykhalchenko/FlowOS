using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Web.Payments;

public interface IPaymentAdminClient
{
    Task<PagedResult<PaymentDto>> GetPaymentsAsync(TenantId tenantId, PaymentStatus? status, int page, int pageSize, CancellationToken cancellationToken);
    Task<LiqPayCheckoutResult> GenerateCheckoutAsync(TenantId tenantId, Guid clientId, string orderId, long amountKopecks, string description, string callbackUrl, string returnUrl, CancellationToken cancellationToken);
}

public sealed class PaymentAdminClient : IPaymentAdminClient
{
    private readonly GetTenantPaymentsQueryHandler _getPayments;
    private readonly GenerateLiqPayCheckoutHandler _checkout;

    public PaymentAdminClient(
        GetTenantPaymentsQueryHandler getPayments,
        GenerateLiqPayCheckoutHandler checkout)
    {
        _getPayments = getPayments;
        _checkout = checkout;
    }

    public Task<PagedResult<PaymentDto>> GetPaymentsAsync(
        TenantId tenantId,
        PaymentStatus? status,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
        => _getPayments.HandleAsync(
            new GetTenantPaymentsQuery(tenantId, PageRequest.Of(page, pageSize), status),
            cancellationToken);

    public Task<LiqPayCheckoutResult> GenerateCheckoutAsync(
        TenantId tenantId,
        Guid clientId,
        string orderId,
        long amountKopecks,
        string description,
        string callbackUrl,
        string returnUrl,
        CancellationToken cancellationToken)
        => _checkout.HandleAsync(
            new GenerateLiqPayCheckoutCommand(
                tenantId, new PaymentClientId(clientId), orderId,
                amountKopecks, description, callbackUrl, returnUrl),
            cancellationToken);
}
