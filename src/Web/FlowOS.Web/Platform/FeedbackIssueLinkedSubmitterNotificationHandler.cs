// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Domain.Taxonomy;

namespace FlowOS.Web.Platform;

// #6977 — tells an opted-in submitter, in-app, that an issue was created for their feedback
// (FeedbackSubmission.LinkIssue with a non-null number). Re-linking raises the event again, but the
// notification is correlated on the submission id, so the in-app guard collapses the second to one copy.
// Does nothing, silently, when SubmittedBy is absent (AC3).
internal sealed class FeedbackIssueLinkedSubmitterNotificationHandler(FeedbackSubmitterNotifier notifier) : IOutboxEventHandler
{
    public string EventType => typeof(FlowOS.Modules.Platform.Domain.Feedback.FeedbackIssueLinked).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<Payload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.feedback_issue_linked_submitter_unreadable");

        if (payload.SubmittedBy is not { } actor)
            return;

        await notifier.NotifyAsync(
            FeedbackNotificationTemplateKeys.IssueCreated,
            new PlatformActorId(actor.Value),
            payload.SubmissionId.Value,
            message.WasRequeued,
            cancellationToken).ConfigureAwait(false);
    }

    private sealed record Payload(GuidValue SubmissionId, GuidValue? SubmittedBy);
    private sealed record GuidValue(Guid Value);
}
