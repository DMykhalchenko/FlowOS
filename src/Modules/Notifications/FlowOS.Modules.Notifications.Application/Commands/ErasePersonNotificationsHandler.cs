// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Application.Queries;

namespace FlowOS.Modules.Notifications.Application.Commands;

public sealed class ErasePersonNotificationsHandler
{
    private const string ActorRecipientPrefix = "actor:";
    private const int BatchSize = 500;

    private readonly INotificationErasureStore _notifications;
    private readonly IActionItemRepository _actionItems;
    private readonly IPushSubscriptionRepository _pushSubscriptions;
    private readonly IDevicePushTokenRepository _deviceTokens;
    private readonly INotificationPreferenceRepository _tenantScopedPreferences;
    private readonly IPlatformNotificationPreferenceRepository _platformPreferences;
    private readonly IQuietHoursRepository _quietHours;
    private readonly IDigestPreferenceRepository _digestPreferences;
    private readonly IHiddenBannerRepository _hiddenBanners;
    private readonly ICountdownPreferenceRepository _countdown;

    public ErasePersonNotificationsHandler(
        INotificationErasureStore notifications,
        IActionItemRepository actionItems,
        IPushSubscriptionRepository pushSubscriptions,
        IDevicePushTokenRepository deviceTokens,
        INotificationPreferenceRepository tenantScopedPreferences,
        IPlatformNotificationPreferenceRepository platformPreferences,
        IQuietHoursRepository quietHours,
        IDigestPreferenceRepository digestPreferences,
        IHiddenBannerRepository hiddenBanners,
        ICountdownPreferenceRepository countdown)
    {
        _notifications = notifications;
        _actionItems = actionItems;
        _pushSubscriptions = pushSubscriptions;
        _deviceTokens = deviceTokens;
        _tenantScopedPreferences = tenantScopedPreferences;
        _platformPreferences = platformPreferences;
        _quietHours = quietHours;
        _digestPreferences = digestPreferences;
        _hiddenBanners = hiddenBanners;
        _countdown = countdown;
    }

    // The outbox delivers at least once (ADR-0015). Every read here finds only what is still to do, so a redelivery finds nothing
    // left. Rows addressed to the person as a studio's CLIENT (`client:<guid>`) are out of this module's reach: the id is a CRM row's
    // and the Architecture Rules forbid asking CRM from here — CRM's own erasure (ClientDataErased) is the layer-3 scrub.
    public async Task HandleAsync(ErasePersonNotificationsCommand command, CancellationToken cancellationToken)
    {
        var recipientRef = ActorRecipientPrefix + command.ActorId.Value;

        // The notifications go in bounded batches: each one is saved before the next is read, and an anonymised row no longer
        // carries the ref, so the next read starts where this one ended.
        while (true)
        {
            var batch = await _notifications
                .GetErasableByRecipientAsync(recipientRef, BatchSize, cancellationToken).ConfigureAwait(false);
            if (batch.Count == 0)
                break;

            var changed = batch.Count(n => n.Anonymise());
            await _notifications.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            if (changed == 0)
                break;
        }

        var actionItems = await _actionItems.GetByRecipientAcrossTenantsAsync(recipientRef, cancellationToken).ConfigureAwait(false);
        foreach (var item in actionItems)
            await _actionItems.RemoveAsync(item, cancellationToken).ConfigureAwait(false);

        var subscriptions = await _pushSubscriptions.GetByActorAsync(command.ActorId, cancellationToken).ConfigureAwait(false);
        foreach (var subscription in subscriptions)
            await _pushSubscriptions.RemoveAsync(subscription, cancellationToken).ConfigureAwait(false);

        var deviceTokens = await _deviceTokens.GetByActorAsync(command.ActorId, cancellationToken).ConfigureAwait(false);
        foreach (var token in deviceTokens)
            await _deviceTokens.RemoveAsync(token, cancellationToken).ConfigureAwait(false);

        var tenantScoped = await _tenantScopedPreferences
            .GetByRecipientAcrossTenantsAsync(recipientRef, cancellationToken).ConfigureAwait(false);
        if (tenantScoped.Count > 0)
            await _tenantScopedPreferences.RemoveRangeAsync(tenantScoped, cancellationToken).ConfigureAwait(false);

        var platform = await _platformPreferences.GetByActorAsync(command.ActorId, cancellationToken).ConfigureAwait(false);
        if (platform.Count > 0)
            await _platformPreferences.RemoveRangeAsync(platform, cancellationToken).ConfigureAwait(false);

        var quietHours = await _quietHours.FindAsync(command.ActorId, cancellationToken).ConfigureAwait(false);
        if (quietHours is not null)
            await _quietHours.RemoveAsync(quietHours, cancellationToken).ConfigureAwait(false);

        var digest = await _digestPreferences.FindAsync(command.ActorId, cancellationToken).ConfigureAwait(false);
        if (digest is not null)
            await _digestPreferences.RemoveAsync(digest, cancellationToken).ConfigureAwait(false);

        var hiddenBanners = await _hiddenBanners.GetByActorAsync(command.ActorId, cancellationToken).ConfigureAwait(false);
        if (hiddenBanners.Count > 0)
            await _hiddenBanners.RemoveRangeAsync(hiddenBanners, cancellationToken).ConfigureAwait(false);

        var countdown = await _countdown.FindAsync(command.ActorId, cancellationToken).ConfigureAwait(false);
        if (countdown is not null)
            await _countdown.RemoveAsync(countdown, cancellationToken).ConfigureAwait(false);

        // One DbContext per outbox-handler scope: one save flushes every removal above.
        await _actionItems.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
