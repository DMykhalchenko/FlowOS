using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Web.Platform;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Privacy;

/// <summary>
/// #3883 — a GDPR request arrived, and the platform administrators are told it did. Shared by the two
/// events that mean "someone is now owed something" (<c>DataExportRequested</c>,
/// <c>AccountDeletionRequested</c>); the subclasses supply only the event type and the template key.
/// </summary>
/// <remarks>
/// <para>Until this handler, the deadline was enforced by the habit of opening /platform/privacy-requests.
/// GDPR Art. 12(3) gives one month from the request, and a queue nobody is alerted to is a weaker net than
/// one that pages someone.</para>
///
/// <para><b>The tenant is <see cref="TenantId.Platform"/>, and that is not a sentinel invented here.</b>
/// It already exists for exactly this case (TenantId.cs, #2876: "platform-to-person records that are
/// retrieved by recipient, not tenant") and FirstRunNudgeService already files under it. A privacy request
/// is <c>IPlatformOwned</c>, so its outbox row carries no tenant at all and the handler must supply one.
/// Nothing tenant-shaped is then read under a false name: the recipient is an ACTOR, so the preference
/// lookup is the platform-scoped one; the tenant-default fallback finds no row and yields "no default",
/// identical to an unconfigured studio; and the idempotency key is completed by the correlation key,
/// template and channel, which identify this notification without a tenant.</para>
///
/// <para>Web layer, like every outbox consumer here: Platform must not reference Notifications (#1904).</para>
/// </remarks>
public abstract class PrivacyRequestArrivedNotificationHandler : IOutboxEventHandler
{
    // Email reaches an administrator who is not looking at FlowOS — the whole point of alerting on a
    // deadline. In-app puts it next to the queue that acts on it, and is the channel whose duplicate guard
    // ignores status (ux_notification_requests_inapp_correlation, #3679), so a replay can never show a
    // second copy however late it arrives.
    private static readonly NotificationChannel[] Channels = [NotificationChannel.Email, NotificationChannel.InApp];

    private readonly RequestNotificationHandler _requestNotification;
    private readonly IPlatformAdminResolver _admins;
    private readonly ILogger _logger;

    protected PrivacyRequestArrivedNotificationHandler(
        RequestNotificationHandler requestNotification,
        IPlatformAdminResolver admins,
        ILogger logger)
    {
        _requestNotification = requestNotification;
        _admins = admins;
        _logger = logger;
    }

    public abstract string EventType { get; }

    /// <summary>The obligation this event opened, as its own notification type.</summary>
    protected abstract string TemplateKey { get; }

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<PrivacyRequestedPayload>(message.Payload);

        // Every member, not just the null literal — `Deserialize` returns null only for a JSON `null`, so
        // a payload missing a field would pass a bare `?? throw` and die further down on a
        // NullReferenceException that names neither the field nor the event.
        if (payload?.ActorId is null || payload.RequestId is null)
            throw new InvalidOperationException("outbox.privacy_request_unreadable");

        var admins = await _admins.ResolveAdminActorsAsync(cancellationToken).ConfigureAwait(false);
        if (admins.Count == 0)
        {
            // Not an error to retry: no amount of redelivery grants somebody the role. Said out loud
            // because a legal obligation that reached nobody is precisely the state this handler exists to
            // make impossible to have silently — the request itself is safe, it is a real row in the queue.
            _logger.LogWarning(
                "Privacy request {RequestId} arrived but no account holds a platform admin role — nobody was notified.",
                payload.RequestId.Value);
            return;
        }

        var correlationKey = payload.RequestId.Value.ToString();

        foreach (var admin in admins)
        {
            var recipient = RecipientRef.ForActor(admin.Value).ToString();

            foreach (var channel in Channels)
            {
                try
                {
                    await _requestNotification.HandleAsync(
                        new RequestNotificationCommand(
                            TenantId.Platform, channel, TemplateKey, recipient, correlationKey),
                        cancellationToken).ConfigureAwait(false);
                }
                catch (InvalidOperationException ex) when (ex.Message == DomainErrorCodes.Notification.DuplicateRequest)
                {
                    // Delivery is at-least-once, so this handler will sometimes see the same event twice.
                    // Idempotency is not re-implemented here: RequestNotificationHandler keys on
                    // (tenant, recipient, correlation, channel, template) behind a unique index and the
                    // correlation key is the privacy request's own id, so a replay collides in the database
                    // rather than in a check that races. Saying nothing is the correct outcome.
                }
                catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
                {
                    // A domain rejection is permanent for this (event, recipient, channel) and will say no
                    // again; bubbling it would jam this outbox row's retries forever. Swallowed per channel
                    // so one administrator's unreachable channel leaves the others untouched — and logged,
                    // because silence is what made this whole class of gap invisible.
                    _logger.LogWarning(
                        "Domain refused the {TemplateKey} notification on channel {Channel} for outbox message {OutboxId}: {Code}. "
                        + "Not retried — a rejection does not become acceptance.",
                        TemplateKey, channel, message.Id, ex.Message);
                }
            }
        }
    }

    // Both arrival events share this shape exactly. Value objects serialise as { "Value": "<guid>" }.
    // Nullable against the usual rule, for the reason given at the check above: an absent member has to be
    // visible here, because this is JSON off a database row rather than a value the type system vouches for.
    private sealed record PrivacyRequestedPayload(GuidValue? ActorId, GuidValue? RequestId, DateTimeOffset RequestedAtUtc);

    private sealed record GuidValue(Guid Value);
}
