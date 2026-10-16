// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Notifications.Domain.ActionItems;

public readonly record struct ActionItemId(Guid Value)
{
    public static ActionItemId New() => new(Guid.NewGuid());
    public override string ToString() => Value.ToString("N");
}
