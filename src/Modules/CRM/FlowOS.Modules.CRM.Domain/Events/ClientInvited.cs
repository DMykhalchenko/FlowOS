// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Privacy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Domain.ValueObjects;

namespace FlowOS.Modules.CRM.Domain.Events;

public sealed record ClientInvited(
    TenantId TenantId,
    ClientId ClientId,
    ClientInvitationId InvitationId,
    DateTimeOffset ExpiresAt,
    DateTimeOffset OccurredAtUtc) : ICarriesPersonalData
{
    // #4618 — what this event says about the CLIENT it concerns. Whether an account sits
    // behind that client is CRM's own knowledge, resolved by a later pass, not stated here.
    public void Describe(IPersonalDataWriter writer) =>
        writer.About(PersonalDataSubject.Client(TenantId, ClientId.Value), "crm.invitation")
              .Field("invitation_id", InvitationId.Value.ToString())
              .Field("status", "Invited")
              .Field("expires_at", ExpiresAt)
              .Field("occurred_at", OccurredAtUtc);
}
