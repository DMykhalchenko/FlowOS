// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Practitioner.Domain.ValueObjects;

public readonly record struct PractitionerProfileId(Guid Value)
{
    public static PractitionerProfileId New() => new(Guid.NewGuid());
    public static PractitionerProfileId From(Guid value) => new(value);
    public override string ToString() => Value.ToString();
}
