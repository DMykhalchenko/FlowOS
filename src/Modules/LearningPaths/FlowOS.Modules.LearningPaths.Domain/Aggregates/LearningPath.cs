// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.LearningPaths.Domain.Events;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Domain.Events;

namespace FlowOS.Modules.LearningPaths.Domain.Aggregates;

public sealed class LearningPath : ITenantOwned, IHasDomainEvents
{
    private readonly List<object> _events = [];
    private readonly List<PathStep> _steps = [];

    public LearningPathId Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public string Slug { get; private set; } = string.Empty;
    public string Title { get; private set; } = string.Empty;
    public LearningPathStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public DateTimeOffset? PublishedAt { get; private set; }

    public IReadOnlyList<PathStep> Steps => _steps.AsReadOnly();
    public IReadOnlyCollection<object> DomainEvents => _events.AsReadOnly();

    public void ClearDomainEvents() => _events.Clear();

    // Required by EF Core.
    private LearningPath() { }

    private LearningPath(LearningPathId id, TenantId tenantId, string slug, string title, DateTimeOffset now)
    {
        Id = id;
        TenantId = tenantId;
        Slug = slug;
        Title = title;
        Status = LearningPathStatus.Draft;
        CreatedAt = now;
        UpdatedAt = now;
    }

    public static LearningPath Create(TenantId tenantId, string slug, string title, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(slug);
        ArgumentException.ThrowIfNullOrWhiteSpace(title);

        var path = new LearningPath(LearningPathId.New(), tenantId, slug.Trim().ToLowerInvariant(), title.Trim(), now);
        path._events.Add(new LearningPathCreated(tenantId, path.Id, path.Slug, path.Title, now));
        return path;
    }

    public PathStep AddStep(string title, Guid? contentPageId, Guid? classTypeId, bool isRequired, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);

        var order = _steps.Count == 0 ? 1 : _steps.Max(s => s.Order) + 1;
        var step = new PathStep(StepId.New(), order, title.Trim(), contentPageId, classTypeId, isRequired);
        _steps.Add(step);
        UpdatedAt = now;
        _events.Add(new LearningPathStepAdded(TenantId, Id, step.Id, step.Title, now));
        return step;
    }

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
        _events.Add(new LearningPathStepsReordered(TenantId, Id, now));
    }

    public void RemoveStep(StepId stepId, DateTimeOffset now)
    {
        var step = _steps.FirstOrDefault(s => s.Id == stepId)
            ?? throw new InvalidOperationException("learning_path.invalid_status_transition");

        _steps.Remove(step);
        RenumberSteps();
        UpdatedAt = now;
        _events.Add(new LearningPathStepRemoved(TenantId, Id, stepId, now));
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
        _events.Add(new LearningPathPublished(TenantId, Id, Slug, now));
    }

    public void Unpublish(DateTimeOffset now)
    {
        if (Status != LearningPathStatus.Published)
            throw new InvalidOperationException("learning_path.invalid_status_transition");

        Status = LearningPathStatus.Draft;
        UpdatedAt = now;
        _events.Add(new LearningPathUnpublished(TenantId, Id, now));
    }

    public void Archive(DateTimeOffset now)
    {
        if (Status == LearningPathStatus.Archived)
            throw new InvalidOperationException("learning_path.invalid_status_transition");

        Status = LearningPathStatus.Archived;
        UpdatedAt = now;
        _events.Add(new LearningPathArchived(TenantId, Id, now));
    }

    private void RenumberSteps()
    {
        for (var i = 0; i < _steps.Count; i++)
            _steps[i].SetOrder(i + 1);
    }
}
