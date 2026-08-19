// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.LearningPaths.Domain.Events;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Domain.Events;

namespace FlowOS.Modules.LearningPaths.Domain.Aggregates;

public sealed class Enrollment : ITenantOwned, IHasDomainEvents
{
    private readonly List<object> _events = [];
    private readonly List<StepProgress> _progress = [];

    public EnrollmentId Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public LearningPathId LearningPathId { get; private set; }
    public Guid ClientId { get; private set; }
    public EnrollmentStatus Status { get; private set; }
    public DateTimeOffset EnrolledAt { get; private set; }
    public DateTimeOffset? CompletedAt { get; private set; }

    public IReadOnlyList<StepProgress> Progress => _progress.AsReadOnly();
    public IReadOnlyCollection<object> DomainEvents => _events.AsReadOnly();

    public void ClearDomainEvents() => _events.Clear();

    // Required by EF Core.
    private Enrollment() { }

    private Enrollment(EnrollmentId id, TenantId tenantId, LearningPathId learningPathId, Guid clientId, DateTimeOffset now)
    {
        Id = id;
        TenantId = tenantId;
        LearningPathId = learningPathId;
        ClientId = clientId;
        Status = EnrollmentStatus.Active;
        EnrolledAt = now;
    }

    public static Enrollment Enrol(
        TenantId tenantId,
        LearningPathId learningPathId,
        Guid clientId,
        IReadOnlyList<PathStep> steps,
        DateTimeOffset now)
    {
        var enrollment = new Enrollment(EnrollmentId.New(), tenantId, learningPathId, clientId, now);
        foreach (var step in steps)
            enrollment._progress.Add(new StepProgress(step.Id, step.IsRequired));

        enrollment._events.Add(new StudentEnrolled(tenantId, enrollment.Id, learningPathId, clientId, now));
        return enrollment;
    }

    public void MarkStepComplete(StepId stepId, DateTimeOffset now)
    {
        if (Status != EnrollmentStatus.Active)
            throw new InvalidOperationException("enrollment.not_active");

        var entry = _progress.FirstOrDefault(p => p.StepId == stepId)
            ?? throw new InvalidOperationException("enrollment.step_not_in_path");

        if (!entry.IsComplete)
        {
            entry.Complete(now);
            _events.Add(new StepCompleted(TenantId, Id, LearningPathId, ClientId, stepId, now));
        }

        if (_progress.Where(p => p.IsRequired).All(p => p.IsComplete))
            Transition_Complete(now);
    }

    public void Withdraw(DateTimeOffset now)
    {
        if (Status != EnrollmentStatus.Active)
            throw new InvalidOperationException("enrollment.not_active");

        Status = EnrollmentStatus.Withdrawn;
        _events.Add(new EnrollmentWithdrawn(TenantId, Id, LearningPathId, ClientId, now));
    }

    private void Transition_Complete(DateTimeOffset now)
    {
        if (Status != EnrollmentStatus.Active)
            return;

        Status = EnrollmentStatus.Completed;
        CompletedAt = now;
        _events.Add(new EnrollmentCompleted(TenantId, Id, LearningPathId, ClientId, now));
    }
}
