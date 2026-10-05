// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using System.Text.Json;

namespace FlowOS.Web.Platform;

// #6995 / DEC-161 (option d) — the TEAM-chat signal for "feedback captured". The app posts nothing to
// Slack or the daemon itself (no client, no webhook; `domain-event-outbox.md` § "The application itself
// does not post to the team chat": routing is an alert rule on the observability side). Instead it emits
// one structured Information line here, on the
// committed FeedbackSubmissionCaptured event (the outbox-handler seam — post-commit, so it fires only for
// durably-persisted feedback, never for a submission still inside an uncommitted transaction), and a
// Grafana/Loki alert rule (flowos-ops#2255) matches the stable token and routes it to #ops-attention.
//
// Deliberately SEPARATE from FeedbackSubmissionNotificationHandler: that handler's job is the admin
// Email/InApp fan-out and it LogWarnings only when no admin was reached; the capture signal must fire
// regardless of whether anyone was alerted. The drainer runs every handler registered for an event type
// independently (OutboxDrainer groups subscribers per EventType), so the two coexist without ordering.
//
// Idempotent by the IOutboxEventHandler contract: at-least-once redelivery re-emits the line, which is
// harmless for a best-effort observability signal (a duplicate attention ping, not a double side effect).
//
// Privacy (DEC-161): carries ONLY the submission id and the submit timestamp — never Name, Email, or
// Message. A triage signal needs to know a submission arrived and which row it is, not what it said.
internal sealed class FeedbackCapturedObservabilityLogHandler(
    ILogger<FeedbackCapturedObservabilityLogHandler> logger) : IOutboxEventHandler
{
    // The stable, Loki-queryable discriminator the flowos-ops#2255 alert rule matches on. It is a CONTRACT
    // with that rule, not a cosmetic label: renaming it silently breaks the chat signal (nothing in this
    // repo fails), so it is a named constant and must change only in lockstep with the alert rule.
    internal const string CapturedEventToken = "feedback.submission.captured";

    public string EventType => typeof(FlowOS.Modules.Platform.Domain.Feedback.FeedbackSubmissionCaptured).FullName!;

    public Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<CapturedPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.feedback_submission_captured_unreadable");

        // {Event} renders the stable token into the message body (for a LogQL line match) and also lands
        // as a structured attribute (for a label/field match) — either side of the rule works.
        logger.LogInformation(
            "Feedback submission durably captured {Event} {SubmissionId} submitted {SubmittedAtUtc:o}",
            CapturedEventToken,
            payload.SubmissionId.Value,
            payload.SubmittedAtUtc.ToUniversalTime());

        return Task.CompletedTask;
    }

    // Only the two non-PII fields are read; JSON deserialization ignores the Name/Email/Message the event
    // also carries, so no submitter content is ever materialised in this handler.
    private sealed record CapturedPayload(GuidValue SubmissionId, DateTimeOffset SubmittedAtUtc);

    // GuidValue mirrors the Guid-wrapping value object every outbox payload serialises as { "Value": … }.
    private sealed record GuidValue(Guid Value);
}
