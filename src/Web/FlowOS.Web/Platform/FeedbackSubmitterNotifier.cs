// SPDX-License-Identifier: Apache-2.0
using System.Collections.Immutable;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Feedback;
using FlowOS.Modules.Platform.Domain.Feedback;

namespace FlowOS.Web.Platform;

/// <summary>
/// #6977 — the SUBMITTER side of feedback notifications: tells an opted-in submitter, in-app, as their
/// feedback is addressed. The mirror of <see cref="PlatformAdminAlerter"/> (which tells platform admins),
/// but single-channel and single-recipient — the one person who wrote the feedback and opted in, never a
/// roster — so the fan-out, roster and email concerns PlatformAdminAlerter carries are absent here.
/// </summary>
/// <remarks>
/// One place so the four status handlers (received, in-progress, issue-created, reviewed) resolve the
/// recipient, decide the channel, the recipient ref and the duplicate/domain-error handling once rather than
/// four times. In-app only: an anonymous submitter has no actor and their email channel is a separate open
/// question (#6977 scope).
/// <para>
/// #6977 / DEC-160 — the reach-back actor is resolved HERE from the aggregate (never carried in the event),
/// so the id lives only in the column <see cref="FeedbackSubmission.MarkSubmitterNotified"/> clears and never
/// in a never-purged outbox payload. This makes the NON-terminal status notes best-effort by design: a note
/// fires only while the submission still holds an opt-in actor at drain time. In the normal lifecycle the
/// earlier notes drain and deliver well before Resolve. The one race is an earlier note failing transiently
/// (OutboxDrainer retries the whole row) while the terminal ResolvedWithoutIssue succeeds in the same batch
/// and clears the id — the retried earlier note then resolves no actor and self-suppresses. That is accepted:
/// the terminal "reviewed" note (the one that matters, and the one that CAUSES the clear) is never the lost
/// one, a dropped "in progress" for an item resolved moments later is moot, and the only alternative is
/// re-persisting a clearable id in the never-purged outbox — the exact DEC-160 defect this change removes.
/// </para>
/// </remarks>
internal sealed class FeedbackSubmitterNotifier(
    GetFeedbackSubmitterActorQueryHandler submitterActor,
    RequestNotificationHandler requestNotification,
    ILogger<FeedbackSubmitterNotifier> logger)
{
    /// <summary>
    /// Resolves the submission's opt-in reach-back actor and, when there is one, requests
    /// <paramref name="templateKey"/> in-app for them. Correlated on the submission id, so the in-app
    /// channel's status-ignoring duplicate guard collapses an at-least-once replay into one copy. Returns
    /// <c>true</c> when the notification is a real row the submitter has (a fresh send or a collision with an
    /// existing one), which is what a caller keys its post-send clear on; <c>false</c> when there is no actor
    /// to tell (anonymous, did-not-opt-in, or already notified-and-cleared) or a domain rejection dropped it.
    /// </summary>
    public async Task<bool> NotifyAsync(
        string templateKey, Guid submissionId, bool isRequeue, CancellationToken cancellationToken)
    {
        var actor = await submitterActor.HandleAsync(
            new GetFeedbackSubmitterActorQuery(new FeedbackSubmissionId(submissionId)),
            cancellationToken).ConfigureAwait(false);
        if (actor is not { } submittedBy)
            return false;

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
