// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Application.Queries;

// A closed banner as the feed asks it: the class, and for an alarm the moment it began (null for a countdown strip).
public sealed record HiddenBannerDto(HiddenBannerKind Kind, Guid SlotId, DateTimeOffset? AlarmSinceUtc, DateTimeOffset HiddenAtUtc = default)
{
    public static HiddenBannerDto From(PlatformHiddenBanner banner) =>
        new(banner.Kind, banner.SlotId,
            banner.Kind == HiddenBannerKind.AlarmCard ? new DateTimeOffset(banner.EpisodeTicks, TimeSpan.Zero) : null,
            banner.HiddenAtUtc);
}
