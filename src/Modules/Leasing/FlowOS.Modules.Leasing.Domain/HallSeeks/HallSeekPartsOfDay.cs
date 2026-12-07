// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Leasing.Domain.HallSeeks;

// «ранок / день / вечір» of a «Шукаю зал» request. Stored as the number of the set, each value carrying its bit; mirrors Relationships' PartsOfDay.
[Flags]
public enum HallSeekPartsOfDay
{
    None = 0,
    Morning = 1,
    Day = 2,
    Evening = 4,
}
