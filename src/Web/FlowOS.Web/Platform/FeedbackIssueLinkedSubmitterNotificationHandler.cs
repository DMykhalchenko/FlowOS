// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Domain.Taxonomy;

namespace FlowOS.Web.Platform;

// #6977 — tells an opted-in submitter, in-app, that an issue was created for their feedback
// (FeedbackSubmission.LinkIssue with a non-null number). Re-linking raises the event again, but the
// notification is correlated on the submission id, so the in-app guard collapses the second to one copy.
// The notifier resolves the reach-back actor from the aggregate (DEC-160) and does nothing, silently, when
// there is none (AC3).
internal sealed class FeedbackIssueLinkedSubmitterNotificationHandler(FeedbackSubmitterNotifier notifier) : IOutboxEventHandler
{
    public string EventType => typeof(FlowOS.Modules.Platform.Domain.Feedback.FeedbackIssueLinked).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<Payload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.feedback_issue_linked_submitter_unreadable");

        await notifier.NotifyAsync(
            FeedbackNotificationTemplateKeys.IssueCreated,
            payload.SubmissionId.Value,
            message.WasRequeued,
            cancellationToken).ConfigureAwait(false);
    }

    private sealed record Payload(GuidValue SubmissionId);
    private sealed record GuidValue(Guid Value);
}
