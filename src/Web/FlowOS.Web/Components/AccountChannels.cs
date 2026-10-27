// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Web.Components;

// The right-hand value of «Сповіщення» on /me/account (board Profile, owner 2026-10-27, #8764): where a notification CAN reach the person —
// the channels that are connected, minus any the person switched off for every type. It is not the per-studio, per-type computation of the
// settings page; the row answers «куди може дійти», the details are one tap away.
public static class AccountChannels
{
    // «У FlowOS» first, everywhere channels are listed.
    private static readonly NotificationChannel[] Order =
    [
        NotificationChannel.InApp, NotificationChannel.Telegram, NotificationChannel.Email, NotificationChannel.WebPush,
    ];

    private const int NamedMax = 2;

    public static IReadOnlyList<NotificationChannel> Reachable(
        bool telegramBound, bool emailConfirmed, bool hasPushDevice, IReadOnlyCollection<NotificationPreferenceDto> platformOverrides)
    {
        var optOutable = NotificationTaxonomy.RegisteredKeys.Where(k => NotificationTaxonomy.Classify(k).IsOptOutable).ToArray();

        bool Connected(NotificationChannel channel) => channel switch
        {
            NotificationChannel.InApp => true,
            NotificationChannel.Telegram => telegramBound,
            NotificationChannel.Email => emailConfirmed,
            NotificationChannel.WebPush => hasPushDevice,
            _ => false,
        };

        // No stored row means enabled (opt-out model), so a channel is off everywhere only when a disabled row exists for every opt-outable type.
        bool OffEverywhere(NotificationChannel channel) =>
            optOutable.Length > 0
            && optOutable.All(key => platformOverrides.Any(p =>
                !p.IsEnabled && p.NotificationType == key && p.Channel == channel.ToString()));

        return Order.Where(c => Connected(c) && !OffEverywhere(c)).ToArray();
    }

    // «у FlowOS · Telegram», at most two names and then «+N». Empty when nothing is reachable, so the row draws no value.
    public static string Summary(IReadOnlyList<NotificationChannel> channels, Func<NotificationChannel, string> name)
    {
        if (channels.Count == 0)
            return string.Empty;

        var text = string.Join(" · ", channels.Take(NamedMax).Select(name));
        return channels.Count > NamedMax ? $"{text} +{channels.Count - NamedMax}" : text;
    }
}
