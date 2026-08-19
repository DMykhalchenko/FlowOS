// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Messenger.Domain.ValueObjects;

public readonly record struct MessengerBindingId(Guid Value)
{
    public static MessengerBindingId New() => new(Guid.NewGuid());
}
