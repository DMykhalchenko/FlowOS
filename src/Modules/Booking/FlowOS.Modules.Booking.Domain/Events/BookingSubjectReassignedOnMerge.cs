// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Domain.Events;

// #6092, DEC-137 §4/§6 — this module's step of the orchestrated account merge (#5975): a venue-less
// (PlatformActor-subject) booking's Subject moves onto the survivor. Client-subject bookings are
// untouched — their person reference is the CRM Client's own LinkedActorId, re-pointed by #6091, not
// this Booking row's ClientId, which never changes.
public sealed record BookingSubjectReassignedOnMerge(
    BookingId BookingId,
    PlatformActorId SurvivorActorId,
    PlatformActorId RetiredActorId,
    DateTimeOffset OccurredAtUtc);
