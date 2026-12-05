// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.Localization;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Notifications;

/// <summary>
/// TRC-INTEREST-001 (#6233) — the Email half of the session-interest notification, and only that half: a
/// practitioner who never opened the InApp notification is told by Email, provided the request is still
/// <c>Open</c>. Owner ruling (2026-09-25): InApp first, Email only as a delayed fallback.
/// </summary>
/// <remarks>
/// <para><b>Narrow on purpose.</b> The pipeline has no channel-fallback mechanism, and this builds none: it is
/// a delayed check keyed by the request id, for one template. If a generic one is warranted it is its own
/// issue.</para>
///
/// <para><b>Nothing new is stored.</b> "Unread" is the InApp row's own <c>IsRead</c>, "still Open" is the
/// request's own status, and "already sent" is the Email row's existence in ANY status — a repeat sweep
/// therefore writes nothing, and a read, answered, withdrawn or expired request never gets an Email.</para>
///
/// <para><b>Due at <see cref="Delay"/> after the request</b> (D52-X63l). A request that names a date is mailed no later than
/// half-way to it, and never after it.</para>
/// </remarks>
public sealed class SessionInterestEmailFallbackSweeper
{
    // D52-X63l (owner 05.12): one e-mail when the request was not opened for 48 hours. A dated request that is closer than
    // twice this still mails half-way to its moment.
    internal static readonly TimeSpan Delay = TimeSpan.FromHours(48);

    // How far back a missed tick (downtime) is still made good. The lookback is bounded because a fallback
    // matters only shortly after it is due; rescanning every unread row ever written would not.
    internal static readonly TimeSpan CatchUp = TimeSpan.FromHours(24);

    private readonly INotificationRepository _notifications;
    private readonly ISessionInterestRequestRepository _requests;
    private readonly RequestNotificationHandler _requestNotification;
    private readonly ILogger<SessionInterestEmailFallbackSweeper> _logger;

    public SessionInterestEmailFallbackSweeper(
        INotificationRepository notifications,
        ISessionInterestRequestRepository requests,
        RequestNotificationHandler requestNotification,
        ILogger<SessionInterestEmailFallbackSweeper> logger)
    {
        _notifications = notifications;
        _requests = requests;
        _requestNotification = requestNotification;
        _logger = logger;
    }

    internal static DateTimeOffset DueAt(DateTimeOffset requestedAtUtc, DateTimeOffset? requestedFor)
    {
        if (requestedFor is not { } windowStartsAt)
            return requestedAtUtc + Delay;

        var untilWindow = windowStartsAt - requestedAtUtc;
        return requestedAtUtc + (untilWindow < Delay * 2 ? untilWindow / 2 : Delay);
    }

    // Returns the number of Emails requested this sweep (for logging only).
    public async Task<int> SweepAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var unread = await _notifications.GetUnreadAsync(
            TenantId.Platform, NotificationChannel.InApp, SessionInterestRequestedNotificationHandler.TemplateKey,
            now - CatchUp - Delay, now, cancellationToken).ConfigureAwait(false);

        var sent = 0;
        foreach (var inApp in unread)
        {
            try
            {
                if (await FallBackAsync(inApp, now, cancellationToken).ConfigureAwait(false))
                    sent++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // One bad row must not starve the rest; the next tick retries it.
                _logger.LogError(ex, "SessionInterest email fallback failed for notification {NotificationId}.", inApp.Id);
            }
        }

        return sent;
    }

    private async Task<bool> FallBackAsync(NotificationRequest inApp, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(inApp.CorrelationKey, out var requestGuid))
            return false;

        var request = await _requests.FindAsync(SessionInterestRequestId.From(requestGuid), cancellationToken).ConfigureAwait(false);
        // Only an addressed request was ever notified (#12147 layer 2b). A dated one is not mailed after its moment.
        if (request is not { Status: RequestStatus.Open } || request.Window is { } window && window.StartsAt <= now)
            return false;

        if (now < DueAt(inApp.RequestedAtUtc, request.Window?.StartsAt))
            return false;

        if (await _notifications.ExistsAnyStatusForCorrelationAsync(
                TenantId.Platform, inApp.RecipientRef, inApp.CorrelationKey, NotificationChannel.Email,
                SessionInterestRequestedNotificationHandler.TemplateKey, cancellationToken).ConfigureAwait(false))
            return false;

        try
        {
            await _requestNotification.HandleAsync(
                new RequestNotificationCommand(
                    TenantId.Platform, NotificationChannel.Email, SessionInterestRequestedNotificationHandler.TemplateKey,
                    inApp.RecipientRef, inApp.CorrelationKey, inApp.Parameters),
                cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (InvalidOperationException ex) when (ex.Message == DomainErrorCodes.Notification.DuplicateRequest)
        {
            return false;
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            _logger.LogWarning(
                "Domain refused the session-interest email fallback for request {RequestId}: {Code}. Not retried.",
                inApp.CorrelationKey, ex.Message);
            return false;
        }
    }
}
