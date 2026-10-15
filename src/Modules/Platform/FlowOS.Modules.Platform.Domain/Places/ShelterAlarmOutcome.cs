// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Places;

// The rule of the space for an air alarm — the three values of D16-S4 «Під час тривоги» (DEC-359).
// Persisted by NAME (the stored shape is a string), so reordering is safe; a new value goes at the end.
public enum ShelterAlarmOutcome
{
    // «Пауза й укриття» — the default: go to the shelter, continue after the all-clear.
    PauseAndShelter = 1,

    // «Продовжуємо на місці» — the premises are themselves safe, the class is not interrupted.
    ContinueOnSite = 2,

    // «Скасовуємо».
    Cancel = 3,
}
