// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Domain.Taxonomy;

namespace FlowOS.Web.Platform;

// #6977 — tells an opted-in submitter, in-app, that their feedback was taken into work
// (FeedbackSubmission.Start). Does nothing, silently, when SubmittedBy is absent (AC3).
internal sealed class FeedbackStartedSubmitterNotificationHandler(FeedbackSubmitterNotifier notifier) : IOutboxEventHandler
{
    public string EventType => typeof(FlowOS.Modules.Platform.Domain.Feedback.FeedbackSubmissionStarted).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<Payload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.feedback_started_submitter_unreadable");

        if (payload.SubmittedBy is not { } actor)
            return;

        await notifier.NotifyAsync(
            FeedbackNotificationTemplateKeys.InProgress,
            new PlatformActorId(actor.Value),
            payload.SubmissionId.Value,
            message.WasRequeued,
            cancellationToken).ConfigureAwait(false);
    }

    private sealed record Payload(GuidValue SubmissionId, GuidValue? SubmittedBy);
    private sealed record GuidValue(Guid Value);
}
