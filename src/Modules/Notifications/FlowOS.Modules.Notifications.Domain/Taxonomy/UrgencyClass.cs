// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Notifications.Domain.Taxonomy;

// DEC-265 (D22-R2) — how soon a matter needs the person, which is what picks its channels (ChannelRouting). Orthogonal to NotificationPriority
// (quiet hours) and NotificationCategory (opt-out): those say how a notification may be held or muted, this says where it goes.
//
// Not persisted, so the numbering is not load-bearing; it still starts at 1 so a defaulted 0 is never a class.
public enum UrgencyClass
{
    // «Зараз» — «Приєднатися», a class in 15 minutes. Live in the app, and push.
    Now = 1,

    // «Термін» — a response deadline within 24 hours. Push; without a push device, Telegram / Messenger.
    Deadline = 2,

    // «Інфо» — confirmations and «Як пройшло?». In the app and the digest only, never an interrupting channel.
    Info = 3,
}
