// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Booking;

public interface IStudioPublicLinkClient
{
    Task<string?> GetSlugAsync(TenantId tenantId, CancellationToken cancellationToken);
}

// #7380 — the studio's public slug for the «Посилання для соцмереж» group. Resolved from a fresh DI child
// scope per call (ADR-0014): the group renders inside IntegrationsSettingsBody, whose own load runs
// concurrently on the same circuit.
public sealed class StudioPublicLinkClient : IStudioPublicLinkClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public StudioPublicLinkClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<string?> GetSlugAsync(TenantId tenantId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var tenant = await scope.ServiceProvider.GetRequiredService<ITenantRepository>()
            .FindAsync(tenantId, cancellationToken).ConfigureAwait(false);
        return tenant?.Slug;
    }
}
