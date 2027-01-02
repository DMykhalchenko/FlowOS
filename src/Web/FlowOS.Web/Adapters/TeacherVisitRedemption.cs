// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Persistence;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Scheduling;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Adapters;

/// <summary>
/// #12666 (DEC-417 item 4) — a visit at a teacher's own class is drawn from the abonement of THAT teacher the student BOOKED on
/// (Booking.TeacherMembershipId, recorded at booking, never re-resolved — the abonement the student was admitted on, which is also why the
/// booking owed no price). A presence with no such booking — a walk-in, or a booking made without an abonement and paid — draws nothing.
///
/// <para>Best-effort per student, like the studio draw: nothing retries it, so a failure is logged with every id needed to
/// repair it and the other students are still drawn. Each draw runs in its own scope (ADR-0014, #12392).</para>
/// </summary>
internal sealed class TeacherVisitRedemption
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IReleaseFlagGate _flags;
    private readonly StudioTime _studioTime;
    private readonly ILogger<TeacherVisitRedemption> _logger;
    private readonly TimeProvider _time;

    public TeacherVisitRedemption(
        IServiceScopeFactory scopeFactory, IReleaseFlagGate flags, StudioTime studioTime, ILogger<TeacherVisitRedemption> logger, TimeProvider time)
    {
        _scopeFactory = scopeFactory;
        _flags = flags;
        _studioTime = studioTime;
        _logger = logger;
        _time = time;
    }

    public async Task<IReadOnlyList<FailedVisitDraw>> RedeemAsync(Guid slotId, DateTimeOffset classEndedAt, IReadOnlyList<SealedPresence> uncovered, CancellationToken cancellationToken)
    {
        var students = uncovered.Where(p => p.Subject.IsPlatformRooted).ToList();
        if (students.Count == 0 || !_flags.IsEnabled(ReleaseFlags.MembershipsTeacherSales))
            return [];

        PlatformActorId teacher;
        Dictionary<Guid, Guid> bookedOn;
        await using (var scope = _scopeFactory.CreateAsyncScope())
        {
            var slot = await scope.ServiceProvider.GetRequiredService<IScheduleSlotRepository>()
                .FindByIdAsync(new ScheduleSlotId(slotId), cancellationToken).ConfigureAwait(false);
            if (slot is null || slot.Owner.Kind != SlotOwnerKind.Practitioner)
                return [];

            teacher = new PlatformActorId(slot.Owner.Id);
            var bookings = await scope.ServiceProvider.GetRequiredService<IBookingRepository>()
                .GetBySlotIdsAsync([new FlowOS.Modules.Booking.Domain.ValueObjects.SlotId(slotId)], cancellationToken).ConfigureAwait(false);
            bookedOn = bookings
                .Where(b => b.Status == BookingStatus.Confirmed && b.SubjectKind == BookingSubjectKind.PlatformActor && b.TeacherMembershipId is not null)
                .GroupBy(b => b.SubjectId)
                .ToDictionary(g => g.Key, g => g.First().TeacherMembershipId!.Value);
        }

        var day = DateOnly.FromDateTime(_studioTime.ToDisplay(classEndedAt).Date);
        var failed = new List<FailedVisitDraw>();
        foreach (var presence in students)
        {
            if (!bookedOn.TryGetValue(presence.Subject.Opaque, out var membershipId))
                continue;

            try
            {
                await using var drawScope = _scopeFactory.CreateAsyncScope();
                await drawScope.ServiceProvider.GetRequiredService<RedeemTeacherMembershipVisitHandler>()
                    .HandleAsync(new RedeemTeacherMembershipVisitCommand(teacher, new MembershipId(membershipId), presence.AttendanceId, day), cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (DbUpdateException ex) when (ex.IsUniqueViolation())
            {
                _logger.LogInformation(
                    "Sealed teacher class {SlotId}: the visit for attendance {AttendanceId} on abonement {MembershipId} was already drawn.",
                    slotId, presence.AttendanceId, membershipId);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.Log(
                    VisitDrawRefusal.LevelOf(ex),
                    ex,
                    "Sealed teacher class {SlotId}: FAILED to draw a visit from teacher abonement {MembershipId} for attendance {AttendanceId}. "
                    + "Nothing will retry this. Manual repair required.",
                    slotId, membershipId, presence.AttendanceId);

                // #14057 — recorded on the sealed occurrence by the caller, so the teacher is told.
                failed.Add(new FailedVisitDraw(
                    presence.AttendanceId, membershipId, SealedVisitConsumptionAdapter.ReasonOf(ex), _time.GetUtcNow(), TeachersAbonement: true));
            }
        }

        return failed;
    }

    // The pick a booking records (TeacherAbonementForBooking): valid by the same rule the aggregate checks before a draw
    // (TeacherMembership.IsValidOn), so a pick is never refused for a reason known here; the soonest-ending first.
    internal static TeacherMembershipDto? Pick(IReadOnlyList<TeacherMembershipDto> held, Guid studentId, DateOnly day) =>
        held
            .Where(m => m.StudentId == studentId
                && m.Status == nameof(MembershipStatus.Active)
                && day >= DateOnly.FromDateTime(m.ValidFrom.UtcDateTime)
                && day <= DateOnly.FromDateTime(m.ValidUntil.UtcDateTime)
                && (m.IsUnlimited || m.RemainingVisits > 0))
            .OrderBy(m => m.ValidUntil)
            .ThenBy(m => m.Id)
            .FirstOrDefault();
}
