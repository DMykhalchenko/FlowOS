// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Privacy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Domain.ValueObjects;

namespace FlowOS.Modules.CRM.Domain.Events;

public sealed record ClientUnblocked(
    TenantId TenantId,
    ClientId ClientId,
    DateTimeOffset OccurredAtUtc) : ICarriesPersonalData
{
    // Same "crm.client" section as ClientInactivated/ClientReactivated, so the projection's status field
    // follows the client through a block and back.
    public void Describe(IPersonalDataWriter writer) =>
        writer.About(PersonalDataSubject.Client(TenantId, ClientId.Value), "crm.client")
              .Field("status", "Unblocked")
              .Field("occurred_at", OccurredAtUtc);
}
