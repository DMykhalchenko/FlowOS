// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.LearningPaths.Domain.ValueObjects;

public readonly record struct StepId(Guid Value)
{
    public static StepId New() => new(Guid.NewGuid());
    public override string ToString() => Value.ToString();
}
