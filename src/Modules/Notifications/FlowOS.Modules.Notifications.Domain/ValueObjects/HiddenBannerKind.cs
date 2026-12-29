// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Notifications.Domain.ValueObjects;

// Which banner at the top of «Актуальне» a person closed (DEC-273, D26-C3). Persisted by ORDINAL: append-only, values explicit.
public enum HiddenBannerKind
{
    CountdownStrip = 0,
    AlarmCard = 1,

    // D52-P11 (#10630): «Більше не нагадувати» on a role's profile reminder in «Потребує дії» — hidden for good for that role, on every device. SlotId carries the actor
    // (student, teacher) or the tenant (space) the reminder is about.
    ProfileReminderStudent = 2,
    ProfileReminderTeacher = 3,
    ProfileReminderSpace = 4,

    // D52-K24 (#13678): the hint after a class. SlotId is the class it stood under; after ✕ no hint at all for PlatformHiddenBanner.WaiterHintRest.
    WaiterHint = 5,

    // D52-X108 (#13701): «Сховати» on «Наступне заняття». SlotId is the attended class the offer follows.
    NextClass = 6,

    // D52-X109 (#13771) — «Зберегти на наступний раз?» was asked about this subject: the id beside it is the teacher's, the space's, or one derived from the discipline's key.
    AfterBookingDiscipline = 7,
    AfterBookingTeacher = 8,
    AfterBookingSpace = 9,
}
