// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.ContentHub.Domain.ValueObjects;

public readonly record struct ContentPageId(Guid Value)
{
    public static ContentPageId New() => new(Guid.NewGuid());
}
