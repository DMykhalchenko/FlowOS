// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Relationships.Domain.ValueObjects;

public readonly record struct StudentProfileId(Guid Value)
{
    public static StudentProfileId New() => new(Guid.NewGuid());
    public static StudentProfileId From(Guid value) => new(value);
    public override string ToString() => Value.ToString();
}
