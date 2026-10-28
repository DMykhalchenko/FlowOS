// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;

namespace FlowOS.Modules.Scheduling.Domain.ValueObjects;

// DEC-229 item 4 — the format a class form opens with, by the place chosen: a hall means the class is held there (InPerson), no hall
// means nothing is held anywhere yet (Online). A default only: the format is still the author's to change until the class is created,
// and fixed after (INV-SCH-011).
public static class ClassFormatDefault
{
    public static ClassFormat ForPlace(HallId? hallId) => hallId.HasValue ? ClassFormat.InPerson : ClassFormat.Online;
}
