// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Notifications.Domain.ValueObjects;

public readonly record struct DevicePushTokenId(Guid Value)
{
    public static DevicePushTokenId New() => new(Guid.NewGuid());

    public override string ToString() => Value.ToString("N");
}
