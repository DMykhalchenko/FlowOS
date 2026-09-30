// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Privacy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Domain.ValueObjects;

namespace FlowOS.Modules.CRM.Domain.Events;

public sealed record ClientReactivated(
    TenantId TenantId,
    ClientId ClientId,
    DateTimeOffset OccurredAtUtc) : ICarriesPersonalData
{
    // Describes into the same "crm.client" section as ClientInactivated, so the projection's status
    // field follows the client back instead of staying at "Inactivated".
    public void Describe(IPersonalDataWriter writer) =>
        writer.About(PersonalDataSubject.Client(TenantId, ClientId.Value), "crm.client")
              .Field("status", "Reactivated")
              .Field("occurred_at", OccurredAtUtc);
}
