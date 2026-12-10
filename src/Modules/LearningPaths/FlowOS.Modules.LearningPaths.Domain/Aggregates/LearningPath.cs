// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.LearningPaths.Domain.Events;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Domain.Events;

namespace FlowOS.Modules.LearningPaths.Domain.Aggregates;

// DEC-146 (item 5 is DEC-154's) — sheds ITenantOwned for INullableTenantOwned: a plan is owned by a studio OR a teacher as a
// person, and a teacher plan has no tenant. TenantId is derived from Owner in Create and never passed
// beside it, so the two cannot disagree; a CHECK constraint holds the same rule in the database.
public sealed class LearningPath : INullableTenantOwned, IHasDomainEvents
{
    private readonly List<object> _events = [];
    private readonly List<PathStep> _steps = [];
    private List<string> _levels = [];

    public LearningPathId Id { get; private set; }
    public TenantId? TenantId { get; private set; }

    // Two plain scalars rather than PlanOwner itself: the per-owner slug index needs to reach the kind
    // and the id, which this EF Core version cannot do through a ComplexProperty (the reason Booking
    // gives for its SubjectKind/SubjectId). Owner is the canonical, EF-invisible view.
    public PlanOwnerKind OwnerKind { get; private set; }
    public Guid OwnerId { get; private set; }
    public PlanOwner Owner => new(OwnerKind, OwnerId);
    public string Slug { get; private set; } = string.Empty;
    public string Title { get; private set; } = string.Empty;
    public LearningPathStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public DateTimeOffset? PublishedAt { get; private set; }

    /// <summary>D20-L1 (DEC-246): how progress is shown. Set at creation, and fixed once the first student is enrolled.</summary>
    public PathForm Form { get; private set; }

    /// <summary>The ordered level names of a <see cref="PathForm.Levels"/> plan; empty for the other forms.</summary>
    public IReadOnlyList<string> Levels => _levels.AsReadOnly();

    /// <summary>The goal of an <see cref="PathForm.Hours"/> plan in minutes; null for the other forms.</summary>
    public int? HoursGoalMinutes { get; private set; }

    /// <summary>When the first student was enrolled; null until then. The form is changeable exactly while this is null.</summary>
    public DateTimeOffset? FirstEnrolledAt { get; private set; }

    public bool IsFormLocked => FirstEnrolledAt is not null;

    /// <summary>D52-J4 / D52-X77: the one student a personal plan is for; null for a plan anyone may start. Two scalars like <see cref="Owner"/>, for the same
    /// EF reason, and fixed at creation: a personal plan never becomes public and never changes its student.</summary>
    public EnrollmentSubjectKind? AudienceKind { get; private set; }
    public Guid? AudienceId { get; private set; }
    public EnrollmentSubject? Audience => AudienceKind is { } kind && AudienceId is { } id ? new EnrollmentSubject(kind, id) : null;
    public bool IsPersonal => Audience is not null;

    /// <summary>D52-J1: the discipline the plan teaches; the hours of an <see cref="PathForm.Hours"/> plan are the attended classes of it. Null until named.</summary>
    public string? DisciplineKey { get; private set; }

    /// <summary>D52-J1: an optional second discipline of the same plan; never set without <see cref="DisciplineKey"/>.</summary>
    public string? SecondDisciplineKey { get; private set; }

    public IReadOnlyList<PathStep> Steps => _steps.AsReadOnly();
    public IReadOnlyCollection<object> DomainEvents => _events.AsReadOnly();

    public void ClearDomainEvents() => _events.Clear();

    // Required by EF Core.
    private LearningPath() { }

    private LearningPath(LearningPathId id, PlanOwner owner, string slug, string title, PathFormSpec form, DateTimeOffset now, EnrollmentSubject? audience)
    {
        Id = id;
        OwnerKind = owner.Kind;
        OwnerId = owner.Id;
        TenantId = owner.TenantId;
        Slug = slug;
        Title = title;
        Status = LearningPathStatus.Draft;
        CreatedAt = now;
        UpdatedAt = now;
        ApplyForm(form);
        AudienceKind = audience?.Kind;
        AudienceId = audience?.Id;
    }

