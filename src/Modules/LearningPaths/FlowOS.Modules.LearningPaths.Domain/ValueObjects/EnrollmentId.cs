// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.LearningPaths.Domain.ValueObjects;

public readonly record struct EnrollmentId(Guid Value)
{
    public static EnrollmentId New() => new(Guid.NewGuid());
    public override string ToString() => Value.ToString();
}
