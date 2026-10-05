// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Platform.Application.Feedback;
using FlowOS.Modules.Platform.Domain.Feedback;

namespace FlowOS.Web.Platform;

// #6977 — the TERMINAL submitter note: a message resolved with no linked issue (answered / no change /
// declined) is the end of the line today, so the opted-in submitter hears "your feedback has been reviewed"
// and then — only once the notification is accepted — SubmittedBy is cleared (MarkSubmitterNotified, DEC-160).
// The clear is the delivery-confirmed half of AC4: it runs after NotifyAsync reports reached, through the
// aggregate's own domain method (via the application command), never a field-poke. A message WITH a linked
// issue raises no event here — it keeps SubmittedBy for #6976's derived "released" notification to clear.
internal sealed class FeedbackResolvedSubmitterNotificationHandler(
    FeedbackSubmitterNotifier notifier,
    MarkFeedbackSubmitterNotifiedHandler markNotified) : IOutboxEventHandler
{
    public string EventType => typeof(FeedbackSubmissionResolvedWithoutIssue).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<Payload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.feedback_resolved_submitter_unreadable");

        // The notifier resolves the opt-in reach-back actor from the aggregate (DEC-160 — not off the event);
        // reached is false when there is no actor to tell (anonymous / did-not-opt-in / already cleared) or a
        // domain rejection dropped it.
        var reached = await notifier.NotifyAsync(
            FeedbackNotificationTemplateKeys.Reviewed,
            payload.SubmissionId.Value,
            message.WasRequeued,
            cancellationToken).ConfigureAwait(false);

        // Clear only once the submitter has actually been told. A domain rejection left reached false; the id
        // then survives for a later attempt rather than being dropped silently with nobody notified.
        if (reached)
        {
            await markNotified.HandleAsync(
                new MarkFeedbackSubmitterNotifiedCommand(new FeedbackSubmissionId(payload.SubmissionId.Value)),
                cancellationToken).ConfigureAwait(false);
        }
    }

    private sealed record Payload(GuidValue SubmissionId);
    private sealed record GuidValue(Guid Value);
}
