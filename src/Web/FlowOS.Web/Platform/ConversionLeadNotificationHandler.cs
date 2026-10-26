// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using System.Globalization;
using System.Text.Json;

namespace FlowOS.Web.Platform;

// #3727 — ConversionLeadCaptured (the /bring-flowos locale-density conversion form, #2635) had zero
// registered IOutboxEventHandler subscribers: a visitor's name/email/city/discipline was collected and
// read by nobody — no screen, no export, no notification, despite the form's own copy promising
// "ми напишемо, щойно поруч набереться щільність практиків". This is that missing consumer.
//
// #3922 — the roster is ROLE MEMBERSHIP (PlatformAdminAlerter → IPlatformAdminResolver), not the
// `Platform:Admins` configuration key this read until now. That key is PlatformAdminSeeder's input and the
// seeder grants only, never revokes, so it records who was ONCE granted the role: a revoked administrator
// kept being emailed leads they can no longer act on, and one granted directly was never told at all. The
// same defect #3915 fixed one audience over.
//
// The fan-out goes through the notification pipeline rather than IEmailSender directly, for the reason the
// resolver forces: it addresses ACTORS, not addresses, and the pipeline is what turns an actor into
// whatever address their account currently holds (EmailNotificationDispatchWorker).
//
// DELIBERATELY ALERTED ONCE, with no sweep behind it (ruling for #3922 DoD, owner 2026-08-14). The #3915
// sweep works because a privacy request has a terminal state and a queue where an operator resolves it; a
// lead has neither — no status, no admin screen, nothing that could ever mark one answered — so a sweep
// would page the same people about the same lead on every tick forever. The lead is never lost either way:
// it is a real row in ConversionLeads regardless of whether this notification reaches anyone. Re-surfacing
// waits on a leads queue that can say "answered".
internal sealed class ConversionLeadNotificationHandler(
    PlatformAdminAlerter alerter,
    ILogger<ConversionLeadNotificationHandler> logger) : IOutboxEventHandler
{
    public string EventType => typeof(FlowOS.Modules.Platform.Domain.Conversion.ConversionLeadCaptured).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<ConversionLeadCapturedPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.conversion_lead_captured_unreadable");

        // The lead's own details, because there is no leads screen to send an administrator to — the email
        // is the only place they can read who wrote, how to answer, and how long ago it arrived.
        //
        // PRIVACY, said out loud because it is a real cost and not a tidy one: these parameters are
        // persisted on the notification row. They no longer reach the outbox event log too (#4077 —
        // NotificationRequested carries no Parameters at all), so the row is the only copy. It has no
        // erasure path today beyond NotificationParameterKeys.RecipientAddress, which does not apply here
        // (a lead has no delivery address captured) — a lead erasure feature is tracked separately.
        var parameters = new Dictionary<string, string>
        {
            ["Name"] = payload.Name,
            ["Email"] = payload.Email?.Value ?? "—",
            ["City"] = payload.City,
            ["Discipline"] = payload.Discipline ?? "—",
            // Formatted at request time and culture-invariant on purpose: the template is localized at
            // DELIVERY time, so a value carrying the requesting culture's month names would be wrong for
            // the reader. Without it, an alert deferred by quiet hours or an SMTP outage gives no way to
            // tell a fresh lead from a week-old one.
            ["SubmittedAt"] = payload.SubmittedAtUtc.ToUniversalTime().ToString("u", CultureInfo.InvariantCulture),
        };

        var reached = await alerter.AlertAsync(
            ConversionNotificationTemplateKeys.LeadCaptured,
            payload.LeadId.Value.ToString(),
            $"Conversion lead {payload.LeadId.Value} ({payload.City})",
            parameters,
            cancellationToken,
            isRequeue: message.WasRequeued).ConfigureAwait(false);

        if (!reached)
        {
            // Logged again from here because the alerter's own line says nothing about the lead being safe.
            // It is: a row in ConversionLeads, whether or not anyone was told about it.
            logger.LogWarning(
                "Conversion lead {LeadId} ({City}) reached no administrator; the lead itself is still recorded.",
                payload.LeadId.Value, payload.City);
        }
    }

    private sealed record ConversionLeadCapturedPayload(
        GuidValue LeadId, string Name, EmailValue? Email, string City, string? Discipline, DateTimeOffset SubmittedAtUtc);

    // Email.cs (the shared value object) serialises as { "Value": "…" }, same as GuidValue mirrors every
    // other outbox payload record's Guid-wrapping value objects.
    private sealed record EmailValue(string Value);
    private sealed record GuidValue(Guid Value);
}
