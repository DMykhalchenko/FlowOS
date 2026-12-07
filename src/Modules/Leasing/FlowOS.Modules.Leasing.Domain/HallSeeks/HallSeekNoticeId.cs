// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Leasing.Domain.HallSeeks;

public readonly record struct HallSeekNoticeId(Guid Value)
{
    public static HallSeekNoticeId New() => new(Guid.NewGuid());
    public static HallSeekNoticeId From(Guid value) => new(value);
    public override string ToString() => Value.ToString();
}
