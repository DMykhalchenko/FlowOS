// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.LearningPaths.Domain.Events;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Domain.Events;

namespace FlowOS.Modules.LearningPaths.Domain.Aggregates;

// DEC-146 (item 5 is DEC-154's) — sheds ITenantOwned for INullableTenantOwned alongside LearningPath: an enrolment into a
// teacher's own plan has no tenant. It carries a snapshot of the plan's owner (immutable, so the
// snapshot cannot go stale) so that owner-scoped reads never have to join back to the plan.
public sealed class Enrollment : INullableTenantOwned, IHasDomainEvents
{
    private readonly List<object> _events = [];
    private readonly List<StepProgress> _progress = [];

    public EnrollmentId Id { get; private set; }
    public TenantId? TenantId { get; private set; }
    public LearningPathId LearningPathId { get; private set; }

    // Plain scalars for the reason LearningPath gives for OwnerKind/OwnerId.
    public PlanOwnerKind PlanOwnerKind { get; private set; }
    public Guid PlanOwnerId { get; private set; }
    public PlanOwner PlanOwner => new(PlanOwnerKind, PlanOwnerId);

    public EnrollmentSubjectKind SubjectKind { get; private set; }
    public Guid SubjectId { get; private set; }
    public EnrollmentSubject Subject => new(SubjectKind, SubjectId);

    // The pre-DEC-146 view, kept for the studio reads that address a CRM client. Throws for a
    // platform-actor subject rather than handing back an id of the wrong kind.
    public Guid ClientId => Subject.AsClientId();

    public EnrollmentStatus Status { get; private set; }
    public DateTimeOffset EnrolledAt { get; private set; }
    public DateTimeOffset? CompletedAt { get; private set; }

    public IReadOnlyList<StepProgress> Progress => _progress.AsReadOnly();
    public IReadOnlyCollection<object> DomainEvents => _events.AsReadOnly();

    public void ClearDomainEvents() => _events.Clear();

    // Required by EF Core.
    private Enrollment() { }

    private Enrollment(EnrollmentId id, LearningPath path, EnrollmentSubject subject, DateTimeOffset now)
    {
        Id = id;
        TenantId = path.TenantId;
        LearningPathId = path.Id;
        PlanOwnerKind = path.OwnerKind;
        PlanOwnerId = path.OwnerId;
        SubjectKind = subject.Kind;
        SubjectId = subject.Id;
        Status = EnrollmentStatus.Active;
        EnrolledAt = now;
    }

    public static Enrollment Enrol(LearningPath path, EnrollmentSubject subject, DateTimeOffset now)
    {
        if (path.Status != LearningPathStatus.Published)
            throw new InvalidOperationException("enrollment.path_not_published");

        if (subject.Kind != EnrollmentSubject.KindFor(path.OwnerKind))
            throw new InvalidOperationException("enrollment.subject_kind_mismatch");

        if (path.OwnerKind == PlanOwnerKind.Practitioner && subject.Id == path.OwnerId)
            throw new InvalidOperationException("enrollment.cannot_enrol_in_own_plan");

        var enrollment = new Enrollment(EnrollmentId.New(), path, subject, now);
        foreach (var step in path.Steps)
            enrollment._progress.Add(new StepProgress(step.Id, step.IsRequired));

        enrollment._events.Add(new StudentEnrolled(enrollment.TenantId, enrollment.PlanOwner, enrollment.Id, path.Id, subject, now));
        return enrollment;
    }

    /// <summary>D20-L3 (#7392): an attended class closes the first step of this plan that is waiting for its discipline. Idempotent per class: a
    /// class that already closed a step here closes nothing more, so an outbox redelivery never walks the plan one step further. Returns the
    /// step closed, or null when this class changed nothing.</summary>
    public StepId? CompleteStepForAttendance(IReadOnlyList<PathStep> steps, string discipline, Guid occurrenceId, DateTimeOffset now)
    {
        if (Status != EnrollmentStatus.Active || _progress.Any(p => p.CompletedByOccurrenceId == occurrenceId))
            return null;

        var step = steps
            .OrderBy(s => s.Order)
            .FirstOrDefault(s => string.Equals(s.DisciplineKey, discipline, StringComparison.OrdinalIgnoreCase)
                                 && _progress.Any(p => p.StepId == s.Id && !p.IsComplete));
        if (step is null)
            return null;

        MarkStepComplete(step.Id, now, occurrenceId);
        return step.Id;
    }

    public void MarkStepComplete(StepId stepId, DateTimeOffset now, Guid? occurrenceId = null)
    {
        if (Status != EnrollmentStatus.Active)
            throw new InvalidOperationException("enrollment.not_active");

        var entry = _progress.FirstOrDefault(p => p.StepId == stepId)
            ?? throw new InvalidOperationException("enrollment.step_not_in_path");

        if (!entry.IsComplete)
        {
            entry.Complete(now, occurrenceId);
            _events.Add(new StepCompleted(TenantId, PlanOwner, Id, LearningPathId, Subject, stepId, now));
        }

        if (_progress.Where(p => p.IsRequired).All(p => p.IsComplete))
            Transition_Complete(now);
    }

    public void Withdraw(DateTimeOffset now)
    {
        if (Status != EnrollmentStatus.Active)
            throw new InvalidOperationException("enrollment.not_active");

        Status = EnrollmentStatus.Withdrawn;
        _events.Add(new EnrollmentWithdrawn(TenantId, PlanOwner, Id, LearningPathId, Subject, now));
    }

    // DEC-137 — moves every platform-actor reference to the retired account onto the survivor: the plan
    // owner snapshot (it tracks LearningPath.MoveOwnerOnMerge, or owner-scoped reads lose the row) and an
    // actor subject. When the two accounts were teacher and student of the same plan, the merged person
    // would be enrolled in their own plan (cannot_enrol_in_own_plan): the references still move — leaving
    // either on the retired id orphans the row — and an Active enrolment is withdrawn.
    public void MoveOnMerge(PlatformActorId retiredActorId, PlatformActorId survivorActorId, DateTimeOffset now)
    {
        var ownerMoves = PlanOwnerKind == PlanOwnerKind.Practitioner && PlanOwnerId == retiredActorId.Value;
        var subjectMoves = SubjectKind == EnrollmentSubjectKind.PlatformActor && SubjectId == retiredActorId.Value;
        if (!ownerMoves && !subjectMoves)
            throw new InvalidOperationException("enrollment.not_held_by_merged_actor");

        if (ownerMoves)
            PlanOwnerId = survivorActorId.Value;
        if (subjectMoves)
            SubjectId = survivorActorId.Value;
        _events.Add(new EnrollmentMovedOnMerge(Id, LearningPathId, PlanOwner, Subject, survivorActorId, retiredActorId, now));

        if (PlanOwnerKind == PlanOwnerKind.Practitioner && SubjectId == PlanOwnerId && Status == EnrollmentStatus.Active)
            Withdraw(now);
    }

    private void Transition_Complete(DateTimeOffset now)
    {
        if (Status != EnrollmentStatus.Active)
            return;

        Status = EnrollmentStatus.Completed;
        CompletedAt = now;
        _events.Add(new EnrollmentCompleted(TenantId, PlanOwner, Id, LearningPathId, Subject, now));
    }
}
