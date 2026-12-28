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
    private readonly List<HoursEntry> _hours = [];

    /// <summary>The most minutes one class can add: a day. A larger figure is a mistake upstream, and the cap keeps the sum far from overflow.</summary>
    public const int MaxMinutesPerClass = 24 * 60;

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

    // D20-L1 (DEC-246): a snapshot of the plan's form. The form is fixed from the first enrolment on, so the snapshot cannot go stale — and an
    // enrolment answers «which form am I counted in» without joining back to the plan, as it already does for the plan's owner.
    public PathForm Form { get; private set; }

    /// <summary>How many levels the plan has (0 unless the form is Levels).</summary>
    public int LevelCount { get; private set; }

    /// <summary>Zero-based index of the current level on a Levels plan: the first level at enrolment, raised by the teacher; null for the other forms.</summary>
    public int? LevelIndex { get; private set; }

    /// <summary>The plan's goal in minutes, on an Hours plan; null for the other forms. A snapshot like <see cref="Form"/>: fixed from the first enrolment.</summary>
    public int? HoursGoalMinutes { get; private set; }

    /// <summary>Minutes accumulated on an Hours plan: the sum of the classes recorded in <see cref="Hours"/>.</summary>
    public int HoursMinutes => _hours.Sum(h => h.Minutes);

    public IReadOnlyList<HoursEntry> Hours => _hours.AsReadOnly();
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
        Form = path.Form;
        LevelCount = path.Levels.Count;
        LevelIndex = path.Form == PathForm.Levels ? 0 : null;
        HoursGoalMinutes = path.HoursGoalMinutes;
    }

    public static Enrollment Enrol(LearningPath path, EnrollmentSubject subject, DateTimeOffset now)
    {
        if (path.Status != LearningPathStatus.Published)
            throw new InvalidOperationException("enrollment.path_not_published");

        if (path.Audience is { } audience && audience != subject)
            throw new InvalidOperationException("enrollment.not_your_plan");

        if (subject.Kind != EnrollmentSubject.KindFor(path.OwnerKind))
            throw new InvalidOperationException("enrollment.subject_kind_mismatch");

        if (path.OwnerKind == PlanOwnerKind.Practitioner && subject.Id == path.OwnerId)
            throw new InvalidOperationException("enrollment.cannot_enrol_in_own_plan");

        var enrollment = new Enrollment(EnrollmentId.New(), path, subject, now);
        path.NoteEnrolment(now);
        foreach (var step in path.Steps)
            enrollment._progress.Add(new StepProgress(step.Id, step.IsRequired));

        enrollment._events.Add(new StudentEnrolled(enrollment.TenantId, enrollment.PlanOwner, enrollment.Id, path.Id, subject, now));
        return enrollment;
    }

    /// <summary>D20-L3 (#7392): an attended class closes the first step of this plan that is waiting for it — its series when the step is bound to one (D52-J4),
    /// else its discipline. <paramref name="seriesId"/> is the class's series, null for a one-off class. Idempotent per class: a
    /// class that already closed a step here closes nothing more, so an outbox redelivery never walks the plan one step further. Returns the
    /// step closed, or null when this class changed nothing.</summary>
    public StepId? CompleteStepForAttendance(IReadOnlyList<PathStep> steps, string discipline, Guid occurrenceId, DateTimeOffset now, Guid? seriesId = null)
    {
        if (Status != EnrollmentStatus.Active || _progress.Any(p => p.CompletedByOccurrenceId == occurrenceId))
            return null;

        var step = steps
            .OrderBy(s => s.Order)
            .FirstOrDefault(s => s.ClosesFor(discipline, seriesId) && _progress.Any(p => p.StepId == s.Id && !p.IsComplete));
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

        CompleteIfEarned(now);
    }

    // DEC-444 (#10465) — every required step is done AND, on an Hours plan, the goal is reached.
    private void CompleteIfEarned(DateTimeOffset now)
    {
        var goalReached = HoursGoalMinutes is not { } goal || HoursMinutes >= goal;
        if (goalReached && _progress.Where(p => p.IsRequired).All(p => p.IsComplete))
            Transition_Complete(now);
    }

    /// <summary>D20-L1 (DEC-246): the teacher raises the student's level on a Levels plan. Levels are ordered and only go up: the target must be above the
    /// current one and one the plan has, so the first level is the floor.</summary>
    public void RaiseLevel(int toLevelIndex)
    {
        if (Status != EnrollmentStatus.Active)
            throw new InvalidOperationException("enrollment.not_active");

        if (LevelIndex is not { } current)
            throw new InvalidOperationException("enrollment.path_form_not_levels");

        if (toLevelIndex < 0 || toLevelIndex >= LevelCount)
            throw new InvalidOperationException("enrollment.level_out_of_range");

        if (toLevelIndex <= current)
            throw new InvalidOperationException("enrollment.level_not_higher");

        LevelIndex = toLevelIndex;
    }

    /// <summary>D20-L1/L2 (DEC-246): adds the minutes of one attended class to an Hours plan. Idempotent per class — a class already recorded here adds
    /// nothing and returns false, so a redelivered «class sealed» never counts twice.</summary>
    public bool RecordHours(Guid occurrenceId, int minutes, DateTimeOffset now)
    {
        // A Completed enrolment still counts: the hours bar keeps filling past the goal. Only a withdrawn one stops.
        if (Status == EnrollmentStatus.Withdrawn)
            throw new InvalidOperationException("enrollment.not_active");

        if (Form != PathForm.Hours)
            throw new InvalidOperationException("enrollment.path_form_not_hours");

        if (minutes is <= 0 or > MaxMinutesPerClass)
            throw new InvalidOperationException("enrollment.hours_minutes_out_of_range");

        if (_hours.Any(h => h.OccurrenceId == occurrenceId))
            return false;

        _hours.Add(new HoursEntry(occurrenceId, minutes, now));
        CompleteIfEarned(now);
        return true;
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

    // #7486 / DEC-277 item 5 — the host merged two clients of the studio: the enrolment of the retired client names the survivor. Only a Client-kind
    // subject moves (ADR-0019: a platform actor sharing the Guid is not that person); a redelivery finds the subject already moved and does nothing.
    // Progress, hours, level and status are untouched.
    public bool MoveClientOnMerge(Guid retiredClientId, Guid survivorClientId, DateTimeOffset now)
    {
        if (SubjectKind != EnrollmentSubjectKind.Client || SubjectId != retiredClientId)
            return false;

        SubjectId = survivorClientId;
        _events.Add(new EnrollmentMovedOnClientMerge(TenantId, Id, LearningPathId, survivorClientId, retiredClientId, now));
        return true;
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
