using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Application;
using FlowOS.Web.Account;
using FlowOS.Web.Localization;
using Microsoft.Extensions.Localization;
using System.Text.Json;

namespace FlowOS.Web.Platform;

// #3727 — ConversionLeadCaptured (the /bring-flowos locale-density conversion form, #2635) had zero
// registered IOutboxEventHandler subscribers: a visitor's name/email/city/discipline was collected and
// read by nobody — no screen, no export, no notification, despite the form's own copy promising
// "ми напишемо, щойно поруч набереться щільність практиків". This is that missing consumer.
//
// Reuses Platform:Admins (PlatformAdminSeeder's own configuration key) as the recipient list rather than
// inventing a second "who should hear about this" setting — the platform administrators are exactly the
// audience able to act on a new lead, and a studio-sales/CRM surface is explicitly out of scope for this
// form (ConversionLead.cs: "NOT a studio sales lead"). Best-effort: a send failure (or an empty/unset
// admin list) must not fail the outbox drain — every other lead in the batch still needs handling, and
// the lead itself is never lost either way, since it stays a real row in ConversionLeads regardless of
// whether this notification reaches anyone.
internal sealed class ConversionLeadNotificationHandler(
    IEmailSender sender,
    IConfiguration configuration,
    IStringLocalizer<PublicResource> localizer,
    ILogger<ConversionLeadNotificationHandler> logger) : IOutboxEventHandler
{
    public string EventType => "FlowOS.Modules.Platform.Domain.Conversion.ConversionLeadCaptured";

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<ConversionLeadCapturedPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.conversion_lead_captured_unreadable");

        if (!sender.IsConfigured)
        {
            logger.LogWarning(
                "Conversion lead {LeadId} ({City}) captured but no SMTP host is configured — nobody was notified.",
                payload.LeadId.Value, payload.City);
            return;
        }

        var admins = configuration.GetSection(PlatformAdminSeeder.ConfigurationKey).Get<string[]>() ?? [];
        var recipients = admins.Where(e => !string.IsNullOrWhiteSpace(e)).Select(e => e.Trim()).ToList();
        if (recipients.Count == 0)
        {
            logger.LogWarning(
                "Conversion lead {LeadId} ({City}) captured but {Key} is empty — nobody was notified.",
                payload.LeadId.Value, payload.City, PlatformAdminSeeder.ConfigurationKey);
            return;
        }

        var subject = localizer["Email.ConversionLead.Subject", payload.City];
        var body = localizer["Email.ConversionLead.Body",
            payload.Name, payload.Email.Value, payload.City, payload.Discipline ?? "—", payload.SubmittedAtUtc];

        foreach (var recipient in recipients)
        {
            try
            {
                var sent = await sender.SendAsync(new EmailMessage(recipient, subject, body), cancellationToken).ConfigureAwait(false);
                if (!sent)
                    logger.LogWarning("Conversion lead {LeadId} notification to {Recipient} was not sent (transient failure).", payload.LeadId.Value, recipient);
            }
            catch (InvalidOperationException ex)
            {
                // A misconfigured Platform:Admins entry (not an email FlowOS can send to) must not stop
                // the remaining admins from being told, or drop the whole outbox batch this row is in.
                logger.LogWarning(ex, "Conversion lead {LeadId} notification to {Recipient} was refused permanently.", payload.LeadId.Value, recipient);
            }
        }
    }

    private sealed record ConversionLeadCapturedPayload(
        GuidValue LeadId, string Name, EmailValue Email, string City, string? Discipline, DateTimeOffset SubmittedAtUtc);

    // Email.cs (the shared value object) serialises as { "Value": "…" }, same as GuidValue mirrors every
    // other outbox payload record's Guid-wrapping value objects.
    private sealed record EmailValue(string Value);
    private sealed record GuidValue(Guid Value);
}
