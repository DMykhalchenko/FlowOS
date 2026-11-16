// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Notifications.Domain.Taxonomy;

// DEC-267 (D24-N2, K5) — the kinds of notification a person lets THROUGH their quiet hours. Persisted as a flags
// number, so it is append-only and every value is written out: a new kind goes at the end, never between.
[Flags]
public enum QuietHoursPassThrough
{
    // The default: nothing passes, the window holds everything it held before.
    None = 0,

    // «Початок мого заняття» — the reminder that my class starts soon.
    ClassStart = 1,

    // «Заміна або скасування» — the leader was replaced, the class was cancelled, moved or its terms changed.
    ClassChange = 2,

    // «Відповідь до терміну» — an ask that waits for my answer (an invitation, a hall offer, a request).
    DeadlineReply = 4,

    // «Повідомлення» — a personal message or a mention in a team chat.
    Message = 8,

    All = ClassStart | ClassChange | DeadlineReply | Message,
}
