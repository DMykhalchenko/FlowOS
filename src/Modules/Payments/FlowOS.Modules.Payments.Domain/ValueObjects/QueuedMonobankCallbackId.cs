// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Payments.Domain.ValueObjects;

public readonly record struct QueuedMonobankCallbackId(Guid Value)
{
    public static QueuedMonobankCallbackId New() => new(Guid.NewGuid());
}
