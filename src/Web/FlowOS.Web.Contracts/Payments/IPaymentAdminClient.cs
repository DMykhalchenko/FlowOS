// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Payments;

public interface IPaymentAdminClient
{
    Task<PagedResult<PaymentDto>> GetPaymentsAsync(TenantId tenantId, PaymentStatus? status, int page, int pageSize, CancellationToken cancellationToken);
    // #5180 — returns whichever ONLINE rail the payee actually has Connected, not a LiqPay-shaped result.
    // Two callback URLs because the two rails name different routes with different shapes, and the caller
    // already knows its own base URL (GenerateOnlineCheckoutCommand's own reasoning, #5047).
    Task<OnlineCheckoutResult> GenerateCheckoutAsync(TenantId tenantId, Guid clientId, string orderId, long amountKopecks, string description, string liqPayCallbackUrl, string monobankWebHookUrl, string returnUrl, string? clientDisplayName, CancellationToken cancellationToken);
}
