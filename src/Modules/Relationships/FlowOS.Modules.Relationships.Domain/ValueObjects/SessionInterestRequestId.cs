// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Relationships.Domain.ValueObjects;

public readonly record struct SessionInterestRequestId(Guid Value)
{
    public static SessionInterestRequestId New() => new(Guid.NewGuid());
    public static SessionInterestRequestId From(Guid value) => new(value);
    public override string ToString() => Value.ToString();
}
