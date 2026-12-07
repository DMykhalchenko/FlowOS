// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Leasing.Domain.HallSeeks;

// The days of the week a «Шукаю зал» request names (D52-X63b): a set, so «вт, чт» is one request. Stored as the number of the set,
// so every value carries its bit explicitly and a new one may only be appended. Mirrors Relationships' SeekDays on purpose: Leasing
// cannot reference that module, and the same shape is duplicated elsewhere deliberately (SubscriptionSubject, ConnectionOwner, SlotOwner).
[Flags]
public enum HallSeekDays
{
    None = 0,
    Monday = 1,
    Tuesday = 2,
    Wednesday = 4,
    Thursday = 8,
    Friday = 16,
    Saturday = 32,
    Sunday = 64,
}
