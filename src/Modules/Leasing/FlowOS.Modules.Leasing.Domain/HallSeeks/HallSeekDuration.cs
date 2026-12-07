// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Leasing.Domain.HallSeeks;

// «На скільки» (D52-X63b): the chips of the board. The value IS the minutes and is stored as that number, so a value is never renumbered.
public enum HallSeekDuration
{
    OneHour = 60,
    OneAndHalfHours = 90,
    TwoHours = 120,
}
