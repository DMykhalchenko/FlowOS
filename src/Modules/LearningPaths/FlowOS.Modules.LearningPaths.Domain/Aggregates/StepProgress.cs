// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;

namespace FlowOS.Modules.LearningPaths.Domain.Aggregates;

public sealed class StepProgress
{
    public StepId StepId { get; private set; }
    public bool IsRequired { get; private set; }
    public bool IsComplete { get; private set; }
    public DateTimeOffset? CompletedAt { get; private set; }

    /// <summary>The attended class that closed this step on its own (D20-L3, #7392); null for a step closed by hand. It is what makes a
    /// redelivered «class sealed» close nothing twice, and what «Зараховано» reads to name the step a class moved.</summary>
    public Guid? CompletedByOccurrenceId { get; private set; }

    // Required by EF Core.
    private StepProgress() { }

    internal StepProgress(StepId stepId, bool isRequired)
    {
        StepId = stepId;
        IsRequired = isRequired;
    }

    internal void Complete(DateTimeOffset now, Guid? occurrenceId = null)
    {
        IsComplete = true;
        CompletedAt = now;
        CompletedByOccurrenceId = occurrenceId;
    }
}
