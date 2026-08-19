// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.ContentHub.Domain.ValueObjects;

public readonly record struct BlockId(Guid Value)
{
    public static BlockId New() => new(Guid.NewGuid());
}
