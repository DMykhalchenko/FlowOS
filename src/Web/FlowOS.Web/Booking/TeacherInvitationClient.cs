// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Booking;

public enum InvitableClassState
{
    Free = 0,
    AlreadyBooked = 1,
    AlreadyInvited = 2,
    Full = 3,
}

// DEC-394 (#9279; boards StudentEnrolClass, MyStudentCardInvited) — what the TEACHER sees of inviting a student to a class of their own. A class the person already holds a seat in,
// is already invited to, or that has no seat left stays in the list with its reason (board: muted, never hidden).
public sealed record InvitableClass(Guid SlotId, string Title, DateTimeOffset StartUtc, int FreeSeats, int Capacity, InvitableClassState State, DateTimeOffset? InvitedUntilUtc);

public sealed record OpenInvitationView(Guid BookingId, string ClassTitle, DateTimeOffset StartUtc, DateTimeOffset ExpiresAtUtc);

public interface ITeacherInvitationClient
{
    Task<IReadOnlyList<InvitableClass>> GetClassChoicesAsync(PlatformActorId teacher, PlatformActorId student, CancellationToken cancellationToken);

    Task<IReadOnlyList<OpenInvitationView>> GetOpenInvitationsAsync(PlatformActorId teacher, PlatformActorId student, CancellationToken cancellationToken);

    Task InviteAsync(PlatformActorId teacher, PlatformActorId student, Guid slotId, CancellationToken cancellationToken);
}

// ADR-0014: one child scope per operation. The class's facts belong to Scheduling and Booking must not see them, so they are composed here and handed to the Booking command.
public sealed class TeacherInvitationClient : ITeacherInvitationClient
{
    // The student answers until this long before the class (DEC-394 item 6, as a rescheduling is asked); a class closer than that is not offered.
    public static readonly TimeSpan AnswerLeadTime = TimeSpan.FromHours(24);

    private static readonly TimeSpan Horizon = TimeSpan.FromDays(60);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _time;

    public TeacherInvitationClient(IServiceScopeFactory scopeFactory, TimeProvider time)
    {
        _scopeFactory = scopeFactory;
        _time = time;
    }

    public async Task<IReadOnlyList<InvitableClass>> GetClassChoicesAsync(PlatformActorId teacher, PlatformActorId student, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var now = _time.GetUtcNow();

        var slots = await OwnedOpenClassesAsync(sp, teacher, now, cancellationToken).ConfigureAwait(false);
        if (slots.Count == 0)
            return [];

        var bookings = sp.GetRequiredService<IBookingRepository>();
        var slotIds = slots.Select(s => new SlotId(s.Id.Value)).ToList();
        var confirmed = await bookings.CountConfirmedForSlotsAsync(slotIds, cancellationToken).ConfigureAwait(false);
        var held = await bookings.CountHeldInvitationsForSlotsAsync(slotIds, now, cancellationToken).ConfigureAwait(false);
        var theirs = (await bookings.FindByActorSubjectAsync(student, cancellationToken).ConfigureAwait(false))
            .Where(b => b.Status != BookingStatus.Cancelled)
            .GroupBy(b => b.SlotId)
            .ToDictionary(g => g.Key, g => g.ToList());

        return [.. slots.Select(slot =>
        {
            var id = new SlotId(slot.Id.Value);
            var capacity = slot.Capacity ?? 0;
            var free = Math.Max(0, capacity - (confirmed.TryGetValue(id, out var c) ? c : 0) - (held.TryGetValue(id, out var h) ? h : 0));
            theirs.TryGetValue(id, out var mine);
            var open = mine?.FirstOrDefault(b => b.IsOpenInvitation && b.InviteExpiresAtUtc > now);

            var state = mine is { Count: > 0 } && open is null ? InvitableClassState.AlreadyBooked
                : open is not null ? InvitableClassState.AlreadyInvited
                : free == 0 ? InvitableClassState.Full
                : InvitableClassState.Free;
            return new InvitableClass(slot.Id.Value, slot.Title, slot.ScheduledRange.StartUtc, free, capacity, state, open?.InviteExpiresAtUtc);
        })];
    }

    public async Task<IReadOnlyList<OpenInvitationView>> GetOpenInvitationsAsync(PlatformActorId teacher, PlatformActorId student, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var open = await sp.GetRequiredService<IBookingRepository>().GetOpenInvitationsByTeacherAsync(teacher, student, _time.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        if (open.Count == 0)
            return [];

        var slots = sp.GetRequiredService<IScheduleSlotRepository>();
        var views = new List<OpenInvitationView>();
        foreach (var invitation in open)
        {
            var slot = await slots.FindByIdAsync(new ScheduleSlotId(invitation.SlotId.Value), cancellationToken).ConfigureAwait(false);
            if (slot is not null && invitation.InviteExpiresAtUtc is { } expires)
                views.Add(new OpenInvitationView(invitation.Id.Value, slot.Title, slot.ScheduledRange.StartUtc, expires));
        }

        return [.. views.OrderBy(v => v.StartUtc)];
    }

    public async Task InviteAsync(PlatformActorId teacher, PlatformActorId student, Guid slotId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var slot = await sp.GetRequiredService<IScheduleSlotRepository>().FindByIdAsync(new ScheduleSlotId(slotId), cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("booking.invitation_requires_own_class");

        var ownedByTeacher = slot.Owner.Kind == SlotOwnerKind.Practitioner && slot.Owner.Id == teacher.Value;
        var studentLeads = await sp.GetRequiredService<IsActorSlotInstructorHandler>()
            .HandleAsync(new IsActorSlotInstructorQuery(slot.Id, student), cancellationToken).ConfigureAwait(false);
        var start = slot.ScheduledRange.StartUtc;

        await sp.GetRequiredService<InviteStudentToClassHandler>().HandleAsync(
            new InviteStudentToClassCommand(
                teacher, student, BookingRouteSelector.For(slot).TenantOfPlace, new SlotId(slot.Id.Value), slot.Capacity ?? 0,
                SlotOwnerIsTeacher: ownedByTeacher, StudentIsSlotInstructor: studentLeads,
                SlotStatusIsBookingOpen: slot.Status == ScheduleSlotStatus.BookingOpen, SlotStartUtc: start, ExpiresAtUtc: start - AnswerLeadTime),
            cancellationToken).ConfigureAwait(false);
    }

    // The teacher's own classes (SlotOwner = the teacher, DEC-276 G2) open for booking, far enough ahead to leave the student a day to answer. A studio's class the teacher merely leads is not
    // here, and neither is a class in a hall while the owner's route is off (ActorSlotBooker.CanBook).
    private async Task<IReadOnlyList<ScheduleSlot>> OwnedOpenClassesAsync(IServiceProvider sp, PlatformActorId teacher, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var booker = sp.GetRequiredService<ActorSlotBooker>();
        var window = await sp.GetRequiredService<IScheduleSlotRepository>().GetOwnedOrLedInWindowAsync(teacher, [], now + AnswerLeadTime, now + Horizon, cancellationToken).ConfigureAwait(false);

        return [.. window
            .Where(s => s.Owner.Kind == SlotOwnerKind.Practitioner && s.Owner.Id == teacher.Value
                && s.Status == ScheduleSlotStatus.BookingOpen && s.ScheduledRange.StartUtc > now + AnswerLeadTime && booker.CanBook(s))
            .OrderBy(s => s.ScheduledRange.StartUtc)];
    }
}
