// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Messenger.Domain.Entities;

namespace FlowOS.Modules.Messenger.Application.Queries;

public sealed record GetPlatformMessengerStateQuery(PlatformActorId ActorId);

// The badge states of «Сповіщення» (#7121). A PROJECTION over the person's rows, not a stored field.
public enum PlatformMessengerConnectionState
{
    NotConnected,
    AwaitingMessage,
    Connected,
    Revoked,
    Failed,
}

/// <param name="Available">The platform account for this surface is configured. When false the person
/// cannot connect at all; the UI decides whether that reads as «помилка» or hides the row.</param>
public sealed record PlatformMessengerSurfaceState(
    MessengerSurface Surface,
    PlatformMessengerConnectionState State,
    string? DisplayName,
    bool Available);

public sealed class GetPlatformMessengerStateHandler
{
    private static readonly MessengerSurface[] Surfaces = [MessengerSurface.Facebook, MessengerSurface.Instagram];

    private readonly IPlatformMessengerBindingRepository _bindings;
    private readonly PlatformMessengerOptions _options;
    private readonly TimeProvider _clock;

    public GetPlatformMessengerStateHandler(
        IPlatformMessengerBindingRepository bindings, PlatformMessengerOptions options, TimeProvider clock)
    {
        _bindings = bindings;
        _options = options;
        _clock = clock;
    }

    public async Task<IReadOnlyList<PlatformMessengerSurfaceState>> HandleAsync(
        GetPlatformMessengerStateQuery query, CancellationToken cancellationToken)
    {
        var now = _clock.GetUtcNow();
        var all = await _bindings.FindAllForActorAsync(query.ActorId, cancellationToken).ConfigureAwait(false);

        return Surfaces.Select(surface =>
        {
            var rows = all.Where(b => b.Surface == surface).OrderByDescending(b => b.CreatedAtUtc).ToList();

            // Precedence, not recency: a pending code minted while the person is already connected does not
            // make them «очікуємо повідомлення» — they ARE connected until a new message supersedes it.
            var active = rows.FirstOrDefault(b => b.Status == PlatformMessengerBindingStatus.Active);
            if (active is not null)
                return Project(surface, PlatformMessengerConnectionState.Connected, active.DisplayName);

            var failed = rows.FirstOrDefault(b => b.Status == PlatformMessengerBindingStatus.Failed);
            if (failed is not null)
                return Project(surface, PlatformMessengerConnectionState.Failed, failed.DisplayName);

            if (rows.Any(b => b.IsAwaitingMessage(now)))
                return Project(surface, PlatformMessengerConnectionState.AwaitingMessage, null);

            return rows.Any(b => b.Status == PlatformMessengerBindingStatus.Revoked)
                ? Project(surface, PlatformMessengerConnectionState.Revoked, null)
                : Project(surface, PlatformMessengerConnectionState.NotConnected, null);
        }).ToList();

        PlatformMessengerSurfaceState Project(
            MessengerSurface surface, PlatformMessengerConnectionState state, string? displayName) =>
            new(surface, state, displayName, _options.IsConfigured(surface));
    }
}