    public static LearningPath Create(PlanOwner owner, string slug, string title, DateTimeOffset now, PathFormSpec? form = null, EnrollmentSubject? audience = null)
    {
        if (owner.IsUnowned)
            throw new InvalidOperationException("learning_path.owner_required");

        ArgumentException.ThrowIfNullOrWhiteSpace(slug);
        ArgumentException.ThrowIfNullOrWhiteSpace(title);

        if (audience is { } who && (who.Id == Guid.Empty || who.Kind != EnrollmentSubject.KindFor(owner.Kind)))
            throw new InvalidOperationException("learning_path.audience_invalid");
        if (audience is { } student && owner.Kind == PlanOwnerKind.Practitioner && student.Id == owner.Id)
            throw new InvalidOperationException("enrollment.cannot_enrol_in_own_plan");

        var path = new LearningPath(LearningPathId.New(), owner, slug.Trim().ToLowerInvariant(), title.Trim(), form ?? PathFormSpec.Steps, now, audience);
        path._events.Add(new LearningPathCreated(path.TenantId, owner, path.Id, path.Slug, path.Title, now));
        return path;
    }

    /// <summary>D20-L1 (DEC-246): changes the progress form — allowed only until the first student is enrolled, because the levels or the goal an enrolment
    /// was counted against must not move under it.</summary>
    public void ChangeForm(PathFormSpec form, DateTimeOffset now)
    {
        if (IsFormLocked)
            throw new InvalidOperationException("learning_path.form_locked");

        ApplyForm(form);
        UpdatedAt = now;
    }

