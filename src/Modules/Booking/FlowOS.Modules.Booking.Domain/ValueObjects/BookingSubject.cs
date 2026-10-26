// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Privacy;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Booking.Domain.ValueObjects;

// DEC-119 — extends Booking with a discriminated subject instead of a second, parallel venue-less
// booking aggregate. Carries an opaque (Kind, Guid), never a foreign key: a platform actor has no
// tenant (DEC-011 (only its InstructorAssignment part is DEC-031's)), so this module cannot hold an FK to one without joining across a context boundary
// the architecture tests enforce. Structurally the same shape as Scheduling's SlotOwner,
// Platform's SubscriptionSubject, Payments' ConnectionOwner and BuildingBlocks' own
// PersonalDataSubject, deliberately — the same subject-can-be-tenant-or-platform-actor shape shows up
// wherever a tenant-scoped aggregate needs a venue-less/hoteling counterpart.
//
// DEC-119 first made a Booking's Subject and its TenantId the SAME axis (Subject.Kind == PlatformActor
// iff no tenant); DEC-276 items 2–4 (#7480) relax that to two implications, aligning Booking with the
// INDEPENDENT axes SlotOwner and TenantId already have on ScheduleSlot (a practitioner can own a slot
// inside a studio's leased hall): a Client subject always has a tenant, but a PlatformActor subject may
// now carry the tenant of the PLACE when the slot is a practitioner's. Booking.cs enforces that coherence
// at construction (the Client-has-a-tenant half in its constructor, the practitioner-owned half in
// CreateForActorOnTenantSlot); this type stays a pure carrier.
public readonly record struct BookingSubject(BookingSubjectKind Kind, Guid Id)
{
    public static BookingSubject OfClient(ClientId clientId) => new(BookingSubjectKind.Client, clientId.Value);

    public static BookingSubject OfActor(PlatformActorId actorId) => new(BookingSubjectKind.PlatformActor, actorId.Value);

    public ClientId AsClientId() => Kind == BookingSubjectKind.Client
        ? new ClientId(Id)
        : throw new InvalidOperationException("booking.client_id_not_applicable_for_platform_subject");

    public PlatformActorId AsPlatformActorId() => Kind == BookingSubjectKind.PlatformActor
        ? PlatformActorId.From(Id)
        : throw new InvalidOperationException("booking.platform_actor_id_not_applicable_for_client_subject");

    // Whose personal data a booking's events describe is decided by the SUBJECT, never by whether a tenant is present:
    // a practitioner's class in a rented hall (#7480) carries the hall's tenant AND the student's PlatformActor, and
    // keying it by tenant would file the person as a studio Client of a hall that holds no CRM record for them.
    public PersonalDataSubject ToPersonalDataSubject(TenantId? tenantOfPlace) => Kind == BookingSubjectKind.Client
        ? PersonalDataSubject.Client(tenantOfPlace ?? throw new InvalidOperationException("booking.client_subject_requires_tenant"), Id)
        : PersonalDataSubject.Actor(AsPlatformActorId());
}
