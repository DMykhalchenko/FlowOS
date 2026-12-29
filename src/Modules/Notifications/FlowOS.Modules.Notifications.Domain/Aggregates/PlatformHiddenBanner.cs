// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Domain.Aggregates;

// #7477, DEC-273 (D26-C3, D26-K1) — a banner a person closed with ✕ «Сховати». It stays closed on every device of the person until the next event:
// a countdown strip is closed per class (SlotId), an alarm card per EPISODE — the class plus the moment the alarm began, so a new alarm shows the
// card again. A profile reminder (D52-P11) is closed for good, per role. Platform-owned (one person, any number of studios), keyed by the actor and never by the browser.
public sealed class PlatformHiddenBanner : IPlatformOwned
{
    // How long the hint after a class is silent once a person has closed one (D52-K24).
    public static readonly TimeSpan WaiterHintRest = TimeSpan.FromDays(30);

    public PlatformActorId ActorId { get; private set; }
    public HiddenBannerKind Kind { get; private set; }
    public Guid SlotId { get; private set; }

    // Ticks (UTC) of the moment the alarm began; 0 for a countdown strip, which has one episode per class.
    public long EpisodeTicks { get; private set; }
    public DateTimeOffset HiddenAtUtc { get; private set; }

    // Required by EF Core.
    private PlatformHiddenBanner() { }

    private PlatformHiddenBanner(PlatformActorId actorId, HiddenBannerKind kind, Guid slotId, long episodeTicks, DateTimeOffset hiddenAtUtc)
    {
        ActorId = actorId;
        Kind = kind;
        SlotId = slotId;
        EpisodeTicks = episodeTicks;
        HiddenAtUtc = hiddenAtUtc;
    }

    public static long EpisodeTicksOf(HiddenBannerKind kind, DateTimeOffset? alarmSinceUtc)
    {
        if (kind != HiddenBannerKind.AlarmCard)
            return 0;

        return alarmSinceUtc is { } since
            ? since.UtcTicks
            : throw new InvalidOperationException("notifications.hidden_banner.alarm_episode_required");
    }

    // A profile reminder is hidden for good (D52-P11), and so is a question after a booking (D52-X109): neither has a class that ends, so it is never dropped as stale.
    public static bool IsForGood(HiddenBannerKind kind) =>
        kind is HiddenBannerKind.ProfileReminderStudent or HiddenBannerKind.ProfileReminderTeacher or HiddenBannerKind.ProfileReminderSpace
            or HiddenBannerKind.AfterBookingDiscipline or HiddenBannerKind.AfterBookingTeacher or HiddenBannerKind.AfterBookingSpace;

    public static PlatformHiddenBanner Create(PlatformActorId actorId, HiddenBannerKind kind, Guid slotId, DateTimeOffset? alarmSinceUtc, DateTimeOffset nowUtc)
    {
        if (slotId == Guid.Empty)
            throw new InvalidOperationException("notifications.hidden_banner.slot_required");

        return new PlatformHiddenBanner(actorId, kind, slotId, EpisodeTicksOf(kind, alarmSinceUtc), nowUtc);
    }
}
