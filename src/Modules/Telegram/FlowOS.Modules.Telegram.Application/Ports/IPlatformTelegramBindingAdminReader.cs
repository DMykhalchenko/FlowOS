// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Telegram.Application.Ports;

/// <summary>One ACTIVE platform binding, as a platform operator sees it.</summary>
public sealed record ActiveTelegramBindingView(Guid ActorId, long TelegramUserId, DateTimeOffset ActivatedAtUtc);

/// <summary>A Telegram user with an ACTIVE platform binding under more than one actor (FlowOS#5876).</summary>
public sealed record DuplicateTelegramUser(long TelegramUserId, IReadOnlyList<ActiveTelegramBindingView> Bindings);

/// #5879 — the operator-facing read side of the platform bot's bindings, kept apart from
/// <see cref="IPlatformTelegramBindingRepository"/>, which serves the person's own flows. Every method
/// names other people's bindings, so only a surface behind <c>AuthorizationPolicies.PlatformAdmin</c> may
/// call it. Read-only: nothing here revokes, supersedes or repairs a binding.
public interface IPlatformTelegramBindingAdminReader
{
    /// <summary>Active bindings for exactly these actors. Revoked and never-activated rows are excluded.</summary>
    Task<IReadOnlyList<ActiveTelegramBindingView>> ListActiveForActorsAsync(
        IReadOnlyCollection<Guid> actorIds, CancellationToken cancellationToken);

    /// <summary>Telegram users held ACTIVE by more than one actor. A user held by exactly one is never listed.</summary>
    Task<IReadOnlyList<DuplicateTelegramUser>> ListUsersActiveUnderMultipleActorsAsync(
        CancellationToken cancellationToken);
}
