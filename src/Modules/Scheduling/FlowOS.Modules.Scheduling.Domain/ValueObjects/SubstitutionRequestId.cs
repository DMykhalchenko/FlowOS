// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Scheduling.Domain.ValueObjects;

public readonly record struct SubstitutionRequestId(Guid Value)
{
    public static SubstitutionRequestId New() => new(Guid.NewGuid());
    public static SubstitutionRequestId From(Guid value) => new(value);
    public override string ToString() => Value.ToString();
}
