// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Domain.Taxonomy;

namespace FlowOS.Web.Platform;

// #6977 — tells an opted-in submitter, in-app, that their feedback was received. The submitter-facing twin of
// FeedbackSubmissionNotificationHandler (which tells platform admins): both subscribe to
// FeedbackSubmissionCaptured, and the drainer dispatches a committed event to every subscriber for its type,
// each in its own try/catch, so the two coexist. Does nothing — silently — for a submission with no
// SubmittedBy (anonymous, or authenticated-but-did-not-opt-in), which is most of them: AC3's "no contact →
// no notification and no error".
internal sealed class FeedbackReceivedSubmitterNotificationHandler(FeedbackSubmitterNotifier notifier) : IOutboxEventHandler
{
    public string EventType => typeof(FlowOS.Modules.Platform.Domain.Feedback.FeedbackSubmissionCaptured).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<Payload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.feedback_received_submitter_unreadable");

        if (payload.SubmittedBy is not { } actor)
            return;

        await notifier.NotifyAsync(
            FeedbackNotificationTemplateKeys.Received,
            new PlatformActorId(actor.Value),
            payload.SubmissionId.Value,
            message.WasRequeued,
            cancellationToken).ConfigureAwait(false);
    }

    private sealed record Payload(GuidValue SubmissionId, GuidValue? SubmittedBy);
    private sealed record GuidValue(Guid Value);
}
