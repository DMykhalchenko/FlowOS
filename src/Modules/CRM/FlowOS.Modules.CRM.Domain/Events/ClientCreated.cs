// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Privacy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Domain.ValueObjects;

namespace FlowOS.Modules.CRM.Domain.Events;

public sealed record ClientCreated(
    TenantId TenantId,
    ClientId ClientId,
    string FirstName,
    string LastName,
    string? Email,
    DateTimeOffset OccurredAtUtc) : ICarriesPersonalData
{
    // #4618 — the event says what personal data it carries and whose, so that no projector anywhere
    // has to know what a ClientCreated looks like. The subject is the CLIENT, not an account: this
    // module knows which client it created and nothing about whether a person signed in behind it.
    public void Describe(IPersonalDataWriter writer) =>
        writer.About(PersonalDataSubject.Client(TenantId, ClientId.Value), "crm.client")
              .Field("first_name", FirstName)
              .Field("last_name", LastName)
              .Field("email", Email)
              .Field("created_at", OccurredAtUtc);
}
