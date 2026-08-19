// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Notifications.Domain.ValueObjects;

public readonly record struct NotificationPreferenceId(Guid Value)
{
    public static NotificationPreferenceId New() => new(Guid.NewGuid());
    public override string ToString() => Value.ToString("N");
}
