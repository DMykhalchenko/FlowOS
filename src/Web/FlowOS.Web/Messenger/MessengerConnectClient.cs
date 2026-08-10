using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Messenger.Application.Commands;
using FlowOS.Modules.Messenger.Application.Ports;
using FlowOS.Modules.Messenger.Application.Queries;
using FlowOS.Modules.Messenger.Domain.Entities;

namespace FlowOS.Web.Messenger;

/// Whether this person's Facebook/Instagram is connected, and the display name shown on-record.
/// <param name="ConnectRouteSurface">#3854 — always null. #3708's OAuth connect route
/// (`/connect/messenger/{surface}/start`) was removed: it could never produce a real Send-API PSID
/// (see docs/architecture/messenger-identity-binding.md). Kept as a field, not deleted, so the settings
/// row's existing "connectable" branch does not need touching twice — the corrected design (a link-code
/// deep link, not an OAuth route) will repopulate it once its follow-up Feature issue ships.</param>
public sealed record MessengerConnectionDto(bool IsConnected, string? DisplayName, string? ConnectRouteSurface);

public interface IMessengerConnectClient
{
    Task<MessengerConnectionDto> GetAsync(Guid tenantId, Guid actorId, CancellationToken cancellationToken);

    /// Disconnects. Returns false when there was nothing to disconnect.
    Task<bool> DisconnectAsync(Guid tenantId, Guid actorId, CancellationToken cancellationToken);
}

// The settings-row caller for #3708 — mirrors TelegramConnectClient's shape (ADR-0014: each operation
// resolves a FRESH DI child scope, never the circuit's, to avoid racing the circuit's shared DbContext,
// #2453). #3854 removed the OAuth-start route hint this used to mint here: it could never produce a real
// Send-API PSID (docs/architecture/messenger-identity-binding.md), so GetAsync now only ever reports an
// EXISTING binding as connected — there is currently no code path that creates a new one.
//
// Only one row for both surfaces (component-canon spec, #3708 open item): the first surface (Facebook,
// then Instagram) with a connected studio Page wins, both for reading connection state and for the
// Connect action. A studio with both surfaces connected is a two-binding case with no design yet.
public sealed class MessengerConnectClient : IMessengerConnectClient
{
    private const string RevokedByOwner = "revoked_by_person";

    private static readonly MessengerSurface[] SurfaceOrder = [MessengerSurface.Facebook, MessengerSurface.Instagram];

    private readonly IServiceScopeFactory _scopeFactory;

    public MessengerConnectClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<MessengerConnectionDto> GetAsync(Guid tenantId, Guid actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();

        var tenant = new TenantId(tenantId);
        var actor = new PlatformActorId(actorId);

        var pages = scope.ServiceProvider.GetRequiredService<IMessengerPageConnectionRepository>();
        var bindings = scope.ServiceProvider.GetRequiredService<IMessengerIdentityBindingRepository>();

        // #3854 — no OAuth route to offer any more, so this no longer looks for "the first connectable
        // surface": only an EXISTING binding (created before the correction) can still report connected.
        foreach (var surface in SurfaceOrder)
        {
            var page = await pages.FindConnectedByTenantAsync(tenant, surface, cancellationToken).ConfigureAwait(false);
            if (page is null)
                continue;

            var active = await bindings
                .FindActiveByActorIdAsync(tenant, actor, page.PageId, surface, cancellationToken)
                .ConfigureAwait(false);

            if (active is not null)
                return new MessengerConnectionDto(true, active.DisplayName, null);
        }

        return new MessengerConnectionDto(false, null, null);
    }

    public async Task<bool> DisconnectAsync(Guid tenantId, Guid actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();

        var tenant = new TenantId(tenantId);
        var actor = new PlatformActorId(actorId);

        var pages = scope.ServiceProvider.GetRequiredService<IMessengerPageConnectionRepository>();
        var bindings = scope.ServiceProvider.GetRequiredService<IMessengerIdentityBindingRepository>();

        foreach (var surface in SurfaceOrder)
        {
            var page = await pages.FindConnectedByTenantAsync(tenant, surface, cancellationToken).ConfigureAwait(false);
            if (page is null)
                continue;

            var active = await bindings
                .FindActiveByActorIdAsync(tenant, actor, page.PageId, surface, cancellationToken)
                .ConfigureAwait(false);

            if (active is null)
                continue;

            var revoke = scope.ServiceProvider.GetRequiredService<RevokeMessengerIdentityBindingHandler>();
            await revoke
                .HandleAsync(new RevokeMessengerIdentityBindingCommand(tenant, actor, page.PageId, surface, RevokedByOwner), cancellationToken)
                .ConfigureAwait(false);

            return true;
        }

        return false;
    }
}
