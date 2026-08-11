using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Privacy;
using FlowOS.Modules.Platform.Domain.Privacy;
using FlowOS.Web.Platform;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Privacy;

/// <summary>
/// Tells whoever currently holds a platform admin role that a privacy request wants attention, and
/// records on the request that they were told (#3883 arrival, #3915 reminder).
/// </summary>
/// <remarks>
/// One class for both callers on purpose. They differ only in when they fire and which template they
/// send; everything that is easy to get subtly wrong — the roster, the tenant, the channels, which
/// domain refusals are permanent, and above all the rule that the request is stamped ONLY when somebody
/// was really reached — is decided once here. Two copies of this fan-out would be two places for the
/// empty-roster case to be handled differently, and that case is the whole reason #3915 exists.
/// </remarks>
public sealed class PrivacyRequestAdminAlerter
{
    // Email reaches an administrator who is not looking at FlowOS — the whole point of alerting on a
    // deadline. In-app puts it next to the queue that acts on it, and is the channel whose duplicate guard
    // ignores status (ux_notification_requests_inapp_correlation, #3679), so a replay can never show a
    // second copy however late it arrives.
    private static readonly NotificationChannel[] Channels = [NotificationChannel.Email, NotificationChannel.InApp];

    private readonly RequestNotificationHandler _requestNotification;
    private readonly MarkPrivacyRequestAlertedHandler _markAlerted;
    private readonly IPlatformAdminResolver _admins;
    private readonly ILogger<PrivacyRequestAdminAlerter> _logger;

    public PrivacyRequestAdminAlerter(
        RequestNotificationHandler requestNotification,
        MarkPrivacyRequestAlertedHandler markAlerted,
        IPlatformAdminResolver admins,
        ILogger<PrivacyRequestAdminAlerter> logger)
    {
        _requestNotification = requestNotification;
        _markAlerted = markAlerted;
        _admins = admins;
        _logger = logger;
    }

    /// <summary>
    /// Notifies every current platform administrator about <paramref name="requestId"/>, then stamps the
    /// request if at least one of them was reached.
    /// </summary>
    /// <param name="correlationKey">
    /// What makes this alert distinct from every other alert about the same request. The arrival alert
    /// passes the request id; a reminder passes an id-plus-window key, because a correlation reused
    /// across reminders would be refused as a duplicate forever on the in-app channel — whose guard
    /// ignores status by design — and the second reminder would silently never arrive.
    /// </param>
    /// <returns><c>true</c> when somebody was told.</returns>
    public async Task<bool> AlertAsync(
        PrivacyRequestId requestId,
        string templateKey,
        string correlationKey,
        CancellationToken cancellationToken)
    {
        var admins = await _admins.ResolveAdminActorsAsync(cancellationToken).ConfigureAwait(false);
        if (admins.Count == 0)
        {
            // Not an error to retry: no amount of redelivery grants somebody the role. Said out loud
            // because a legal obligation that reached nobody is precisely the state this exists to make
            // impossible to have silently — the request itself is safe, it is a real row in the queue,
            // and leaving it unstamped is what brings the sweep back once somebody holds the role.
            _logger.LogWarning(
                "Privacy request {RequestId} needs attention but no account holds a platform admin role — nobody was notified.",
                requestId.Value);
            return false;
        }

        var reached = false;

        foreach (var admin in admins)
        {
            var recipient = RecipientRef.ForActor(admin.Value).ToString();

            foreach (var channel in Channels)
            {
                try
                {
                    await _requestNotification.HandleAsync(
                        new RequestNotificationCommand(
                            TenantId.Platform, channel, templateKey, recipient, correlationKey),
                        cancellationToken).ConfigureAwait(false);

                    reached = true;
                }
                catch (InvalidOperationException ex) when (ex.Message == DomainErrorCodes.Notification.DuplicateRequest)
                {
                    // Delivery is at-least-once, so this will sometimes run twice for one alert.
                    // Idempotency is not re-implemented here: RequestNotificationHandler keys on
                    // (tenant, recipient, correlation, channel, template) behind a unique index, so a
                    // replay collides in the database rather than in a check that races.
                    //
                    // Counted as REACHED, and that is the load-bearing half: the notification the replay
                    // collided with is a real row somebody already has. Treating a duplicate as a failure
                    // would leave the request unstamped, and the sweep would alert about it again on
                    // every single tick — the daily-paging failure, arrived at by being careful.
                    reached = true;
                }
                catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
                {
                    // A domain rejection is permanent for this (alert, recipient, channel) and will say no
                    // again; bubbling it would jam an outbox row's retries forever. Swallowed per channel
                    // so one administrator's unreachable channel leaves the others untouched — and logged,
                    // because silence is what made this whole class of gap invisible.
                    _logger.LogWarning(
                        "Domain refused the {TemplateKey} notification on channel {Channel} for privacy request {RequestId}: {Code}. "
                        + "Not retried — a rejection does not become acceptance.",
                        templateKey, channel, requestId.Value, ex.Message);
                }
            }
        }

        if (reached)
        {
            await _markAlerted
                .HandleAsync(new MarkPrivacyRequestAlertedCommand(requestId, DateTimeOffset.UtcNow), cancellationToken)
                .ConfigureAwait(false);
        }
        else
        {
            // Every channel of every administrator refused. Nobody knows, so the request stays unstamped
            // and the sweep will try again — which is the right outcome even though it may refuse again.
            _logger.LogWarning(
                "Privacy request {RequestId}: {AdminCount} administrator(s) resolved, and no channel accepted a {TemplateKey} notification.",
                requestId.Value, admins.Count, templateKey);
        }

        return reached;
    }
}
