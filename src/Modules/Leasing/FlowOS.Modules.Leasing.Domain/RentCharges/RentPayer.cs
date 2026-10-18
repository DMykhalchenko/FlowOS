// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Leasing.Domain.RentCharges;

// The party who OWES the rent (DEC-096). The charge is ITenantOwned on the LANDLORD — the studio whose
// hall it is, and the party owed — so this answers the other half: who pays.
//
// An opaque (Kind, Guid), never a foreign key, for the reason SlotOwner, ConnectionOwner and
// SubscriptionSubject already give: a practitioner is a platform actor with no tenant (DEC-011 (only its InstructorAssignment part is DEC-031's)), so a
// tenant-scoped row cannot point at one without crossing a context boundary. The same shape a fourth
// time is deliberate — DEC-094's rules read one subject across modules, so they must be mappable onto
// one another.
public readonly record struct RentPayer(RentPayerKind Kind, Guid Id)
{
    public static RentPayer Studio(TenantId tenantId) => new(RentPayerKind.Studio, tenantId.Value);

    public static RentPayer Practitioner(PlatformActorId actorId) => new(RentPayerKind.Practitioner, actorId.Value);

    // What default(RentPayer) reads as — a charge nobody owes. Refused at construction so the state is
    // unreachable rather than merely unlikely.
    public bool IsUnowned => Id == Guid.Empty;

    // A studio does not rent its own hall from itself. The landlord tenant and a Studio payer naming
    // that same tenant is not a stricter reading of hoteling — it is a row that asserts nothing, and
    // nothing downstream could tell it from a real inter-studio rental. A PRACTITIONER payer is
    // unconstrained by design: being owed by someone outside the venue is what hoteling means.
    public bool IsCoherentWith(TenantId landlordTenantId) =>
        Kind != RentPayerKind.Studio || Id != landlordTenantId.Value;
}
