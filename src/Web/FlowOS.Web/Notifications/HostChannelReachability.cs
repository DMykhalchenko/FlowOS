// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Messenger.Application;
using FlowOS.Modules.Messenger.Application.Ports;
using FlowOS.Modules.Messenger.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Modules.Telegram.Application.Queries;
using FlowOS.Web.Telegram;

namespace FlowOS.Web.Notifications;

/// <summary>
/// #3893 — narrows a host-addressed notification's channel list to the channels that can actually reach
/// the person, so a channel they have never connected produces no request row instead of a guaranteed
/// failure.
/// </summary>
/// <remarks>
/// <para><b>The defect this closes.</b> The three host-addressed handlers declared their channels as a
/// static array and requested every one of them. Measured on the staging database over every
/// host-addressed notification the product had ever written: Telegram failed <b>4 of 4</b> with
/// <c>recipient_not_resolved</c>, three retries each. Control in the same query: InApp nudge rows to the
/// SAME actor read <c>Sent</c>, so neither the query nor the recipient was at fault.</para>
///
/// <para><b>Why it is worth more than tidiness.</b> A guaranteed-failure row on every booking, every
/// cancellation and every payment is the loudest thing in the failure table, so a REAL delivery failure
/// is buried in it — the log stops being readable exactly when someone needs to read it. It also burns
/// three dispatch attempts per notification for an outcome that was knowable before the first.</para>
///
/// <para><b>A muted channel is not an unreachable one.</b> This asks only whether a channel has a
/// deliverable binding. Whether the person WANTS it is a preference, and
/// <c>RequestNotificationHandler</c> already consults that — keeping the two apart matters, because a
/// preference is a decision the person can change back, while an absent binding means there is no address
/// to write to at all.</para>
///
/// <para><b>Silence here is not silence overall.</b> Email carries no binding and is never filtered out
/// (see <see cref="NotificationRecipientReach"/>), so a host who has connected nothing still gets the
/// notification on the one channel that needs no setup. If that ever stops being true, this class starts
/// deciding that some people hear nothing, which is a different and much worse thing than the bug it
/// fixes.</para>
/// </remarks>
public sealed class HostChannelReachability
{
    private readonly ITelegramIdentityBindingRepository _telegramBindings;
    private readonly IMessengerIdentityBindingRepository _messengerBindings;
    private readonly IMessengerPageConnectionRepository _messengerPages;
    private readonly IPlatformMessengerBindingRepository? _platformMessengerBindings;
    private readonly PlatformMessengerOptions? _platformMessengerOptions;
    private readonly IPlatformTelegramBindingRepository? _platformTelegramBindings;
    private readonly IPlatformTelegramBotSender? _platformTelegramBot;
    private readonly TimeProvider _clock;

    // The platform pair is optional so a caller that has no platform Page (a test, a host that never
    // configured one) keeps the studio-only answer it always had. In production DI supplies both.
    public HostChannelReachability(
        ITelegramIdentityBindingRepository telegramBindings,
        IMessengerIdentityBindingRepository messengerBindings,
        IMessengerPageConnectionRepository messengerPages,
        IPlatformMessengerBindingRepository? platformMessengerBindings = null,
        PlatformMessengerOptions? platformMessengerOptions = null,
        IPlatformTelegramBindingRepository? platformTelegramBindings = null,
        IPlatformTelegramBotSender? platformTelegramBot = null,
        TimeProvider? clock = null)
    {
        _telegramBindings = telegramBindings;
        _messengerBindings = messengerBindings;
        _messengerPages = messengerPages;
        _platformMessengerBindings = platformMessengerBindings;
        _platformMessengerOptions = platformMessengerOptions;
        _platformTelegramBindings = platformTelegramBindings;
        _platformTelegramBot = platformTelegramBot;
        _clock = clock ?? TimeProvider.System;
    }

    /// <summary>
    /// The subset of <paramref name="desired"/> that can reach <paramref name="actorId"/> right now,
    /// in the order given.
    /// </summary>
    public async Task<IReadOnlyList<NotificationChannel>> FilterAsync(
        IReadOnlyList<NotificationChannel> desired,
        TenantId tenantId,
        PlatformActorId actorId,
        CancellationToken cancellationToken)
    {
        var reachable = new List<NotificationChannel>(desired.Count);

        foreach (var channel in desired)
        {
            if (await CanReachAsync(channel, tenantId, actorId, cancellationToken).ConfigureAwait(false))
                reachable.Add(channel);
        }

        return reachable;
    }

    private async Task<bool> CanReachAsync(
        NotificationChannel channel, TenantId tenantId, PlatformActorId actorId, CancellationToken cancellationToken)
        => channel switch
        {
            NotificationChannel.Telegram => await CanReachOnTelegramAsync(tenantId, actorId, cancellationToken)
                .ConfigureAwait(false),

            NotificationChannel.Messenger => await CanReachOnMessengerAsync(tenantId, actorId, cancellationToken)
                .ConfigureAwait(false),

            // Email needs no binding, and InApp is read in the product rather than delivered out of it.
            // An unknown future channel defaults to reachable on purpose: the failure mode of a wrong
            // "yes" is a visible failed row, and of a wrong "no" is silence nobody can see.
            _ => true,
        };

    // #12203 — the SAME two routes the dispatch worker tries, in its order: the studio's bot, then the person's own platform-bot chat.
    private async Task<bool> CanReachOnTelegramAsync(
        TenantId tenantId, PlatformActorId actorId, CancellationToken cancellationToken)
    {
        if (await NotificationRecipientReach
                .DeliverableTelegramBindingAsync(tenantId, actorId, _telegramBindings, cancellationToken)
                .ConfigureAwait(false) is not null)
        {
            return true;
        }

        return _platformTelegramBindings is not null && _platformTelegramBot is not null
            && await NotificationRecipientReach
                .DeliverablePlatformTelegramChatAsync(
                    actorId, _platformTelegramBindings, _platformTelegramBot.IsConfigured, cancellationToken)
                .ConfigureAwait(false) is not null;
    }

    private async Task<bool> CanReachOnMessengerAsync(
        TenantId tenantId, PlatformActorId actorId, CancellationToken cancellationToken)
    {
        // The SAME order the dispatch worker uses (#7121): the person's platform binding first, the studio
        // Page only when there is none. Asking only the studio question here would request no Messenger
        // delivery for a person the worker could in fact reach.
        //
        // #12495 — only a binding INSIDE Meta's 24 h window counts: outside it the send is refused (measured on prod: 32 of 32 sends to one host over 12 days, error 10),
        // and nothing but the person writing to the Page again can change that, so a row requested for it only reads «Не доставлено» on every event.
        var now = _clock.GetUtcNow();
        if (_platformMessengerBindings is not null && _platformMessengerOptions is not null
            && (await NotificationRecipientReach
                .DeliverablePlatformMessengerBindingsAsync(
                    actorId, _platformMessengerBindings, _platformMessengerOptions, cancellationToken)
                .ConfigureAwait(false)).Any(b => b.IsWithinMessagingWindow(now)))
        {
            return true;
        }

        var candidates = await NotificationRecipientReach
            .ActiveMessengerBindingsAsync(tenantId, actorId, _messengerBindings, cancellationToken)
            .ConfigureAwait(false);
        candidates = [.. candidates.Where(b => b.IsWithinMessagingWindow(now))];

        if (candidates.Count == 0)
            return false;

        return await NotificationRecipientReach
            .ChooseDeliverableMessengerBindingAsync(tenantId, candidates, _messengerPages, cancellationToken)
            .ConfigureAwait(false) is not null;
    }
}
