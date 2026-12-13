// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Notifications.Domain.Taxonomy;

// D52-X25/X26/X27 (#11364) — the rows of «Окремі сповіщення» (boards NotifTypes / NotifTypesScrolled): which template keys one switch of the push touches. A row is a group of
// keys, not a key, because one thing a person hears of (a change of the class) is several keys. A key may stand under two rows when two relations hear of the same matter
// (a booking is told to the leader and to the host by the same key): the person with both gets one notification (D22-R4), and one choice for it.
public enum PushSettingsGroup
{
    Learn = 1,
    Lead = 2,
    Space = 3,
    Conversations = 4,
}

public sealed record PushSettingsRow(string Id, PushSettingsGroup Group, IReadOnlyList<string> TemplateKeys);

public static class PushSettingsCatalog
{
    // D52-X39e (#11551) — «Оплата» of «Я вчуся» also covers gifts, so it is seen by everyone who has paid, whether or not they learn anywhere.
    private const string PaymentRowId = "learn.payment";

    // D52-X63r (#12147, board NotifTypesSeek) — «Заняття, які ви шукали»: seen only by a person with a «Шукаю» request now or in the last 30 days, and its switch also holds the e-mail and the Telegram of the same notice.
    private const string SeekMatchRowId = "learn.seekMatch";

    // D52-X63d (#12156, board NotifTypesSpaceSeek) — «Запити просторів»: first in «Я веду». Off holds the «Потребує дії» row of a space looking for a teacher (and the push, when there is one).
    public const string SpaceSeekKey = "seek.space_request";

    private const string SpaceSeekRowId = "lead.spaceSeek";

    // D52-X63s/X63u (#12320, board NotifTypesHallSeek) — «Зали, які ви шукали»: first in «Я веду», seen only by a teacher with a «Шукаю зал» request now or in the last 30 days, on by default.
    // One switch holds the push, the e-mail and the Telegram of BOTH keys: the match (one per request) and every host's offer. The «Потребує дії» row of an offer stays when it is off.
    public const string HallSeekKey = "seek.hall";

    public const string HallSeekOfferKey = "seek.hall_offer";

    private const string HallSeekRowId = "lead.hallSeek";

    public static IReadOnlyList<PushSettingsRow> Rows { get; } =
    [
        new("learn.reminder", PushSettingsGroup.Learn, ["booking.reminder.upcoming"]),
        new("learn.changes", PushSettingsGroup.Learn,
        [
            "booking.class_new_time", "booking.class_moved_online", "booking.class_moved_pending", "booking.leader_replaced", "booking.terms_changed", "booking.transfer_proposed",
            "attendance.participant_added_after_close", "attendance.participant_removed_after_close",
        ]),
        new("learn.cancellation", PushSettingsGroup.Learn, ["booking.participant_cancelled"]),
        new(PaymentRowId, PushSettingsGroup.Learn, ["payment.client_payment_reminder", "payment.client_checkout_abandoned"]),
        new(SeekMatchRowId, PushSettingsGroup.Learn, ["seek.match"]),

        new(SpaceSeekRowId, PushSettingsGroup.Lead, [SpaceSeekKey]),
        new(HallSeekRowId, PushSettingsGroup.Lead, [HallSeekKey, HallSeekOfferKey]),
        new("lead.reminder", PushSettingsGroup.Lead, ["booking.reminder.leader"]),
        new("lead.bookings", PushSettingsGroup.Lead, ["booking.host_notified", "interest.requested"]),
        new("lead.roster", PushSettingsGroup.Lead,
        [
            "booking.host_cancelled", "booking.host_seat_released", "class.cancelled_min_bookings", "class.low_attendance", "attendance.host_registered_participant",
        ]),

        new("space.bookingsPayments", PushSettingsGroup.Space, ["booking.host_notified", "payment.host_received"]),
        new("space.refunds", PushSettingsGroup.Space, ["payment.host_refund_owed", "payment.host_over_settled"]),

        new("messages.new", PushSettingsGroup.Conversations, ["conversations.message_received"]),
    ];

    // A cancellation of the person's own class and a payment debt still reach them by the fallback chain (Telegram or e-mail) when their push is off (D22-R4): the page says so.
    public static bool HasFallback(PushSettingsRow row) => row.Id is "learn.cancellation" or PaymentRowId;

    public static bool IsSeenByAnyPayer(PushSettingsRow row) => row.Id == PaymentRowId;

    public static bool IsSeekMatch(PushSettingsRow row) => row.Id == SeekMatchRowId;

    public static bool IsHallSeek(PushSettingsRow row) => row.Id == HallSeekRowId;

    public static bool IsSpaceSeek(PushSettingsRow row) => row.Id == SpaceSeekRowId;

    // The rows whose one switch also holds the e-mail and the Telegram of every key on them, and whose e-mail is on until the person switches the row off.
    public static bool HoldsEmailAndTelegram(PushSettingsRow row) => IsSeekMatch(row) || IsHallSeek(row);
}
