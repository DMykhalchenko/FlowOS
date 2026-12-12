// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.Events;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Web.Legal;

/// <summary>
/// DEC-324 (D38-L2, D42-C2) / DEC-339 item 3 (#7628) — a legal document's newer version is announced ahead of its date, and the people who agreed to the one in
/// force are told by e-mail and in the app. The consumer of <see cref="LegalDocumentPublished"/>: a version published at once (its date is not after the moment of
/// publishing) announces nothing. Web layer like every outbox consumer here: ContentHub must not reference Notifications.
/// </summary>
/// <remarks>
/// The text carries the number and the day, never the document's name: a parameter is stored at request time and the text is localized at delivery.
/// The day is a Kyiv day, as on the page (<c>LegalDocumentPage</c>). Dedupe on the document id, so a replay of the event is one letter per person.
/// </remarks>
internal sealed class LegalVersionAnnouncedNotificationHandler : IOutboxEventHandler
{
    private static readonly NotificationChannel[] Channels = [NotificationChannel.Email, NotificationChannel.InApp];

    private static readonly TimeZoneInfo LegalZone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Kyiv");

    private readonly ILegalVersionAnnouncedRecipientResolver _recipients;
    private readonly RequestNotificationHandler _requestNotification;
    private readonly ILogger<LegalVersionAnnouncedNotificationHandler> _logger;

    internal LegalVersionAnnouncedNotificationHandler(
        ILegalVersionAnnouncedRecipientResolver recipients,
        RequestNotificationHandler requestNotification,
        ILogger<LegalVersionAnnouncedNotificationHandler> logger)
    {
        _recipients = recipients;
        _requestNotification = requestNotification;
        _logger = logger;
    }

    public string EventType => typeof(LegalDocumentPublished).FullName!;

    // The page of each kind; the version number opens the announced one (`?version=N`, #7558).
    private static string? RouteOf(LegalDocumentKind? kind) => kind switch
    {
        LegalDocumentKind.TermsOfService => "/terms",
        LegalDocumentKind.PrivacyPolicy => "/privacy",
        LegalDocumentKind.PublicOffer => "/offer",
        LegalDocumentKind.RefundPolicy => "/refund-policy",
        _ => null,
    };

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<PublishedPayload>(message.Payload);
        if (payload?.DocumentId is null || payload.Version is null || payload.EffectiveFrom is null || payload.OccurredAt is null)
            throw new InvalidOperationException("outbox.legal_version_announced_unreadable");

        if (payload.EffectiveFrom.Value <= payload.OccurredAt.Value)
            return;

        var route = RouteOf(payload.Kind);
        if (route is null)
        {
            _logger.LogWarning("Legal document {DocumentId} has a kind with no public page; nobody is told of its announcement.", payload.DocumentId.Value);
            return;
        }

        var version = payload.Version.Value.ToString(CultureInfo.InvariantCulture);
        var day = TimeZoneInfo.ConvertTime(payload.EffectiveFrom.Value, LegalZone).ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);
        var parameters = new Dictionary<string, string>
        {
            [LegalNotificationTemplateKeys.VersionParameter] = version,
            [LegalNotificationTemplateKeys.EffectiveFromParameter] = day,
            [NotificationParameterKeys.TargetRoute] = $"{route}?version={version}",
        };
        var correlationKey = payload.DocumentId.Value.ToString();

        var recipients = await _recipients.ResolveAsync(payload.OccurredAt.Value, cancellationToken).ConfigureAwait(false);
        foreach (var person in recipients)
        {
            var recipient = RecipientRef.ForActor(person.Value).ToString();
            foreach (var channel in Channels)
            {
                try
                {
                    await _requestNotification.HandleAsync(
                        new RequestNotificationCommand(
                            TenantId.Platform, channel, LegalNotificationTemplateKeys.VersionAnnounced, recipient, correlationKey, parameters,
                            IsRequeue: message.WasRequeued),
                        cancellationToken).ConfigureAwait(false);
                }
                catch (InvalidOperationException ex) when (ex.Message == DomainErrorCodes.Notification.DuplicateRequest)
                {
                    // At-least-once delivery: a replay collides with the row the first attempt wrote.
                }
                catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
                {
                    // One person's refusal (the channel is muted, a rule says no) does not deny the next their letter — and is logged, not silent (#2648).
                    _logger.LogWarning(
                        "Domain refused the legal version notice on channel {Channel} for document {DocumentId}: {Code}. Not retried.",
                        channel, payload.DocumentId.Value, ex.Message);
                }
            }
        }
    }

    // Ids and the version are value objects serialised as {"Value": …}; the kind as its number.
    private sealed record PublishedPayload(
        GuidValue? DocumentId, LegalDocumentKind? Kind, IntValue? Version, DateTimeOffset? EffectiveFrom, DateTimeOffset? OccurredAt);

    private sealed record GuidValue(Guid Value);

    private sealed record IntValue(int Value);
}
