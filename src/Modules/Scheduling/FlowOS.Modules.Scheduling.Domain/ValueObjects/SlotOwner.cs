// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Scheduling.Domain.ValueObjects;

// DEC-094 rule 1: the owner of the event takes the payment, and the owner is NOT the venue. A slot's
// TenantId answers WHERE the class happens and is the isolation boundary; this answers WHO it belongs to.
// Under hoteling those are different parties, so they are different fields — a studio-owned slot merely
// happens to agree on both.
//
// It carries an opaque (Kind, Guid), never a foreign key: a practitioner is a platform actor with no
// tenant (DEC-011 (only its InstructorAssignment part is DEC-031's)), so a Scheduling row cannot hold an FK to them without joining across a context
// boundary this module must not cross. Structurally identical to
// Platform.Domain.Subscriptions.SubscriptionSubject, and deliberately so — rule 7 says the entitlement
// gate reads the EVENT OWNER's subscription, so a later slice of #4542 maps one onto the other. It is
// defined locally rather than shared for the same reason Attendance keeps its own TrustSubjectRef: a
// Scheduling → Platform project reference would break the module boundary the architecture tests enforce.
public readonly record struct SlotOwner(SlotOwnerKind Kind, Guid Id)
{
    public static SlotOwner Studio(TenantId tenantId) => new(SlotOwnerKind.Studio, tenantId.Value);

    public static SlotOwner Practitioner(PlatformActorId actorId) => new(SlotOwnerKind.Practitioner, actorId.Value);

    // Guid.Empty is what a default(SlotOwner) reads as — i.e. a slot nobody owns. The aggregates refuse
    // it at construction so that state is unreachable rather than merely unlikely.
    public bool IsUnowned => Id == Guid.Empty;

    // A STUDIO owner can only be the studio the class happens in. The two fields are deliberately
    // independent — that is the whole point of DEC-094 — but they are not independent in this one
    // direction: SlotOwner.Studio(otherTenant) would name a venue that is not hosting the class as the
    // party who takes its money, and nothing downstream could tell that from a legitimate value.
    // A PRACTITIONER owner is unconstrained by design: a platform actor has no tenant (DEC-011), and
    // being owned by someone outside the venue is exactly what hoteling means.
    // DEC-109 — tenantId is now nullable (a venue-less slot has none). A Studio-kind owner can never be
    // coherent with no tenant at all (there is no venue to be that studio's own); ScheduleSlot's own
    // create-time invariant already refuses that combination before this is reached, so this stays a
    // pure predicate, not the only gate.
    public bool IsCoherentWith(TenantId? tenantId) =>
        Kind != SlotOwnerKind.Studio || (tenantId.HasValue && Id == tenantId.Value.Value);
}
