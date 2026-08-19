// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Practitioner.Domain.ValueObjects;

public readonly record struct PractitionerDiscipline
{
    public string Name { get; }
    public string Category { get; }
    public DisciplineElement Element { get; }

    public PractitionerDiscipline(string name, string category, DisciplineElement element)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new InvalidOperationException("practitioner.discipline_name_required");

        if (string.IsNullOrWhiteSpace(category))
            throw new InvalidOperationException("practitioner.discipline_category_required");

        Name = name;
        Category = category;
        Element = element;
    }
}
