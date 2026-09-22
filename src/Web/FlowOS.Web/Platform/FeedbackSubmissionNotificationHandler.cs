// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using System.Globalization;
using System.Text.Json;

namespace FlowOS.Web.Platform;

// #4171 — FeedbackSubmissionCaptured (the public /feedback form, #4153) had zero registered
// IOutboxEventHandler subscribers, the same gap ConversionLeadCaptured had until #3727 fixed it: every
// submission is a real row in platform.feedback_submissions, safely persisted, but nobody was ever told
// one arrived. This is that missing consumer, built on the same PlatformAdminAlerter fan-out rather than a
// second copy of the roster/channel/idempotency decisions #3922 already made once.
internal sealed class FeedbackSubmissionNotificationHandler(
    PlatformAdminAlerter alerter,
    ILogger<FeedbackSubmissionNotificationHandler> logger) : IOutboxEventHandler
{
    public string EventType => typeof(FlowOS.Modules.Platform.Domain.Feedback.FeedbackSubmissionCaptured).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<FeedbackSubmissionCapturedPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.feedback_submission_captured_unreadable");

        // FlowOS holds no feedback queue to send an administrator to (same gap the conversion lead had
        // before #3922), so the email is the only place they can read what was said and who, if anyone,
        // left a way to reply. Name and Email are optional on the form — a visitor can leave feedback
        // anonymously — so a missing one reads as "—" rather than silently degrading the whole body to
        // the parameter-free fallback (EmailTemplateResolver falls back only when a required key is
        // ABSENT, not when its value is a placeholder).
        var parameters = new Dictionary<string, string>
        {
            ["Name"] = payload.Name ?? "—",
            ["Email"] = payload.Email?.Value ?? "—",
            ["Message"] = payload.Message,
            // Culture-invariant on purpose: the template is localized at DELIVERY time, so a value
            // carrying the requesting culture's month names would be wrong for the reader.
            ["SubmittedAt"] = payload.SubmittedAtUtc.ToUniversalTime().ToString("u", CultureInfo.InvariantCulture),
        };

        var reached = await alerter.AlertAsync(
            FeedbackNotificationTemplateKeys.SubmissionCaptured,
            payload.SubmissionId.Value.ToString(),
            $"Feedback submission {payload.SubmissionId.Value}",
            parameters,
            cancellationToken,
            isRequeue: message.WasRequeued).ConfigureAwait(false);

        if (!reached)
        {
            // Logged again from here because the alerter's own line says nothing about the submission
            // being safe. It is: a row in platform.feedback_submissions, whether or not anyone was told.
            logger.LogWarning(
                "Feedback submission {SubmissionId} reached no administrator; the submission itself is still recorded.",
                payload.SubmissionId.Value);
        }
    }

    private sealed record FeedbackSubmissionCapturedPayload(
        GuidValue SubmissionId, string? Name, EmailValue? Email, string Message, DateTimeOffset SubmittedAtUtc);

    // Email.cs (the shared value object) serialises as { "Value": "…" }, same as GuidValue mirrors every
    // other outbox payload record's Guid-wrapping value objects.
    private sealed record EmailValue(string Value);
    private sealed record GuidValue(Guid Value);
}
