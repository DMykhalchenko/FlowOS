// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Places;

// What the space does with a class when an air alarm sounds (D48-A3, DEC-359). Persisted by NAME
// (the stored shape is a string), so reordering is safe; a new value is still added at the end.
public enum ShelterAlarmOutcome
{
    ContinueInShelter = 1,
    PauseUntilAllClear = 2,
    Cancelled = 3,
}
