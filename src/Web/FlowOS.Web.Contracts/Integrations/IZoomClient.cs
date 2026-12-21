// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Integrations.Application.Zoom;
using FlowOS.Modules.Integrations.Domain.Zoom;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Integrations;

// What step «Де» offers for «Zoom»: hidden with the release flag off or no connection row yet shown as Unavailable; Revoked when Zoom stopped accepting the access; Licensed / Basic when it works.
public enum ZoomChoice
{
    Hidden,
    // Not connected: the option is locked with the reason in words (EventWhereOnlineZoomOff).
    Unavailable,
    // Zoom stopped accepting the access (EventWhereOnlineZoomRevoked).
    Revoked,
    // Connected, a free account: one shared link (EventWhereOnlineZoomBasic).
    AvailableBasic,
    // Connected, a paid account (EventWhereOnlineZoom).
    AvailableLicensed,
}

public enum ZoomFailure
{
    NotConnected,
    Revoked,
    // The host's daily limit of new meetings is used (EventWhereOnlineZoomLimit).
    LimitReached,
    // Zoom refused, or the outcome is not known: the same key is tried again by the next «Створити» and finds what, if anything, was made.
    Failed,
}

public sealed record ZoomRoomResult(string? JoinUrl, ZoomFailure? Failure)
{
    public static ZoomRoomResult Ok(string joinUrl) => new(joinUrl, null);

    public static ZoomRoomResult Fail(ZoomFailure failure) => new(null, failure);
}

// What «Налаштування → Викладання → Zoom» shows: never a token.
public sealed record ZoomConnectionState(ZoomConnectionStatus Status, ZoomPlan? Plan);

public interface IZoomClient
{
    bool IsEnabled { get; }

    // The state of the person's connection. A database read, no call to Zoom.
    Task<ZoomConnectionState> GetConnectionAsync(PlatformActorId actor, CancellationToken cancellationToken);

    Task<ZoomChoice> GetChoiceAsync(PlatformActorId actor, CancellationToken cancellationToken);

    // `pendingSlotId` is the idempotency key (DEC-410): the SAME value on every retry of one «Створити», so a retry finds the meeting an earlier try made instead of making another.
    Task<ZoomRoomResult> CreateAsync(PlatformActorId instructor, Guid pendingSlotId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, string? classText, CancellationToken cancellationToken);

    // The class could not be created after the meeting was: remove the meeting again. Best effort — the caller logs a failure, never throws it.
    Task DiscardAsync(PlatformActorId instructor, Guid pendingSlotId, CancellationToken cancellationToken);

    Task DisconnectAsync(PlatformActorId actor, CancellationToken cancellationToken);
}
