// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Domain.Events;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Domain.Aggregates;

// DEC-417 (#9266) — what a student holds from a teacher's package. Owned by the teacher (ActorId); the student is a platform
// actor too, so a teacher with no space can sell to anyone with an account. Redeemed ONLY on a class the same teacher owns:
// the aggregate refuses another owner's class itself, so the rule does not depend on a caller remembering to check.
public sealed class TeacherMembership : IPlatformOwned, IHasDomainEvents
{
    private readonly List<object> _events = [];
    private readonly List<ConsumedVisit> _consumedVisits = [];

    public MembershipId Id { get; private set; }

    public PlatformActorId ActorId { get; private set; }

    public PlatformActorId StudentId { get; private set; }

    public string PlanName { get; private set; } = string.Empty;

    public int RemainingVisits { get; private set; }

    public bool IsUnlimited { get; private set; }

    public PlanScope Scope { get; private set; }

    public MembershipStatus Status { get; private set; }

    public DateTimeOffset ValidFrom { get; private set; }

    public DateTimeOffset ValidUntil { get; private set; }

    public IReadOnlyCollection<ConsumedVisit> ConsumedVisits => _consumedVisits.AsReadOnly();

    public IReadOnlyCollection<object> DomainEvents => _events.AsReadOnly();

    public void ClearDomainEvents() => _events.Clear();

    // #11580 — the account merge: a package sold BY the retired teacher, or held BY the retired student, follows the person to the surviving account (DEC-137 §4). A package between the two merged
    // accounts is a person's own, and stays on the survivor either way. A row of other actors is left as it is.
    public void MoveActorOnMerge(PlatformActorId retired, PlatformActorId survivor)
    {
        if (ActorId == retired)
            ActorId = survivor;

        if (StudentId == retired)
            StudentId = survivor;
    }

    // Required by EF Core for materialization.
    private TeacherMembership() { }

    internal static TeacherMembership Issue(
        PlatformActorId teacherId,
        PlatformActorId studentId,
        string planName,
        int visits,
        bool isUnlimited,
        DateTimeOffset validFrom,
        DateTimeOffset validUntil,
        PlanScope scope,
        DateTimeOffset now)
    {
        var membership = new TeacherMembership
        {
            Id = MembershipId.New(),
            ActorId = teacherId,
            StudentId = studentId,
            PlanName = planName,
            RemainingVisits = isUnlimited ? 0 : visits,
            IsUnlimited = isUnlimited,
            Scope = scope,
            Status = MembershipStatus.Active,
            ValidFrom = validFrom,
            ValidUntil = validUntil,
        };
        membership._events.Add(new TeacherMembershipSold(
            teacherId, membership.Id, studentId, planName, membership.RemainingVisits, isUnlimited, validFrom, validUntil, now));
        return membership;
    }

    public bool IsValidOn(DateOnly day) =>
        Status == MembershipStatus.Active
        && day >= DateOnly.FromDateTime(ValidFrom.UtcDateTime)
        && day <= DateOnly.FromDateTime(ValidUntil.UtcDateTime)
        && (IsUnlimited || RemainingVisits > 0);

    public bool HasLapsedOn(DateOnly day) => day > DateOnly.FromDateTime(ValidUntil.UtcDateTime);

    // #12916 — the same «закінчується» rule and thresholds as a space's membership (#7332).
    public bool IsExpiringOn(DateOnly today) =>
        IsValidOn(today)
        && ((!IsUnlimited && RemainingVisits <= Membership.ExpiringVisitsThreshold)
            || DateOnly.FromDateTime(ValidUntil.UtcDateTime).DayNumber - today.DayNumber <= Membership.ExpiringDaysThreshold);

    // D52-X44 (#13219) — what the holder is told, by the same numbers as a space's membership.
    public bool IsEndingForHolderOn(DateOnly today) =>
        IsValidOn(today)
        && ((!IsUnlimited && RemainingVisits <= Membership.HolderEndingVisitsThreshold)
            || DateOnly.FromDateTime(ValidUntil.UtcDateTime).DayNumber - today.DayNumber <= Membership.HolderEndingDaysThreshold);

    // Idempotent per attendance, like Membership.TryConsumeVisit: a redelivered event does not take a second visit.
    public bool TryRedeemVisit(Guid attendanceId, PlatformActorId classOwner, DateOnly classDay, DateTimeOffset now)
    {
        if (classOwner != ActorId)
            throw new InvalidOperationException("membership.teacher_package_other_owner");

        if (_consumedVisits.Any(c => c.AttendanceId == attendanceId))
            return false;

        if (classDay > DateOnly.FromDateTime(ValidUntil.UtcDateTime))
            throw new InvalidOperationException("membership.expired");

        if (Status == MembershipStatus.Suspended)
            throw new InvalidOperationException("membership.frozen");

        if (!IsUnlimited && RemainingVisits <= 0)
            throw new InvalidOperationException("membership.visits_exhausted");

        if (!IsValidOn(classDay))
            throw new InvalidOperationException("membership.not_yet_valid");

        if (!IsUnlimited)
            RemainingVisits -= 1;

        _consumedVisits.Add(new ConsumedVisit(attendanceId));
        _events.Add(new TeacherMembershipVisitRedeemed(ActorId, Id, attendanceId, RemainingVisits, now));
        return true;
    }

    // #14053 — the counterpart of TryRedeemVisit: «came» was taken off after the close. Idempotent.
    public bool ReturnVisit(Guid attendanceId, DateTimeOffset now)
    {
        if (_consumedVisits.FirstOrDefault(c => c.AttendanceId == attendanceId) is not { } visit)
            return false;

        _consumedVisits.Remove(visit);
        if (!IsUnlimited)
            RemainingVisits += 1;

        _events.Add(new TeacherMembershipVisitReturned(ActorId, Id, attendanceId, RemainingVisits, now));
        return true;
    }
}