    /// <summary>D52-J1: names the plan's discipline and an optional second one. Fixed with the form after the first enrolment, because the hours an
    /// enrolment has counted must not move to another discipline under it. Null clears; a second without a first, or the same one twice, is refused.</summary>
    public void SetDisciplines(string? disciplineKey, string? secondDisciplineKey, DateTimeOffset now)
    {
        if (IsFormLocked)
            throw new InvalidOperationException("learning_path.discipline_locked");

        var first = string.IsNullOrWhiteSpace(disciplineKey) ? null : disciplineKey.Trim();
        var second = string.IsNullOrWhiteSpace(secondDisciplineKey) ? null : secondDisciplineKey.Trim();

        if (second is not null && first is null)
            throw new InvalidOperationException("learning_path.second_discipline_needs_first");
        if (first is { Length: > PathStep.MaxDisciplineKeyLength } || second is { Length: > PathStep.MaxDisciplineKeyLength })
            throw new InvalidOperationException("learning_path.step_discipline_too_long");
        if (first is not null && string.Equals(first, second, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("learning_path.disciplines_must_differ");

        DisciplineKey = first;
        SecondDisciplineKey = second;
        UpdatedAt = now;
    }

    /// <summary>Called by <see cref="Enrollment.Enrol"/>: the first enrolment fixes the form for good.</summary>
    internal void NoteEnrolment(DateTimeOffset now) => FirstEnrolledAt ??= now;

    private void ApplyForm(PathFormSpec form)
    {
        Form = form.Form;
        _levels = [.. form.Levels];
        HoursGoalMinutes = form.HoursGoalMinutes;
    }

    public PathStep AddStep(string title, Guid? contentPageId, Guid? classTypeId, bool isRequired, DateTimeOffset now, string? disciplineKey = null, Guid? seriesId = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);

        // A class type is a studio's catalogue entry; a teacher's own plan has no studio to hold one
        // (DEC-146 rule 3).
        if (classTypeId.HasValue && OwnerKind != PlanOwnerKind.Studio)
            throw new InvalidOperationException("learning_path.class_type_requires_studio_owner");

        var discipline = string.IsNullOrWhiteSpace(disciplineKey) ? null : disciplineKey.Trim();
        if (discipline is { Length: > PathStep.MaxDisciplineKeyLength })
            throw new InvalidOperationException("learning_path.step_discipline_too_long");

        var order = _steps.Count == 0 ? 1 : _steps.Max(s => s.Order) + 1;
        var step = new PathStep(StepId.New(), order, title.Trim(), contentPageId, classTypeId, isRequired, discipline, NoEmptySeries(seriesId));
        _steps.Add(step);
        UpdatedAt = now;
        _events.Add(new LearningPathStepAdded(TenantId, Owner, Id, step.Id, step.Title, now));
        return step;
    }

    /// <summary>D20-L3 (#7392): names — or clears, with null — the discipline whose attended class closes this step. Steps a student has already
    /// completed stay completed: a progress row records that the step was done, not the rule that closed it.</summary>
    public void SetStepDiscipline(StepId stepId, string? disciplineKey, DateTimeOffset now)
    {
        var step = _steps.FirstOrDefault(s => s.Id == stepId)
            ?? throw new InvalidOperationException("learning_path.invalid_status_transition");

        var discipline = string.IsNullOrWhiteSpace(disciplineKey) ? null : disciplineKey.Trim();
        if (discipline is { Length: > PathStep.MaxDisciplineKeyLength })
            throw new InvalidOperationException("learning_path.step_discipline_too_long");

        step.SetDiscipline(discipline);
        UpdatedAt = now;
    }

    /// <summary>D52-J4 (board LearningPlanStepSeries): binds — or unbinds, with null — the step to a recurring series whose attended class closes it. The discipline
    /// is kept beside it (the series' own), so unbinding falls back to closing by that discipline. Completed steps stay completed, as with a discipline.</summary>
    public void SetStepSeries(StepId stepId, Guid? seriesId, DateTimeOffset now)
    {
        var step = _steps.FirstOrDefault(s => s.Id == stepId)
            ?? throw new InvalidOperationException("learning_path.invalid_status_transition");

        step.SetSeries(NoEmptySeries(seriesId));
        UpdatedAt = now;
    }

    private static Guid? NoEmptySeries(Guid? seriesId) => seriesId == Guid.Empty
        ? throw new InvalidOperationException("learning_path.step_series_invalid")
        : seriesId;

    public void ReorderSteps(IReadOnlyList<Guid> orderedStepIds, DateTimeOffset now)
    {
        if (orderedStepIds.Count != _steps.Count)
            throw new InvalidOperationException("learning_path.invalid_status_transition");

        for (var i = 0; i < orderedStepIds.Count; i++)
        {
            var stepId = new StepId(orderedStepIds[i]);
            var step = _steps.FirstOrDefault(s => s.Id == stepId)
                ?? throw new InvalidOperationException("learning_path.invalid_status_transition");
            step.SetOrder(i + 1);
        }

        _steps.Sort((a, b) => a.Order.CompareTo(b.Order));
        UpdatedAt = now;
        _events.Add(new LearningPathStepsReordered(TenantId, Owner, Id, now));
    }

    public void RemoveStep(StepId stepId, DateTimeOffset now)
    {
        var step = _steps.FirstOrDefault(s => s.Id == stepId)
            ?? throw new InvalidOperationException("learning_path.invalid_status_transition");

        _steps.Remove(step);
        RenumberSteps();
        UpdatedAt = now;
        _events.Add(new LearningPathStepRemoved(TenantId, Owner, Id, stepId, now));
    }

    public void Publish(DateTimeOffset now)
    {
        if (Status == LearningPathStatus.Published)
            throw new InvalidOperationException("learning_path.invalid_status_transition");

        if (_steps.Count == 0)
            throw new InvalidOperationException("learning_path.requires_step");

        Status = LearningPathStatus.Published;
        PublishedAt = now;
        UpdatedAt = now;
        _events.Add(new LearningPathPublished(TenantId, Owner, Id, Slug, now));
    }

    public void Unpublish(DateTimeOffset now)
    {
        if (Status != LearningPathStatus.Published)
            throw new InvalidOperationException("learning_path.invalid_status_transition");

        Status = LearningPathStatus.Draft;
        UpdatedAt = now;
        _events.Add(new LearningPathUnpublished(TenantId, Owner, Id, now));
    }

    public void Archive(DateTimeOffset now)
    {
        if (Status == LearningPathStatus.Archived)
            throw new InvalidOperationException("learning_path.invalid_status_transition");

        Status = LearningPathStatus.Archived;
        UpdatedAt = now;
        _events.Add(new LearningPathArchived(TenantId, Owner, Id, now));
    }

    // DEC-137 — a merge repairs one person's duplicate identity, so the survivor IS the teacher who wrote
    // this plan; DEC-146 rule 3's "never transferred" is about two different people and is not engaged.
    // The caller passes the slug to keep: this one, or a re-slug when the survivor already holds it.
    public void MoveOwnerOnMerge(PlatformActorId retiredActorId, PlatformActorId survivorActorId, string slug, DateTimeOffset now)
    {
        if (OwnerKind != PlanOwnerKind.Practitioner || OwnerId != retiredActorId.Value)
            throw new InvalidOperationException("learning_path.owner_not_merged_actor");

        ArgumentException.ThrowIfNullOrWhiteSpace(slug);

        OwnerId = survivorActorId.Value;
        Slug = slug.Trim().ToLowerInvariant();
        UpdatedAt = now;
        _events.Add(new LearningPathOwnerMovedOnMerge(Id, survivorActorId, retiredActorId, Slug, now));
    }

    private void RenumberSteps()
    {
        for (var i = 0; i < _steps.Count; i++)
            _steps[i].SetOrder(i + 1);
    }
}
