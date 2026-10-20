// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Scheduling.Domain.ValueObjects;

public readonly record struct SlotHostingRequestId(Guid Value)
{
    public static SlotHostingRequestId New() => new(Guid.NewGuid());
    public static SlotHostingRequestId From(Guid value) => new(value);
    public override string ToString() => Value.ToString();
}
