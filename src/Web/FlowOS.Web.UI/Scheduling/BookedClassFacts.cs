// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Booking;
using FlowOS.Web.Geo;
using FlowOS.Web.Memberships;
using FlowOS.Web.Payments;

namespace FlowOS.Web.Scheduling;

// #13825 — the one mapping from the event detail to the facts of a booked class. The web's sheet and the first-party API both read it, so the app cannot be told something else.
public static class BookedClassFacts
{
    public static BookedClassDto From(
        EventDetailViewModel model, Guid bookingId, BookingPaymentState? payment, bool attendsOnline, bool movedLate, (bool IsTrial, bool IsDiscounted) trial,
        bool countVisible, BookedMembershipView? membership, LeaderReplacedOffer? leader, bool autoCancelEnabled, string? note = null, string? writeHref = null, bool canMove = false)
    {
        var online = model.IsOnline || (model.IsHybrid && attendsOnline);
        var autoCancel = autoCancelEnabled && model is { PriceKopecks: > 0, Status: not "Cancelled", AutoCancelMin: not null, AutoCancelCheckUtc: not null };
        return new BookedClassDto(
            bookingId, model.SlotId, model.Title, model.StartUtc, model.EndUtc, model.StartUtc - model.CancellationWindow, movedLate,
            IsCancelled: model.Status == "Cancelled",
            InAlarm: model.Status == nameof(FlowOS.Modules.Scheduling.Domain.Entities.ScheduleSlotStatus.Alarm),
            model.StudioName, model.HallName,
            online ? null : AddressOf(model), online ? null : RoutableAddressOf(model), online,
            model.ConditionBadges, model.WhatToBring,
            string.IsNullOrWhiteSpace(model.InstructorDisplayName) ? null : model.InstructorDisplayName,
            model.Disciplines, model.IsIndividual, model.Capacity, countVisible ? model.Booked : null,
            payment is null ? null : PaymentOf(payment),
            trial.IsTrial && model.PriceKopecks > 0, trial.IsDiscounted,
            membership is null ? null : new BookedClassMembership(membership.LeftAfter, membership.Total, membership.ValidUntil),
            leader,
            autoCancel ? model.AutoCancelMin : null, autoCancel ? model.AutoCancelCheckUtc : null,
            online ? null : model.PowerOutage, note, writeHref, canMove,
            NoSeatLeft: model.Capacity > 0 && (model.IsHybrid ? model.HallBooked : model.Booked) >= model.Capacity);
    }

    // «Написати» opens a conversation. For a class in a space it is written to the SPACE (#10305, D24-A0-2): a person-to-person write rests on a
    // TeacherStudentEdge, which a booking does not create, so a link to the teacher would answer «not found» to a student who only booked. The booking made them a
    // client of the space, which that write rests on. An event with no space is written to its ORGANIZER (owner, 2026-11-13), the person who owns it.
    // Null when that person has no account to write to, or is the viewer.
    public static string? WriteHref(EventDetailViewModel model, Guid? viewer)
    {
        var to = model.TenantId is null ? model.OwnerActorId ?? model.InstructorActorId : model.InstructorActorId ?? model.OwnerActorId;
        return to is not { } person || person == viewer ? null
            : model.TenantId is { } space ? $"/me/messages/c/new?space={space}"
            : $"/me/messages/c/new?with={person}";
    }

    // «вул. Сагайдачного, 12, Київ · 2 поверх»; a venue-less event has its typed place instead.
    public static string? AddressOf(EventDetailViewModel model) =>
        SpaceAddress.Line(model.StreetAddress, model.AddressLocality, model.AddressNote) ?? Typed(model);

    // What a router or a map search can use: the same address WITHOUT the floor or the yard — a clarification is for a person walking in, not for a geocoder.
    public static string? RoutableAddressOf(EventDetailViewModel model) =>
        SpaceAddress.Line(model.StreetAddress, model.AddressLocality, null) ?? Typed(model);

    private static string? Typed(EventDetailViewModel model) => string.IsNullOrWhiteSpace(model.Location) ? null : model.Location;

    // Owed online while the checkout may still be opened; owed at the place while the space takes money only there. Anything else owes nothing on this sheet.
    private static BookingPaymentFacts PaymentOf(BookingPaymentState payment)
    {
        var due = payment.OrderAmountDueKopecks ?? payment.PriceKopecks;
        var onSite = payment is { Flow: BookingPayFlow.StudioOnly, HasOutstandingDebt: true } && due > 0;
        return new BookingPaymentFacts(payment.Mark, payment.OwesPayment || onSite ? due : null, payment.PayByUtc, onSite);
    }
}
