// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Relationships.Domain.ValueObjects;

// «ранок / день / вечір» of a «Шукаю» request (D52-X63a). Which hours each part covers is a reading rule for matching and
// «Попит», not part of the stored value. Stored as the number of the set, so each value carries its bit explicitly.
[Flags]
public enum PartsOfDay
{
    None = 0,
    Morning = 1,
    Day = 2,
    Evening = 4,
}
