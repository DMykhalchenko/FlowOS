// SPDX-License-Identifier: Apache-2.0
using System.Collections.Immutable;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Web.Platform;

/// <summary>
/// #6977 — the SUBMITTER side of feedback notifications: tells an opted-in submitter, in-app, as their
/// feedback is addressed. The mirror of <see cref="PlatformAdminAlerter"/> (which tells platform admins),
/// but single-channel and single-recipient — the one person who wrote the feedback and opted in, never a
/// roster — so the fan-out, roster and email concerns PlatformAdminAlerter carries are absent here.
/// </summary>
/// <remarks>
/// One place so the four status handlers (received, in-progress, issue-created, reviewed) decide the channel,
/// the recipient ref and the duplicate/domain-error handling once rather than four times. In-app only: an
/// anonymous submitter has no actor and their email channel is a separate open question (#6977 scope), so a
/// handler only reaches this far once it already holds a <see cref="PlatformActorId"/>.
/// </remarks>
internal sealed class FeedbackSubmitterNotifier(
    RequestNotificationHandler requestNotification,
    ILogger<FeedbackSubmitterNotifier> logger)
{
    /// <summary>
    /// Requests <paramref name="templateKey"/> in-app for the opted-in submitter. Correlated on the
    /// submission id, so the in-app channel's status-ignoring duplicate guard collapses an at-least-once
    /// replay into one copy. Returns <c>true</c> when the notification is a real row the submitter has (a
    /// fresh send or a collision with an existing one), which is what a caller keys its post-send clear on.
    /// </summary>
    public async Task<bool> NotifyAsync(
        string templateKey, PlatformActorId submittedBy, Guid submissionId, bool isRequeue, CancellationToken cancellationToken)
    {
        try
        {
            await requestNotification.HandleAsync(
                new RequestNotificationCommand(
                    TenantId.Platform,
                    NotificationChannel.InApp,
                    templateKey,
                    RecipientRef.ForActor(submittedBy.Value).ToString(),
                    submissionId.ToString(),
                    ImmutableDictionary<string, string>.Empty,
                    IsRequeue: isRequeue),
                cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (InvalidOperationException ex) when (ex.Message == DomainErrorCodes.Notification.DuplicateRequest)
        {
            // At-least-once delivery means this runs again for one submission. The in-app uniqueness guard
            // ignores status, so the collision is a notification the submitter already has — counted as
            // reached, exactly as PlatformAdminAlerter counts it, so the terminal handler's clear still fires.
            return true;
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            // A domain rejection is permanent for this (submission, template); bubbling it would jam the
            // outbox row's retries forever. Swallowed and logged — silence is what makes a dropped
            // notification invisible. Not reached, so a terminal handler does NOT clear: the id stays until a
            // later attempt or #6976 can act on it.
            logger.LogWarning(
                "Submitter notification {TemplateKey} refused for feedback {SubmissionId}: {Code}. Not retried.",
                templateKey, submissionId, ex.Message);
            return false;
        }
    }
}
