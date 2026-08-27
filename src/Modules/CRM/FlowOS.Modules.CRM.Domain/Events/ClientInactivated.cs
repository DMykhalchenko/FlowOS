// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Privacy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Domain.ValueObjects;

namespace FlowOS.Modules.CRM.Domain.Events;

public sealed record ClientInactivated(
    TenantId TenantId,
    ClientId ClientId,
    DateTimeOffset OccurredAtUtc) : ICarriesPersonalData
{
    // #4618 — what this event says about the CLIENT it concerns. Whether an account sits
    // behind that client is CRM's own knowledge, resolved by a later pass, not stated here.
    public void Describe(IPersonalDataWriter writer) =>
        writer.About(PersonalDataSubject.Client(TenantId, ClientId.Value), "crm.client")
              .Field("status", "Inactivated")
              .Field("occurred_at", OccurredAtUtc);
}
