// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Relationships.Domain.ValueObjects;

// The days of the week a «Шукаю» request names (D52-X63a): a set, so «вт, чт» is one request. Stored as the number of the
// set (SessionInterestRequestConfiguration), so every value carries its bit explicitly and a new one may only be appended.
[Flags]
public enum SeekDays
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
