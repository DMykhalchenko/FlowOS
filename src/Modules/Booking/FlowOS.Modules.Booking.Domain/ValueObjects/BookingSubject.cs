// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Booking.Domain.ValueObjects;

// DEC-119 — extends Booking with a discriminated subject instead of a second, parallel venue-less
// booking aggregate. Carries an opaque (Kind, Guid), never a foreign key: a platform actor has no
// tenant (DEC-011 (only its InstructorAssignment part is DEC-031's)), so this module cannot hold an FK to one without joining across a context boundary
// the architecture tests enforce. Structurally the same shape as Scheduling's SlotOwner,
// Platform's SubscriptionSubject, Payments' ConnectionOwner and BuildingBlocks' own
// PersonalDataSubject, deliberately — the same subject-can-be-tenant-or-platform-actor shape shows up
// wherever a tenant-scoped aggregate needs a venue-less/hoteling counterpart.
//
// Unlike SlotOwner and TenantId on ScheduleSlot (two INDEPENDENT axes — a practitioner can already own
// a slot inside a studio's hall), a Booking's Subject and its TenantId are the SAME axis: this
// feature's scope has no tenant-scoped PlatformActor booking and no venue-less Client booking, so
// Subject.Kind == PlatformActor if and only if the booking has no tenant. Booking.cs enforces that
// coherence at construction; this type stays a pure carrier.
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
}
