// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Integrations.Application.Zoom;
using FlowOS.Modules.Integrations.Domain.Zoom;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Integrations;

// DEC-410 (#10373), boards TeachZoom* and EventWhereOnlineZoom*: the Zoom room of an online class, made BEFORE the class. The order is the one of the Google Meet link: make the meeting in the
// instructor's own Zoom, take the join link, create the class carrying it, and remove the meeting if the class cannot be created. A refusal creates nothing. Integrations never calls Scheduling:
// this client only talks to Zoom; the page composes it with the ordinary create.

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

// Each operation resolves what it needs from a fresh DI child scope (ADR-0014): the wizard and the settings sheet share a circuit with other components.
public sealed class ZoomClient : IZoomClient
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IReleaseFlagGate _flags;
    private readonly TimeProvider _time;

    public ZoomClient(IServiceScopeFactory scopeFactory, IReleaseFlagGate flags, TimeProvider time)
    {
        _scopeFactory = scopeFactory;
        _flags = flags;
        _time = time;
    }

    public bool IsEnabled => _flags.IsEnabled(ReleaseFlags.IntegrationsZoom);

    public async Task<ZoomConnectionState> GetConnectionAsync(PlatformActorId actor, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var view = await scope.ServiceProvider.GetRequiredService<GetZoomConnectionHandler>()
            .HandleAsync(new GetZoomConnectionQuery(actor), cancellationToken).ConfigureAwait(false);
        return new ZoomConnectionState(view.Status, view.Plan);
    }

    public async Task<ZoomChoice> GetChoiceAsync(PlatformActorId actor, CancellationToken cancellationToken)
    {
        if (!IsEnabled)
            return ZoomChoice.Hidden;

        var state = await GetConnectionAsync(actor, cancellationToken).ConfigureAwait(false);
        return state switch
        {
            { Status: ZoomConnectionStatus.Connected, Plan: ZoomPlan.Licensed } => ZoomChoice.AvailableLicensed,
            { Status: ZoomConnectionStatus.Connected } => ZoomChoice.AvailableBasic,
            { Status: ZoomConnectionStatus.Revoked } => ZoomChoice.Revoked,
            _ => ZoomChoice.Unavailable,
        };
    }

    public async Task<ZoomRoomResult> CreateAsync(
        PlatformActorId instructor, Guid pendingSlotId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, string? classText, CancellationToken cancellationToken)
    {
        if (!IsEnabled)
            return ZoomRoomResult.Fail(ZoomFailure.NotConnected);

        var minutes = Math.Clamp((int)Math.Ceiling((endUtc - startUtc).TotalMinutes), 1, 1440);
        await using var scope = _scopeFactory.CreateAsyncScope();
        try
        {
            var made = await scope.ServiceProvider.GetRequiredService<CreateZoomMeetingHandler>()
                .HandleAsync(new CreateZoomMeetingCommand(instructor, pendingSlotId, title, startUtc, minutes, classText, _time.GetUtcNow()), cancellationToken)
                .ConfigureAwait(false);
            return ZoomRoomResult.Ok(made.JoinUrl);
        }
        catch (InvalidOperationException ex)
        {
            return ZoomRoomResult.Fail(FailureOf(ex.Message));
        }
    }

    public async Task DiscardAsync(PlatformActorId instructor, Guid pendingSlotId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<DeleteZoomMeetingHandler>()
            .HandleAsync(new DeleteZoomMeetingCommand(instructor, pendingSlotId, _time.GetUtcNow()), cancellationToken).ConfigureAwait(false);
    }

    public async Task DisconnectAsync(PlatformActorId actor, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<DisconnectZoomHandler>()
            .HandleAsync(new DisconnectZoomCommand(actor, _time.GetUtcNow()), cancellationToken).ConfigureAwait(false);
    }

    // Domain error keys of the handlers, mapped to the four wordings the boards draw. Anything else (an unexpected key) reads as «Zoom did not make it».
    private static ZoomFailure FailureOf(string key) => key switch
    {
        ZoomErrors.NotConnected => ZoomFailure.NotConnected,
        ZoomErrors.ConnectionRevoked => ZoomFailure.Revoked,
        ZoomErrors.RateLimited => ZoomFailure.LimitReached,
        _ => ZoomFailure.Failed,
    };
}
