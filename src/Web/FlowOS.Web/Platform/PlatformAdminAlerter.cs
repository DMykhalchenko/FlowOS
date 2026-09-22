// SPDX-License-Identifier: Apache-2.0
using System.Collections.Immutable;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Web.Platform;

/// <summary>
/// Tells whoever currently holds a platform admin role about something that wants their attention, and
/// answers whether anybody was actually reached.
/// </summary>
/// <remarks>
/// One class for every platform-scoped alert on purpose (#3883 arrival, #3915 reminder, #3922 conversion
/// lead). Callers differ only in what they are about and which template they send; everything that is easy
/// to get subtly wrong — the roster, the tenant, the channels, which domain refusals are permanent, and
/// what counts as "somebody was really told" — is decided once here. A second copy of this fan-out would be
/// a second place for the empty-roster case to be handled differently, and that case is the whole reason
/// #3915 exists. #3922 was that second copy for a day; this is it factored out rather than repeated.
/// </remarks>
public sealed class PlatformAdminAlerter
{
    // Email reaches an administrator who is not looking at FlowOS — the whole point of alerting on
    // something time-sensitive. In-app puts it next to the surfaces that act on it, and is the channel
    // whose duplicate guard ignores status (ux_notification_requests_inapp_correlation, #3679), so a
    // replay can never show a second copy however late it arrives.
    private static readonly NotificationChannel[] Channels = [NotificationChannel.Email, NotificationChannel.InApp];

    private readonly RequestNotificationHandler _requestNotification;
    private readonly IPlatformAdminResolver _admins;
    private readonly ILogger<PlatformAdminAlerter> _logger;

    public PlatformAdminAlerter(
        RequestNotificationHandler requestNotification,
        IPlatformAdminResolver admins,
        ILogger<PlatformAdminAlerter> logger)
    {
        _requestNotification = requestNotification;
        _admins = admins;
        _logger = logger;
    }

    /// <summary>
    /// Requests <paramref name="templateKey"/> for every current platform administrator, on every channel.
    /// </summary>
    /// <param name="correlationKey">
    /// What makes this alert distinct from every other alert about the same thing. An arrival alert passes
    /// the subject's id; a reminder passes an id-plus-window key, because a correlation reused across
    /// reminders would be refused as a duplicate forever on the in-app channel — whose guard ignores status
    /// by design — and the second reminder would silently never arrive.
    /// </param>
    /// <param name="subject">
    /// What the alert is about, in words, for the log lines only — the caller's own id plus whatever makes
    /// the entry findable ("privacy request 3f2…", "conversion lead 8a1… (Lviv)").
    /// </param>
    /// <returns><c>true</c> when somebody was told.</returns>
    public async Task<bool> AlertAsync(
        string templateKey,
        string correlationKey,
        string subject,
        IReadOnlyDictionary<string, string>? parameters,
        CancellationToken cancellationToken,
        // #6053 — set from OutboxMessage.WasRequeued by an outbox-driven caller; a scheduled sweep
        // (UnansweredPrivacyRequestSweepWorker) is not a requeue and leaves this at its default.
        bool isRequeue = false)
    {
        var admins = await _admins.ResolveAdminActorsAsync(cancellationToken).ConfigureAwait(false);
        if (admins.Count == 0)
        {
            // Not an error to retry: no amount of redelivery grants somebody the role. Said out loud
            // because something that reached nobody is precisely the state this exists to make impossible
            // to have silently.
            _logger.LogWarning(
                "{Subject} needs attention but no account holds a platform admin role — nobody was notified.",
                subject);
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
                    var command = parameters is null
                        ? new RequestNotificationCommand(
                            TenantId.Platform, channel, templateKey, recipient, correlationKey,
                            ImmutableDictionary<string, string>.Empty, IsRequeue: isRequeue)
                        : new RequestNotificationCommand(
                            TenantId.Platform, channel, templateKey, recipient, correlationKey, parameters, IsRequeue: isRequeue);

                    await _requestNotification.HandleAsync(command, cancellationToken).ConfigureAwait(false);

                    reached = true;
                }
                catch (InvalidOperationException ex) when (ex.Message == DomainErrorCodes.Notification.DuplicateRequest)
                {
                    // Delivery is at-least-once, so this will sometimes run twice for one alert.
                    // Idempotency is not re-implemented here: RequestNotificationHandler keys on
                    // (tenant, recipient, correlation, channel, template) behind a unique index, so a
                    // replay collides in the database rather than in a check that races.
                    //
                    // The guard is not equally strong on both channels, and the difference is worth
                    // knowing: in-app uniqueness ignores status, so a second copy is impossible; the email
                    // index only counts a still-Requested row, so a replay arriving after the first was
                    // already SENT can produce a second email. That is the accepted cost of at-least-once
                    // delivery — a duplicate email, never a lost alert — not a claim that it cannot happen.
                    //
                    // Counted as REACHED, and that is the load-bearing half: the notification the replay
                    // collided with is a real row somebody already has. Treating a duplicate as a failure
                    // would leave a caller's subject unstamped, and a sweep would alert about it again on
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
                        "Domain refused the {TemplateKey} notification on channel {Channel} for {Subject}: {Code}. "
                        + "Not retried — a rejection does not become acceptance.",
                        templateKey, channel, subject, ex.Message);
                }
            }
        }

        if (!reached)
        {
            // Every channel of every administrator refused. Nobody knows.
            _logger.LogWarning(
                "{Subject}: {AdminCount} administrator(s) resolved, and no channel accepted a {TemplateKey} notification.",
                subject, admins.Count, templateKey);
        }

        return reached;
    }
}
