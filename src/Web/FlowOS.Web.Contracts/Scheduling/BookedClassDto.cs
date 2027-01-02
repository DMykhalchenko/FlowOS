// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Booking;
using FlowOS.Web.Relationships;

namespace FlowOS.Web.Scheduling;

/// <summary>
/// #13825 — the facts of a class the person has booked, as the booked sheet (boards EventStudentBooked, BookedCancel) says them. Facts only: the words are BookedClassText's, on both hosts.
/// Nothing here is about another person: the count of the booked is null where the class hides it, and the leader is named, never identified.
/// </summary>
public sealed record BookedClassDto(
    Guid BookingId,
    Guid SlotId,
    string Title,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    // Until this moment a cancellation costs nothing: the start less the slot owner's own window.
    DateTimeOffset FreeCancelUntilUtc,
    // The booking was moved after the deadline of the class it left, so this class's own deadline returns nothing (D52-X70).
    bool MovedLate = false,
    bool IsCancelled = false,
    bool InAlarm = false,
    string SpaceName = "",
    string? HallName = null,
    // The address a person reads (with the floor or the yard) and the one a router can use; both null for a class attended online.
    string? Address = null,
    string? RoutableAddress = null,
    bool IsOnline = false,
    IReadOnlyList<string>? Conditions = null,
    string? WhatToBring = null,
    string? TeacherName = null,
    IReadOnlyList<string>? Disciplines = null,
    bool IsIndividual = false,
    int Capacity = 0,
    int? Booked = null,
    // DueKopecks is set only while something is owed; OnSiteOnly says the place takes it by hand.
    BookingPaymentFacts? Payment = null,
    bool IsTrial = false,
    bool TrialIsDiscounted = false,
    BookedClassMembership? Membership = null,
    LeaderReplacedOffer? Leader = null,
    // «Cancelled if too few book»: how many are needed and when it is decided; null when the class has no such rule.
    int? AutoCancelMin = null,
    DateTimeOffset? AutoCancelCheckUtc = null,
    EventPowerOutage? PowerOutage = null,
    // #14101 — the person's own note for the leader; null where a booking takes none, empty when none is written yet.
    string? Note = null,
    // The conversation about the class: with the space, or with the organizer of a class that has none. Null when there is nobody to write to.
    string? WriteHref = null,
    // Whether the booking is of a kind that can be moved; the time left is the reader's to check.
    bool CanMove = false,
    // No seat for another person: of a hybrid class the hall's seats, which a child would take (#14109). Said apart from Booked, which counts the online part too and may be hidden.
    bool NoSeatLeft = false,
    // #14117 — the other dates of the class's series that still have a place; null when there is none.
    IReadOnlyList<SeriesDateRow>? SeriesDates = null);

/// <summary>The membership the booking is on: the visits left after this class, of how many, and the last day.</summary>
public sealed record BookedClassMembership(int LeftAfter, int Total, DateTimeOffset ValidUntil);
