using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Messenger.Application.Commands;
using FlowOS.Modules.Messenger.Application.Ports;
using FlowOS.Modules.Messenger.Application.Queries;
using FlowOS.Modules.Messenger.Domain.Entities;

namespace FlowOS.Web.Messenger;

/// Whether this person's Facebook/Instagram is connected, the display name shown on-record, and (when
/// connectable) which surface's OAuth start route the settings row should link to.
/// <param name="ConnectRouteSurface">Lowercase route segment ("facebook"/"instagram") for
/// `/connect/messenger/{surface}/start`. Null when connected (nothing to start) or unavailable (nothing
/// to connect TO — no studio Page for either surface, #3709 not shipped in this tenant yet).</param>
public sealed record MessengerConnectionDto(bool IsConnected, string? DisplayName, string? ConnectRouteSurface);

public interface IMessengerConnectClient
{
    Task<MessengerConnectionDto> GetAsync(Guid tenantId, Guid actorId, CancellationToken cancellationToken);

    /// Disconnects. Returns false when there was nothing to disconnect.
    Task<bool> DisconnectAsync(Guid tenantId, Guid actorId, CancellationToken cancellationToken);
}

// The settings-row caller for #3708 — mirrors TelegramConnectClient's shape exactly (ADR-0014: each
// operation resolves a FRESH DI child scope, never the circuit's, to avoid racing the circuit's shared
// DbContext, #2453), swapping Telegram's deep-link mint for an OAuth-start route hint, since a Meta
// consent dialog cannot be opened from a Blazor @onclick — it needs a real full-page navigation.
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

        string? firstConnectableSurface = null;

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

            firstConnectableSurface ??= RouteSegment(surface);
        }

        return new MessengerConnectionDto(false, null, firstConnectableSurface);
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

    private static string RouteSegment(MessengerSurface surface) => surface switch
    {
        MessengerSurface.Facebook => "facebook",
        MessengerSurface.Instagram => "instagram",
        _ => throw new InvalidOperationException("messenger.surface_unsupported"),
    };
}
