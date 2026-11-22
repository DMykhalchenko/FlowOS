// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Payments.Domain.ValueObjects;

public readonly record struct QueuedLiqPayCallbackId(Guid Value)
{
    public static QueuedLiqPayCallbackId New() => new(Guid.NewGuid());
}
