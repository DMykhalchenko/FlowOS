// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Compliance.Domain.ValueObjects;

public readonly record struct PlatformContactDisclosureId(Guid Value)
{
    public static PlatformContactDisclosureId New() => new(Guid.NewGuid());
}
