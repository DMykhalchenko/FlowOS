// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Messenger.Application.Commands;
using FlowOS.Modules.Messenger.Application.Ports;
using FlowOS.Modules.Messenger.Application.Queries;
using FlowOS.Modules.Messenger.Domain.Entities;

namespace FlowOS.Web.Messenger;

/// Whether this person's Facebook/Instagram is connected, and the deep link that would connect it.
/// <param name="DeepLink">Null when the studio has no working Page/IG connection for either surface —
/// there is nothing to connect TO (mirrors TelegramConnectionDto).</param>
public sealed record MessengerConnectionDto(bool IsConnected, string? DisplayName, string? DeepLink);

public interface IMessengerConnectClient
{
    Task<MessengerConnectionDto> GetAsync(Guid tenantId, Guid actorId, CancellationToken cancellationToken);

    /// Disconnects. Returns false when there was nothing to disconnect.
    Task<bool> DisconnectAsync(Guid tenantId, Guid actorId, CancellationToken cancellationToken);
}

// The settings-row caller — mirrors TelegramConnectClient's shape (ADR-0014: each operation resolves a
// FRESH DI child scope, never the circuit's, to avoid racing the circuit's shared DbContext, #2453).
// #3858 restores the connectable state #3854 had to remove: GetAsync now mints a MessengerLinkCode and
// hands back an m.me/ig.me deep link, the corrected mechanism (docs/architecture/messenger-identity-
// binding.md) — not #3708's retired OAuth route.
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

            // Instagram's ig.me deep link needs the IG account's USERNAME (Meta's own docs — see
            // messenger-identity-binding.md's open question #2); MessengerPageConnection.Username
            // carries it (#3858 follow-up), captured at connect time. A studio connected on Instagram
            // whose connection predates that field (Username null) falls through honestly rather than
            // minting a link from an id ig.me cannot resolve.
            if (surface == MessengerSurface.Instagram && page.Username is not { Length: > 0 })
                continue;

            // Not connected on this surface, but the studio HAS one — mint the one-time code and hand
            // back the deep link that carries it (#3858). The code is issued per view of the settings
            // row and dies the moment it is used, same discipline as Telegram (#2570, owner ruling).
            var issue = scope.ServiceProvider.GetRequiredService<IssueMessengerLinkCodeHandler>();
            var code = await issue
                .HandleAsync(new IssueMessengerLinkCodeCommand(tenant, actor, surface), cancellationToken)
                .ConfigureAwait(false);

            var deepLink = surface == MessengerSurface.Instagram
                ? $"https://ig.me/m/{page.Username}?ref={code}"
                : $"https://m.me/{page.PageId.Value}?ref={code}";

            return new MessengerConnectionDto(false, null, deepLink);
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
