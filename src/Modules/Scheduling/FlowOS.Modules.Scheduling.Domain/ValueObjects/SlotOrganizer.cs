// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Scheduling.Domain.ValueObjects;

// DEC-249 item 6 — the organiser of a slot, as the teacher chose it (D21-O2). Like SlotOwner it carries an
// opaque (Kind, Guid) and never a foreign key: Self holds a practitioner's PlatformActorId (a platform actor
// has no tenant, DEC-011); OwnSpace and HostStudio hold a studio's TenantId. Defined locally rather than
// shared, for the same module-boundary reason SlotOwner is (a Scheduling → Platform/Practitioner project
// reference would break the boundary the architecture tests enforce).
//
// The organiser decides who takes the payment (DEC-094 item 1) and whose Pro limits apply (DEC-094 item 7,
// DEC-221, DEC-231) — i.e. it IS the owner, via ResolveOwner. It is stored next to SlotOwner, not instead of
// it, because OwnSpace and HostStudio both resolve to the same Studio owner yet are different facts (only one
// is a hosting request, DEC-249 D21-K1).
public readonly record struct SlotOrganizer(SlotOrganizerKind Kind, Guid Id)
{
    public static SlotOrganizer Self(PlatformActorId actor) => new(SlotOrganizerKind.Self, actor.Value);

    public static SlotOrganizer OwnSpace(TenantId tenant) => new(SlotOrganizerKind.OwnSpace, tenant.Value);

    public static SlotOrganizer HostStudio(TenantId tenant) => new(SlotOrganizerKind.HostStudio, tenant.Value);

    // Guid.Empty is what default(SlotOrganizer) reads as — a slot whose organiser was never chosen. The
    // aggregate refuses it at construction so that state is unreachable, mirroring SlotOwner.IsUnowned.
    public bool IsUnassigned => Id == Guid.Empty;

    // The whole point of DEC-094 rules 1/7: the organiser is the owner / payment recipient / entitlement
    // subject. Self → the practitioner; OwnSpace / HostStudio → the studio. The owner VO cannot distinguish
    // OwnSpace from HostStudio — that is why both persist (see the type comment).
    public SlotOwner ResolveOwner() => Kind switch
    {
        SlotOrganizerKind.Self => SlotOwner.Practitioner(new PlatformActorId(Id)),
        SlotOrganizerKind.OwnSpace => SlotOwner.Studio(new TenantId(Id)),
        SlotOrganizerKind.HostStudio => SlotOwner.Studio(new TenantId(Id)),
        _ => throw new InvalidOperationException("schedule.slot_organiser_required"),
    };
}
