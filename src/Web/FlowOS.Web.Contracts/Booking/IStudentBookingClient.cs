// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Components.Shared;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Booking;

public sealed record EnrichedBookingDto(
    Guid BookingId,
    Guid TenantId,
    string TenantName,
    Guid SlotId,
    string SlotTitle,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    string Status,
    DateTimeOffset? ConfirmedAtUtc,
    DateTimeOffset? CancelledAtUtc,
    string? CancellationReasonCode,
    // #5565 — a student's own «Актуальне» rows carried neither the instructor's name nor their face:
    // this client never resolved the slot's instructor at all. Null when the slot has no instructor or
    // the instructor record is not linked to an actor.
    string InstructorDisplayName = "",
    Guid? InstructorActorId = null,
    // #5622 — non-null iff this booking's seat was drawn from a MembershipPlan (Booking.MembershipId).
    Guid? MembershipId = null,
    // #6767 — the slot is a one-to-one session; the student's own row says so.
    bool IsIndividual = false,
    // #8134 — the slot's own facts the one-line class row reads, off the ScheduleSlot this client already loads: its format name, when a moved class was first
    // announced (#7307), when a paused one goes on (#7309), and whether the CLASS (not the booking) was cancelled.
    string Format = "InPerson",
    DateTimeOffset? OriginalStart = null,
    DateTimeOffset? ResumeAtUtc = null,
    bool SlotCancelled = false,
    // #8762 — the CLASS is in an alarm now; the strip of board ActualAlarm reads it.
    bool SlotInAlarm = false,
    // #8762 (answer 13) — the studio's street address and city as one line, the destination of «Маршрут»; null when the studio has not given one.
    string? StudioAddress = null,
    // DEC-255 D21-S6 (#7432) — the class's leader is not the one it was made with: the person's row says «Ім'я · заміна».
    bool LeaderReplaced = false,
    // D49-D8 (#7669): the class's discipline slug and, for a class of two, the other one — the calendar's two dots and the discipline filter.
    string? Discipline = null,
    string? SecondDiscipline = null,
    // #13817 — what the person still owes for this booking. Filled by GET /api/me/bookings for the app; on the web the feed reads it from Payments itself, so null here means «not asked».
    BookingPaymentFacts? Payment = null);

/// <summary>#13817 — the payment state of one booking, as the class row draws it.</summary>
public sealed record BookingPaymentFacts(BookingPaymentMark Mark, long? DueKopecks = null, DateTimeOffset? PayByUtc = null, bool OnSiteOnly = false);

/// <summary>#13667 — a class booked for a child of a shared membership the viewer owns: the child has no account, so only the owner can see it.</summary>
public sealed record ChildBookingDto(EnrichedBookingDto Booking, string ChildName);

public interface IStudentBookingClient
{
    // #13667 / DEC-451 — the classes not yet over that are booked for a child on the viewer's own membership. A default member answering «none», so a double that never reads it needs no change.
    Task<IReadOnlyList<ChildBookingDto>> GetChildBookingsAsync(PlatformActorId actorId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ChildBookingDto>>([]);

    // Cross-tenant by design (#2017) — a student's bookings span studios (mirrors the
    // student feed, DEC-031/033). Keyed by the student's ACTOR: #2965 — a booking is stored under the
    // per-tenant CRM client id (ResolveOrCreateLinkedClient), NOT the actor id, so this resolves the
    // actor to every CRM client they are (one per studio) and unions their bookings. Querying by the raw
    // actor id — the old contract — matched nothing, so a student's own booking was invisible in «Актуальне».
    Task<IReadOnlyList<EnrichedBookingDto>> GetUpcomingBookingsAsync(
        PlatformActorId actorId, CancellationToken cancellationToken);

    Task<IReadOnlyList<EnrichedBookingDto>> GetBookingHistoryAsync(
        PlatformActorId actorId, CancellationToken cancellationToken);

    // #7543 (DEC-299) — has this person ever booked a class, in any studio? The install sheet is offered after the first booking, never at the first sign-in. A default member
    // answering «no», so a double that never reads it needs no change; the real client answers from the same cross-tenant read the feed uses.
    Task<bool> HasBookedAsync(PlatformActorId actorId, CancellationToken cancellationToken) => Task.FromResult(false);

    // #6547 — StudentDetail's «Заняття разом» region (the teacher's own history with THIS student).
    // Booking has no concept of "teacher" at all (it knows SlotId + BookingSubject, tenant-scoped), so
    // there is no Booking-module query to add here — this reuses EnrichAsync's existing cross-tenant
    // client/instructor join (already resolves every booking's InstructorActorId, #5565) and filters by
    // it. Confirmed + past only: a cancelled booking never became a class the two of them shared.
    Task<IReadOnlyList<EnrichedBookingDto>> GetBookingHistoryWithTeacherAsync(
        PlatformActorId studentActorId, PlatformActorId teacherActorId, CancellationToken cancellationToken);
}
