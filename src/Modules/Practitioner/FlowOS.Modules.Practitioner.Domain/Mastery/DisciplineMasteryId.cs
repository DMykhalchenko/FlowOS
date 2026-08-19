// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Practitioner.Domain.Mastery;

public readonly record struct DisciplineMasteryId(Guid Value)
{
    public static DisciplineMasteryId New() => new(Guid.NewGuid());
    public static DisciplineMasteryId From(Guid value) => new(value);
    public override string ToString() => Value.ToString();
}
