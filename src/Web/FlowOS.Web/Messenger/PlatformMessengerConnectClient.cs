// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Messenger.Application.Commands;
using FlowOS.Modules.Messenger.Application.Queries;
using FlowOS.Modules.Messenger.Domain.Entities;

namespace FlowOS.Web.Messenger;

/// The settings row's view of the person's own Facebook/Instagram bindings on the FlowOS-operated platform
/// Page (#7121, DEC-167). Keyed on the person alone — no tenant, no studio.
public interface IPlatformMessengerConnectClient
{
    /// Both surfaces, always Facebook then Instagram. Never mints anything.
    Task<IReadOnlyList<PlatformMessengerSurfaceState>> GetAsync(Guid actorId, CancellationToken cancellationToken);

    /// The explicit «Підключити»: mints a code and returns the deep link that carries it. Throws the domain's
    /// own rejection (`messenger.platform_page.not_configured`) when the surface is not configured — the caller
    /// wraps it in `DomainAction`, as every other settings action does.
    Task<string> ConnectAsync(Guid actorId, MessengerSurface surface, CancellationToken cancellationToken);

    Task DisconnectAsync(Guid actorId, MessengerSurface surface, CancellationToken cancellationToken);
}

// ADR-0014: every operation resolves a FRESH DI child scope, never the circuit's — the circuit's DbContext is
// shared by every component on screen and two overlapping async calls race on it (#2453). Compliant from day
// one, so it needs no entry on WebClientScopeIsolationGuardTests' allowlist.
public sealed class PlatformMessengerConnectClient : IPlatformMessengerConnectClient
{
    private const string RevokedByOwner = "revoked_by_person";

    private readonly IServiceScopeFactory _scopeFactory;

    public PlatformMessengerConnectClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<IReadOnlyList<PlatformMessengerSurfaceState>> GetAsync(Guid actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<GetPlatformMessengerStateHandler>()
            .HandleAsync(new GetPlatformMessengerStateQuery(new PlatformActorId(actorId)), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<string> ConnectAsync(Guid actorId, MessengerSurface surface, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var link = await scope.ServiceProvider.GetRequiredService<IssuePlatformMessengerBindingHandler>()
            .HandleAsync(new IssuePlatformMessengerBindingCommand(new PlatformActorId(actorId), surface), cancellationToken)
            .ConfigureAwait(false);
        return link.DeepLink;
    }

    public async Task DisconnectAsync(Guid actorId, MessengerSurface surface, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<RevokePlatformMessengerBindingHandler>()
            .HandleAsync(new RevokePlatformMessengerBindingCommand(new PlatformActorId(actorId), surface, RevokedByOwner), cancellationToken)
            .ConfigureAwait(false);
    }
}
