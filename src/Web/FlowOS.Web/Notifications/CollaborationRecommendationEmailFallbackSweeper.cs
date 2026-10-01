// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Web.Localization;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Notifications;

/// <summary>
/// TRC-COLLAB-RECOMMEND-001 (#6777) — the Email half of the collaboration-recommendation notification, and only
/// that half: a recipient who never opened the InApp card is told by Email, provided the recommendation is still
/// <c>Open</c>. The same owner-ruled shape as <see cref="SessionInterestEmailFallbackSweeper"/> (InApp first, Email
/// only as a delayed fallback), and the same narrowness: no channel-fallback mechanism is built here.
/// </summary>
/// <remarks>
/// <para><b>Driven by the recommendation, not by the unread rows.</b> The session-interest sweep reads every unread
/// row of one template under one tenant; this one cannot, because a recommendation to a studio is filed under that
/// studio's tenant and the unread query is per tenant. It asks the Open recommendations made in the window, re-derives
/// each one's recipients from <see cref="CollaborationRecommendationAddressingResolver"/> — the handler's own
/// answer — and looks for the recipient's InApp row by its recipient ref.</para>
///
/// <para><b>Nothing new is stored.</b> "Unread" is the InApp row's own <c>IsRead</c>, "still Open" is the
/// recommendation's own status, and "already sent" is the Email row's existence in ANY status — a repeat sweep
/// writes nothing, and a dismissed, expired or superseded recommendation never gets an Email.</para>
///
/// <para><b>Email only when an address resolves</b> is the pipeline's decision, not this class's: a recipient with no
/// address ends up <c>Undeliverable</c> on that one row and nothing here retries it.</para>
/// </remarks>
public sealed class CollaborationRecommendationEmailFallbackSweeper
{
    // Long enough that someone in the product sees the InApp card first; short enough that the recommendation, which
    // lapses after seven days, is still worth acting on. Matches the session-interest fallback.
    internal static readonly TimeSpan Delay = TimeSpan.FromHours(3);

    // How far back a missed tick (downtime) is still made good — bounded, because a fallback matters only shortly
    // after it is due.
    internal static readonly TimeSpan CatchUp = TimeSpan.FromHours(24);

    internal const int BatchSize = 200;

    private readonly ICollaborationRecommendationRepository _recommendations;
    private readonly INotificationRepository _notifications;
    private readonly CollaborationRecommendationAddressingResolver _addressing;
    private readonly RequestNotificationHandler _requestNotification;
    private readonly ILogger<CollaborationRecommendationEmailFallbackSweeper> _logger;

    public CollaborationRecommendationEmailFallbackSweeper(
        ICollaborationRecommendationRepository recommendations,
        INotificationRepository notifications,
        CollaborationRecommendationAddressingResolver addressing,
        RequestNotificationHandler requestNotification,
        ILogger<CollaborationRecommendationEmailFallbackSweeper> logger)
    {
        _recommendations = recommendations;
        _notifications = notifications;
        _addressing = addressing;
        _requestNotification = requestNotification;
        _logger = logger;
    }

    // Returns the number of Emails requested this sweep (for logging only).
    public async Task<int> SweepAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var due = await _recommendations
            .GetOpenRecommendedBetweenAsync(now - CatchUp - Delay, now - Delay, BatchSize, cancellationToken)
            .ConfigureAwait(false);

        var sent = 0;
        foreach (var recommendation in due)
        {
            try
            {
                sent += await FallBackAsync(recommendation, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // One bad row must not starve the rest; the next tick retries it.
                _logger.LogError(ex, "Collaboration-recommendation email fallback failed for {RecommendationId}.", recommendation.Id.Value);
            }
        }

        return sent;
    }

    private async Task<int> FallBackAsync(CollaborationRecommendation recommendation, CancellationToken cancellationToken)
    {
        var addressing = await _addressing
            .ResolveAsync(recommendation.Direction, recommendation.StudioId, recommendation.PractitionerId, cancellationToken)
            .ConfigureAwait(false);

        var correlation = recommendation.Id.Value.ToString();
        var sent = 0;
        foreach (var recipientRef in addressing.RecipientRefs)
        {
            var inApp = (await _notifications.GetByRecipientRefsAsync([recipientRef], cancellationToken).ConfigureAwait(false))
                .FirstOrDefault(n => n.Channel == NotificationChannel.InApp
                    && n.TemplateKey == CollaborationRecommendedNotificationHandler.TemplateKey
                    && n.CorrelationKey == correlation);

            if (inApp is null || inApp.IsRead)
                continue;

            if (await _notifications.ExistsAnyStatusForCorrelationAsync(
                    inApp.TenantId, recipientRef, correlation, NotificationChannel.Email,
                    CollaborationRecommendedNotificationHandler.TemplateKey, cancellationToken).ConfigureAwait(false))
                continue;

            if (await RequestEmailAsync(inApp, cancellationToken).ConfigureAwait(false))
                sent++;
        }

        return sent;
    }

    private async Task<bool> RequestEmailAsync(NotificationRequest inApp, CancellationToken cancellationToken)
    {
        try
        {
            await _requestNotification.HandleAsync(
                new RequestNotificationCommand(
                    inApp.TenantId, NotificationChannel.Email, CollaborationRecommendedNotificationHandler.TemplateKey,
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
                "Domain refused the collaboration-recommendation email fallback for recommendation {RecommendationId}: {Code}. Not retried.",
                inApp.CorrelationKey, ex.Message);
            return false;
        }
    }
}
