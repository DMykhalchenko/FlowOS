// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Compliance.Domain.ValueObjects;

public readonly record struct ContactDisclosureId(Guid Value)
{
    public static ContactDisclosureId New() => new(Guid.NewGuid());
}
