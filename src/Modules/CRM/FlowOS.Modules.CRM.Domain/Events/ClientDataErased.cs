// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Privacy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Domain.ValueObjects;

namespace FlowOS.Modules.CRM.Domain.Events;

public sealed record ClientDataErased(
    TenantId TenantId,
    ClientId ClientId,
    DateTimeOffset OccurredAtUtc) : IErasesPersonalData
{
    // #4618 — Client.Erase() scrubs this aggregate's own fields, and the personal-data projection
    // holds a SECOND copy of them that the scrub does not reach. Saying so here is what closes that:
    // the erasure instruction is written in this very transaction, and a sweep removes the records.
    //
    // Not ICarriesPersonalData, deliberately. Describing ADDS a record; this has to remove several,
    // and an event that did both would be recording the data it was asked to destroy.
    public PersonalDataSubject ErasedSubject => PersonalDataSubject.Client(TenantId, ClientId.Value);
}
