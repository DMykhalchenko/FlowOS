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
}
