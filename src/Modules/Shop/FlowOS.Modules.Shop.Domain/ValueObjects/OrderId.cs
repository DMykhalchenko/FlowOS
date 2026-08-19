// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Shop.Domain.ValueObjects;

public readonly record struct OrderId(Guid Value)
{
    public static OrderId New() => new(Guid.NewGuid());
}
