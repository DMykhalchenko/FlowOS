// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Web.Localization;

namespace FlowOS.Web.Notifications.ActionItems;

/// <summary>
/// #10483 / DEC-267 — the one reminder a person gets shortly before the reply-by deadline of an ask addressed to them (a substitution request, a hosting request,
/// a class invitation, a booking transfer). Every sweep looks at the whole lead, so a missed tick loses nothing; the correlation key (the action item) is what makes
/// it one reminder, and the one-shot template list makes a Sent row block a second one. Dark behind <see cref="ReleaseFlags.NotificationsReplyDeadlineReminder"/>.
/// </summary>
public sealed class ReplyDeadlineReminderSweeper
{
    internal const int BatchSize = 2000;

    private static readonly NotificationChannel[] Channels = [NotificationChannel.Email, NotificationChannel.InApp];

    private readonly IActionItemRepository _items;
    private readonly QuietHoursWindowResolver _windows;
    private readonly RequestNotificationHandler _requestNotification;
    private readonly IReleaseFlagGate _flags;
    private readonly TimeProvider _clock;
    private readonly ILogger<ReplyDeadlineReminderSweeper> _logger;

    public ReplyDeadlineReminderSweeper(
        IActionItemRepository items,
        QuietHoursWindowResolver windows,
        RequestNotificationHandler requestNotification,
        IReleaseFlagGate flags,
        TimeProvider clock,
        ILogger<ReplyDeadlineReminderSweeper> logger)
    {
        _items = items;
        _windows = windows;
        _requestNotification = requestNotification;
        _flags = flags;
        _clock = clock;
        _logger = logger;
    }

    /// <returns>How many notifications were newly requested.</returns>
    public async Task<int> SweepAsync(CancellationToken cancellationToken)
    {
        if (!_flags.IsEnabled(ReleaseFlags.NotificationsReplyDeadlineReminder))
            return 0;

        var now = _clock.GetUtcNow();
        var due = await _items
            .GetOpenWithDeadlineBetweenAsync(ReplyDeadlineReminder.Types, now, now + ReplyDeadlineReminder.Horizon, BatchSize, cancellationToken)
            .ConfigureAwait(false);
        if (due.Count == BatchSize)
            _logger.LogWarning("ReplyDeadlineReminder: the batch of {BatchSize} open asks is full, so later deadlines wait for a later sweep.", BatchSize);

        var zone = TimeZoneInfo.FindSystemTimeZoneById(Tenant.DefaultTimeZoneId);
        var requested = 0;
        foreach (var item in due)
        {
            // One ask that cannot be reminded (a failing read, a store error) must not end the sweep: the oldest deadline would head the next tick again and starve the rest.
            try
            {
                requested += await RemindAsync(item, now, zone, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "ReplyDeadlineReminder: the reminder of action item {ActionItemId} failed; the sweep goes on.", item.Id);
            }
        }

        return requested;
    }

    private async Task<int> RemindAsync(ActionItem item, DateTimeOffset now, TimeZoneInfo zone, CancellationToken cancellationToken)
    {
        var requested = 0;

        // A person only: a space's ask is answered by whoever administers it, and a reminder to a space has no one to read it.
        if (!(RecipientRef.TryParse(item.RecipientRef, out var recipient) && recipient.IsActor) || item.DeadlineUtc is not { } deadline)
            return 0;

        // DEC-267: the person's own window decides WHEN — a lead before the deadline, or before the quiet hours that hold it.
        var (window, _) = await _windows.ResolveAsync(new PlatformActorId(recipient.Id), item.TenantId, cancellationToken).ConfigureAwait(false);
        if (!ReplyDeadlineReminder.IsDue(now, deadline, window))
            return 0;

        var parameters = new Dictionary<string, string>
        {
            ["Until"] = TimeZoneInfo.ConvertTime(deadline, zone).ToString("HH:mm", CultureInfo.InvariantCulture),
            [NotificationParameterKeys.TargetRoute] = "/me/feed",
        };

        foreach (var channel in Channels)
        {
            try
            {
                await _requestNotification.HandleAsync(
                    new RequestNotificationCommand(
                        item.TenantId, channel, ReplyDeadlineReminder.TemplateKey, item.RecipientRef, item.Id.ToString(), parameters),
                    cancellationToken).ConfigureAwait(false);
                requested++;
            }
            catch (InvalidOperationException ex) when (ex.Message is DomainErrorCodes.Notification.DuplicateRequest
                or DomainErrorCodes.Notification.ChannelNotConfigured)
            {
                // Already reminded for this item, or this person has no such channel: neither is news on a frequent sweep.
            }
            catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
            {
                _logger.LogWarning("Domain refused the reply-deadline reminder for action item {ActionItemId}: {Code}.", item.Id, ex.Message);
            }
        }

        return requested;
    }
}
