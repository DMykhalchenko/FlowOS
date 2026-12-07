// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using FlowOS.Web.Attendance;
using FlowOS.Web.Localization;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Billing;

/// <summary>
/// #12093 / DEC-429 — the one reminder a space gets three days before Pro ends because its card can no longer be charged, to its owner
/// and administrators. Every sweep looks at the whole three days, so a missed tick loses nothing; the correlation key
/// (subscription and end date) is what makes it one reminder.
/// </summary>
public sealed class ProCardMissingReminderSweeper
{
    internal static readonly TimeSpan Lead = TimeSpan.FromDays(3);

    private readonly ListCardlessProEndsHandler _ends;
    private readonly ITenantHostLister _hosts;
    private readonly RequestNotificationHandler _requestNotification;
    private readonly ILogger<ProCardMissingReminderSweeper> _logger;

    public ProCardMissingReminderSweeper(
        ListCardlessProEndsHandler ends,
        ITenantHostLister hosts,
        RequestNotificationHandler requestNotification,
        ILogger<ProCardMissingReminderSweeper> logger)
    {
        _ends = ends;
        _hosts = hosts;
        _requestNotification = requestNotification;
        _logger = logger;
    }

    /// <returns>How many notifications were newly requested.</returns>
    public async Task<int> SweepAsync(CancellationToken cancellationToken)
    {
        var ending = await _ends.HandleAsync(new ListCardlessProEndsQuery(Lead), cancellationToken).ConfigureAwait(false);
        var requested = 0;

        // A space only (the ruling of 03.12): a person's own card is revoked when their account is erased, and nobody is left to tell.
        foreach (var end in ending.Where(e => e.Subject.Kind == SubscriptionSubjectKind.Studio))
        {
            var tenantId = new TenantId(end.Subject.Id);
            var parameters = new Dictionary<string, string>
            {
                ["EndsAt"] = end.EndsAt.ToString("d MMMM", NotificationCulture.Of()),
                [NotificationParameterKeys.TargetRoute] = SubscriptionSubjectNotificationHandler.StudioRoute,
            };
            var correlationKey = $"{end.SubscriptionId.Value}:{end.EndsAt:O}";

            foreach (var host in await _hosts.ListHostActorsAsync(tenantId, cancellationToken).ConfigureAwait(false))
            {
                var recipient = RecipientRef.ForActor(host.Value).ToString();
                foreach (var channel in SubscriptionSubjectNotificationHandler.Channels)
                {
                    try
                    {
                        await _requestNotification.HandleAsync(
                            new RequestNotificationCommand(
                                tenantId, channel, SubscriptionNotificationTemplateKeys.CardMissing, recipient, correlationKey, parameters),
                            cancellationToken).ConfigureAwait(false);
                        requested++;
                    }
                    catch (InvalidOperationException ex) when (ex.Message is DomainErrorCodes.Notification.DuplicateRequest
                        or DomainErrorCodes.Notification.ChannelNotConfigured)
                    {
                        // Already reminded for this end date, or this host has no such channel: neither is news on an hourly sweep.
                    }
                    catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
                    {
                        _logger.LogWarning(
                            "Domain refused the card-missing reminder on channel {Channel} for subscription {SubscriptionId}: {Code}.",
                            channel, end.SubscriptionId.Value, ex.Message);
                    }
                }
            }
        }

        return requested;
    }
}
