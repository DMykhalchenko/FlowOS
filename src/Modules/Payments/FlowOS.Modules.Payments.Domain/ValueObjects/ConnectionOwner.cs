// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Payments.Domain.ValueObjects;

// The party a payment provider connection belongs to (DEC-095/ADR-0019). DEC-094 rule 6: each event
// owner connects their OWN provider. Before #4545 this aggregate was ITenantOwned with a non-nullable
// TenantId, so a practitioner-owned connection was not merely unbuilt — it was inexpressible, and
// #4544 (route a booking's money to the event owner) had nothing to route to.
//
// An opaque (Kind, Id), never a foreign key: a practitioner is a platform actor with no tenant
// (DEC-011 (only its InstructorAssignment part is DEC-031's)), so a Payments row cannot point at one without joining across a context boundary.
// Structurally identical to Platform's SubscriptionSubject and Scheduling's SlotOwner — the same shape
// three times, deliberately: DEC-094 rule 7 reads the event owner's SUBSCRIPTION while rule 1 pays the
// event owner's CONNECTION, so those three must be mappable onto one another.
public readonly record struct ConnectionOwner(ConnectionOwnerKind Kind, Guid Id)
{
    public static ConnectionOwner Studio(TenantId tenantId) => new(ConnectionOwnerKind.Studio, tenantId.Value);

    public static ConnectionOwner Practitioner(PlatformActorId actorId) => new(ConnectionOwnerKind.Practitioner, actorId.Value);

    // What default(ConnectionOwner) reads as — a connection nobody owns. Refused at construction so the
    // state is unreachable rather than merely unlikely.
    public bool IsUnowned => Id == Guid.Empty;

    // Convenience for the many read paths that still work in tenant terms: a studio-owned connection's
    // TenantId, or null when a practitioner owns it. Deliberately NOT a general accessor called
    // TenantId — a caller that silently treats a practitioner's connection as tenant-less is the bug
    // this change removes, and it should have to say what it means by asking for the studio.
    public TenantId? AsStudioTenantId => Kind == ConnectionOwnerKind.Studio ? new TenantId(Id) : null;
}
