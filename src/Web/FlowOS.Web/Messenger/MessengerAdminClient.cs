// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Messenger.Application.Commands;
using FlowOS.Modules.Messenger.Application.Ports;
using FlowOS.Modules.Messenger.Domain.Entities;

namespace FlowOS.Web.Messenger;

// The studio-admin twin of MessengerConnectClient (#3708) / TelegramAdminClient — each operation
// resolves a FRESH DI child scope (ADR-0014), never the circuit's, so it cannot race the shared
// DbContext with whatever else the settings page is loading (#2453).
public sealed class MessengerAdminClient : IMessengerAdminClient
{
    private static readonly MessengerSurface[] AllSurfaces = [MessengerSurface.Facebook, MessengerSurface.Instagram];

    private readonly IServiceScopeFactory _scopeFactory;

    public MessengerAdminClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<IReadOnlyList<MessengerPageStatusDto>> GetStatusAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var tenant = new TenantId(tenantId);
        var pages = scope.ServiceProvider.GetRequiredService<IMessengerPageConnectionRepository>();

        var results = new List<MessengerPageStatusDto>(AllSurfaces.Length);
        foreach (var surface in AllSurfaces)
        {
            var connection = await pages.FindConnectedByTenantAsync(tenant, surface, cancellationToken).ConfigureAwait(false);
            results.Add(connection is null
                ? new MessengerPageStatusDto(surface, "NotConnected", null)
                : new MessengerPageStatusDto(
                    surface, connection.Status.ToString(), connection.DegradeReason, connection.PageName, connection.Username, connection.ConnectedAtUtc));
        }

        return results;
    }

    public async Task<bool> DisconnectAsync(Guid tenantId, MessengerSurface surface, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var tenant = new TenantId(tenantId);

        var pages = scope.ServiceProvider.GetRequiredService<IMessengerPageConnectionRepository>();
        var connection = await pages.FindConnectedByTenantAsync(tenant, surface, cancellationToken).ConfigureAwait(false);
        if (connection is null)
            return false;

        var disconnect = scope.ServiceProvider.GetRequiredService<DisconnectMessengerPageHandler>();
        await disconnect
            .HandleAsync(new DisconnectMessengerPageCommand(tenant, connection.PageId, surface), cancellationToken)
            .ConfigureAwait(false);

        return true;
    }
}
