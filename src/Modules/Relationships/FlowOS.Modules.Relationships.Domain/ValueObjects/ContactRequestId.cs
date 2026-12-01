// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Relationships.Domain.ValueObjects;

public readonly record struct ContactRequestId(Guid Value)
{
    public static ContactRequestId New() => new(Guid.NewGuid());
    public static ContactRequestId From(Guid value) => new(value);
    public override string ToString() => Value.ToString();
}
