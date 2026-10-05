// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Platform.Application.Feedback;
using FlowOS.Modules.Platform.Domain.Releases;

namespace FlowOS.Web.Platform;

// #6977 released leg — the terminal submitter note for a LINKED-ISSUE submission, the one Resolve deliberately
// left silent (FeedbackSubmission keeps SubmittedBy when it has a linked issue). When a release window is
// published, ReleaseNotePublished (#6976, landed via #7002) carries the window's FlowOS issue numbers; this
// matches them against FeedbackSubmission.LinkedIssueNumber and tells each opted-in submitter, in-app, that the
// change they reported has shipped — then clears SubmittedBy through the same delivery-confirmed
// MarkSubmitterNotified path as FeedbackResolvedSubmitterNotificationHandler.
//
// Opt-in gating stays single-sourced in the notifier (DEC-160): the query matches by issue number, the notifier
// resolves the reach-back actor from the aggregate and self-suppresses when there is none, so a non-opted-in
// submission whose issue shipped is a silent no-op whose (already-null) id needs no clear. At-least-once
// redelivery is handled the same way the other submitter handlers handle it — the in-app uniqueness guard
// collapses a re-sent note, and a submission already notified-and-cleared resolves no actor on the replay.
//
// Gated behind the SAME default-off flag as the role-scoped release note (ReleaseFlags.ReleaseNotifications):
// both are release-triggered notifications reaching real users off one ReleaseNotePublished event and share one
// readiness condition (the end-to-end weekly window verified on staging), so they go live together on a single
// owner flip. Like ReleaseNotePublishedNotificationHandler, the flag gates the HANDLER, not the publication —
// the window is still recorded; a release published while dark is never retro-announced when it flips on.
internal sealed class FeedbackReleasedSubmitterNotificationHandler(
    IReleaseFlagGate flags,
    GetOptedInSubmittersForReleasedIssuesQueryHandler submitters,
    FeedbackSubmitterNotifier notifier,
    MarkFeedbackSubmitterNotifiedHandler markNotified) : IOutboxEventHandler
{
    public string EventType => typeof(ReleaseNotePublished).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        if (!flags.IsEnabled(ReleaseFlags.ReleaseNotifications))
            return;

        var payload = JsonSerializer.Deserialize<Payload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.release_note_published_unreadable");

        // A window with no issue numbers tells no submitter. The pattern is null-tolerant on purpose: a payload
        // that ever deserializes IssueNumbers as null (a shape change, a hand-written row) must short-circuit
        // here, not throw an NRE on .Count — an undifferentiated exception would jam this outbox row's retries
        // forever, unlike the notifier's swallowed domain-error path.
        if (payload.IssueNumbers is not { Count: > 0 })
            return;

        var submissions = await submitters.HandleAsync(
            new GetOptedInSubmittersForReleasedIssuesQuery(payload.IssueNumbers),
            cancellationToken).ConfigureAwait(false);

        foreach (var submissionId in submissions)
        {
            var reached = await notifier.NotifyAsync(
                FeedbackNotificationTemplateKeys.Released,
                submissionId.Value,
                message.WasRequeued,
                cancellationToken).ConfigureAwait(false);

            // Clear only once the submitter has actually been told, exactly as the resolved-without-issue note
            // does — a domain rejection leaves reached false and the id survives for a later attempt.
            if (reached)
            {
                await markNotified.HandleAsync(
                    new MarkFeedbackSubmitterNotifiedCommand(submissionId),
                    cancellationToken).ConfigureAwait(false);
            }
        }
    }

    // Only IssueNumbers is read; the serializer (default options, DomainEventOutboxInterceptor) ignores the
    // event's other members. A List so System.Text.Json materializes it without an interface-to-concrete step.
    private sealed record Payload(List<int> IssueNumbers);
}
