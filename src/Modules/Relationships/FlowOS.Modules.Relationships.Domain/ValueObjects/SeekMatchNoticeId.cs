// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Relationships.Domain.ValueObjects;

public readonly record struct SeekMatchNoticeId(Guid Value)
{
    public static SeekMatchNoticeId New() => new(Guid.NewGuid());
    public static SeekMatchNoticeId From(Guid value) => new(value);
    public override string ToString() => Value.ToString();
}
