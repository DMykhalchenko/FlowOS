// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Messenger.Application.Commands;
using FlowOS.Modules.Messenger.Application.Ports;
using FlowOS.Modules.Messenger.Domain.Entities;

namespace FlowOS.Web.Messenger;

/// One row per surface, always both — a tenant with no connection for a surface says so explicitly
/// (AC2: honest absence, never silence) rather than omitting the row.
/// <param name="StatusCode">"Connected" | "Degraded" | "NotConnected" — never the disconnected-vs-never-
/// connected distinction, which the repository does not expose and the settings row does not need.</param>
/// <param name="PageName">Meta v2 L2 (#10243): which Page is connected — null for a connection made before #10247 stored it.</param>
/// <param name="Username">The Instagram @username, Instagram surface only.</param>
public sealed record MessengerPageStatusDto(
    MessengerSurface Surface,
    string StatusCode,
    string? DegradeReason,
    string? PageName = null,
    string? Username = null,
    DateTimeOffset? ConnectedAtUtc = null);

public interface IMessengerAdminClient
{
    Task<IReadOnlyList<MessengerPageStatusDto>> GetStatusAsync(Guid tenantId, CancellationToken cancellationToken);

    /// Disconnects the tenant's connection for this surface. Returns false when there was nothing to disconnect.
    Task<bool> DisconnectAsync(Guid tenantId, MessengerSurface surface, CancellationToken cancellationToken);
}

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
