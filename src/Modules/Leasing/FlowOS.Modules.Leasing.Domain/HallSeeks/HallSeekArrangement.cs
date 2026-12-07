// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Leasing.Domain.HallSeeks;

// «Разово чи регулярно» (D52-X63b). Persisted as a STRING, whose numbers carry no storage meaning.
public enum HallSeekArrangement
{
    OneOff = 1,
    Regular = 2,
}
