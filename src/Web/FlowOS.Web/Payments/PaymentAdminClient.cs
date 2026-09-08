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

// Each operation resolves its handler from a fresh DI child scope instead of
// constructor-injecting it, so overlapping calls from a page and its children never share
// (and race on) the one circuit-scoped DbContext — the hazard behind #2453. See ADR-0014.
public sealed class PaymentAdminClient : IPaymentAdminClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public PaymentAdminClient(IServiceScopeFactory scopeFactory)
    {
        _scopeFactory = scopeFactory;
    }

    public async Task<PagedResult<PaymentDto>> GetPaymentsAsync(
        TenantId tenantId,
        PaymentStatus? status,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetTenantPaymentsQueryHandler>();
        return await handler.HandleAsync(
            new GetTenantPaymentsQuery(tenantId, PageRequest.Of(page, pageSize), status),
            cancellationToken).ConfigureAwait(false);
    }

    // #5180 — through GenerateOnlineCheckoutHandler, not GenerateLiqPayCheckoutHandler. This was the last
    // checkout call site still naming a rail: #5047 moved booking and membership onto the agnostic command
    // and this admin path was never migrated, so a studio connected only to Monobank was handed a
    // LiqPay-shaped refusal after filling the whole form.
    public async Task<OnlineCheckoutResult> GenerateCheckoutAsync(
        TenantId tenantId,
        Guid clientId,
        string orderId,
        long amountKopecks,
        string description,
        string liqPayCallbackUrl,
        string monobankWebHookUrl,
        string returnUrl,
        string? clientDisplayName,
        CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GenerateOnlineCheckoutHandler>();
        return await handler.HandleAsync(
            new GenerateOnlineCheckoutCommand(
                // #4544 — as in PaymentEndpoints: the studio is the payee of a charge it opens itself,
                // and an existing order's own payee still wins inside the handler.
                tenantId, ConnectionOwner.Studio(tenantId), PaymentClientId.ForCrmClient(clientId), orderId,
                amountKopecks, description, liqPayCallbackUrl, monobankWebHookUrl, returnUrl,
                // #5389 — the host already picked this client via FlowClientPicker before submitting.
                ClientDisplayName: clientDisplayName),
            cancellationToken).ConfigureAwait(false);
    }
}
