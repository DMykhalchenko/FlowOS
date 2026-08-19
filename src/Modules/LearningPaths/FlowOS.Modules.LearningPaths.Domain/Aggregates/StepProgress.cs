// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;

namespace FlowOS.Modules.LearningPaths.Domain.Aggregates;

public sealed class StepProgress
{
    public StepId StepId { get; private set; }
    public bool IsRequired { get; private set; }
    public bool IsComplete { get; private set; }
    public DateTimeOffset? CompletedAt { get; private set; }

    // Required by EF Core.
    private StepProgress() { }

    internal StepProgress(StepId stepId, bool isRequired)
    {
        StepId = stepId;
        IsRequired = isRequired;
    }

    internal void Complete(DateTimeOffset now)
    {
        IsComplete = true;
        CompletedAt = now;
    }
}
