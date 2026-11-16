// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Web.Payments;

// DEC-260 D23-K7 / K8 — the studio's «приймаємо готівку» and «Куди повертаємо». Its own client rather than members of
// IPaymentProviderConnectionsClient: that one is about credentials, and these two are settings of the studio's own.
// Each operation resolves its handler from a fresh DI child scope (ADR-0014 / #2453).
public interface ITenantPaymentSettingsClient
{
    Task<TenantPaymentSettings> GetAsync(Guid tenantId, CancellationToken cancellationToken);
    Task SetCashAcceptedAsync(Guid tenantId, bool accepted, CancellationToken cancellationToken);
    Task SetRefundDestinationAsync(Guid tenantId, RefundDestination destination, CancellationToken cancellationToken);
}

public sealed class TenantPaymentSettingsClient : ITenantPaymentSettingsClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public TenantPaymentSettingsClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<TenantPaymentSettings> GetAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<GetTenantPaymentSettingsQueryHandler>()
            .HandleAsync(new GetTenantPaymentSettingsQuery(new TenantId(tenantId)), cancellationToken).ConfigureAwait(false);
    }

    public async Task SetCashAcceptedAsync(Guid tenantId, bool accepted, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<SetCashAcceptedHandler>()
            .HandleAsync(new SetCashAcceptedCommand(new TenantId(tenantId), accepted), cancellationToken).ConfigureAwait(false);
    }

    public async Task SetRefundDestinationAsync(Guid tenantId, RefundDestination destination, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<SetRefundDestinationHandler>()
            .HandleAsync(new SetRefundDestinationCommand(new TenantId(tenantId), destination), cancellationToken).ConfigureAwait(false);
    }
}
