// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Adapters;

/// <summary>
/// #12666 (DEC-417 item 4) — a visit at a teacher's own class, with no studio membership behind it, is drawn from the student's
/// abonement of THAT teacher. The abonement is found by the class owner, so a studio's membership or another teacher's
/// abonement is never drawn. A booking records no teacher abonement, so the one drawn is the valid one that expires soonest —
/// the rule studios already draw by (default stated on #12666; the owner may change it).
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

    public TeacherVisitRedemption(
        IServiceScopeFactory scopeFactory, IReleaseFlagGate flags, StudioTime studioTime, ILogger<TeacherVisitRedemption> logger)
    {
        _scopeFactory = scopeFactory;
        _flags = flags;
        _studioTime = studioTime;
        _logger = logger;
    }

    public async Task RedeemAsync(Guid slotId, DateTimeOffset classEndedAt, IReadOnlyList<SealedPresence> uncovered, CancellationToken cancellationToken)
    {
        var students = uncovered.Where(p => p.Subject.IsPlatformRooted).ToList();
        if (students.Count == 0 || !_flags.IsEnabled(ReleaseFlags.MembershipsTeacherSales))
            return;

        PlatformActorId teacher;
        IReadOnlyList<TeacherMembershipDto> held;
        await using (var scope = _scopeFactory.CreateAsyncScope())
        {
            var slot = await scope.ServiceProvider.GetRequiredService<IScheduleSlotRepository>()
                .FindByIdAsync(new ScheduleSlotId(slotId), cancellationToken).ConfigureAwait(false);
            if (slot is null || slot.Owner.Kind != SlotOwnerKind.Practitioner)
                return;

            teacher = new PlatformActorId(slot.Owner.Id);
            held = await scope.ServiceProvider.GetRequiredService<GetTeacherMembershipsForStudentsHandler>()
                .HandleAsync(
                    new GetTeacherMembershipsForStudentsQuery(teacher, students.Select(p => new PlatformActorId(p.Subject.Opaque)).Distinct().ToList()),
                    cancellationToken)
                .ConfigureAwait(false);
        }

        var day = DateOnly.FromDateTime(_studioTime.ToDisplay(classEndedAt).Date);
        foreach (var presence in students)
        {
            if (Pick(held, presence.Subject.Opaque, day) is not { } membership)
                continue;

            try
            {
                await using var drawScope = _scopeFactory.CreateAsyncScope();
                await drawScope.ServiceProvider.GetRequiredService<RedeemTeacherMembershipVisitHandler>()
                    .HandleAsync(new RedeemTeacherMembershipVisitCommand(teacher, new MembershipId(membership.Id), presence.AttendanceId, day), cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(
                    ex,
                    "Sealed teacher class {SlotId}: FAILED to draw a visit from teacher abonement {MembershipId} for attendance {AttendanceId}. "
                    + "Nothing will retry this. Manual repair required.",
                    slotId, membership.Id, presence.AttendanceId);
            }
        }
    }

    // The same validity the aggregate checks before a draw (TeacherMembership.IsValidOn), so a pick is never refused for a reason known here.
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
