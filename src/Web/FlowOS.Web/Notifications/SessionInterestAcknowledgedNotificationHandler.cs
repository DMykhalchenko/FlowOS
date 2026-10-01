// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Web.Feed;
using FlowOS.Web.Localization;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Notifications;

/// <summary>
/// TRC-INTEREST-001 (#6796) — tells a student that the practitioner accepted their session proposal.
/// <c>SessionInterestAcknowledged</c> had <b>zero</b> consumers: the practitioner's answer was stored and
/// nothing told the person it was addressed to, so a student learned of it only by opening their own
/// «Інтерес» list and noticing a status had changed.
/// </summary>
/// <remarks>
/// <para><b>An <see cref="IOutboxEventHandler"/>, never a post-commit dispatch</b> — the notification exists
/// iff the acknowledgement's own commit did.</para>
///
/// <para><b>InApp only, and no Email fallback.</b> The request is no longer waiting on anyone, so there is no
/// open question for a delayed letter to chase (the practitioner-side fallback exists because an unread
/// request is still <c>Open</c>). The Email template is registered so the type resolves on every channel the
/// pipeline can reach, but nothing here requests it.</para>
///
/// <para><b>Filed under <see cref="TenantId.Platform"/></b>, addressed by the <c>actor:</c> ref — the request
/// is platform-owned (<c>IPlatformOwned</c>), the same filing <see cref="SessionInterestRequestedNotificationHandler"/>
/// uses for the practitioner's half.</para>
///
/// <para><b>Idempotent by the database.</b> The correlation key is the request's own id; a redelivered
/// outbox message collides with the row the first attempt wrote and is refused there. A request is
/// acknowledged at most once (the transition is legal only from <c>Open</c>), so the id is a sound key.</para>
/// </remarks>
public sealed class SessionInterestAcknowledgedNotificationHandler : IOutboxEventHandler
{
    public const string TemplateKey = "interest.acknowledged";

    private readonly IPractitionerProfileRepository _practitioners;
    private readonly RequestNotificationHandler _requestNotification;
    private readonly ILogger<SessionInterestAcknowledgedNotificationHandler> _logger;

    public SessionInterestAcknowledgedNotificationHandler(
        IPractitionerProfileRepository practitioners,
        RequestNotificationHandler requestNotification,
        ILogger<SessionInterestAcknowledgedNotificationHandler> logger)
    {
        _practitioners = practitioners;
        _requestNotification = requestNotification;
        _logger = logger;
    }

    public string EventType => typeof(FlowOS.Modules.Relationships.Domain.Events.SessionInterestAcknowledged).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<SessionInterestAcknowledgedPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.session_interest_acknowledged_unreadable");

        var practitioner = await _practitioners
            .FindByActorAsync(new PlatformActorId(payload.PractitionerId.Value), cancellationToken).ConfigureAwait(false);

        try
        {
            await _requestNotification.HandleAsync(
                new RequestNotificationCommand(
                    TenantId.Platform,
                    NotificationChannel.InApp,
                    TemplateKey,
                    RecipientRef.ForActor(payload.StudentId.Value).ToString(),
                    payload.RequestId.Value.ToString(),
                    BuildParameters(practitioner?.DisplayName),
                    IsRequeue: message.WasRequeued),
                cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException ex) when (ex.Message == DomainErrorCodes.Notification.DuplicateRequest)
        {
            // At-least-once delivery replaying an event already handled. The student has the message;
            // letting this bubble would make the drain retry forever.
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            // A domain refusal is PERMANENT for this event and will say no again. Swallowed and LOGGED —
            // silence is what made this class of gap invisible (#2648). A non-domain fault still bubbles:
            // that one is a bug a retry can genuinely fix.
            _logger.LogWarning(
                "Domain refused the {TemplateKey} notification for outbox message {OutboxId}: {Code}. "
                + "Not retried — a rejection does not become acceptance.",
                TemplateKey, message.Id, ex.Message);
        }
    }

    // Name is absent rather than blank when the practitioner no longer resolves to a profile; the label and the
    // email both degrade to their static text in that case, never to a half-filled string.
    private static IReadOnlyDictionary<string, string> BuildParameters(string? practitionerName)
    {
        var parameters = new Dictionary<string, string>
        {
            // Where the student sees the answer: their own requests, the «Інтерес» view of «Підписки» (#6237).
            [NotificationParameterKeys.TargetRoute] =
                $"/me/feed?group={FeedGroupPolicy.FavoritesId}&view={FeedGroupPolicy.ViewInterest}",
        };

        if (!string.IsNullOrWhiteSpace(practitionerName))
            parameters["Name"] = practitionerName;

        return parameters;
    }

    // The event's own shape, as JSON. Value objects serialise as { "Value": "<guid>" }.
    private sealed record SessionInterestAcknowledgedPayload(
        GuidValue RequestId,
        GuidValue StudentId,
        GuidValue PractitionerId,
        DateTimeOffset OccurredAtUtc);

    private sealed record GuidValue(Guid Value);
}
