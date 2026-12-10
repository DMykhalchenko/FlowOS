// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;

namespace FlowOS.Web.LearningPaths;

// What the «Новий план» form asks besides the name (D52-J1, J2, J5; board LearningPlanNew): the discipline and an optional second one, the form, and whom the plan is for.
public sealed class LearningPlanDraft
{
    public string? Discipline { get; set; }

    public string? SecondDiscipline { get; set; }

    public PathForm Form { get; set; } = PathForm.Steps;

    public bool ForOneStudent { get; set; }

    // The audience id: a CRM client for a studio, a person for a teacher. Set only when the plan is for one student.
    public Guid? StudentId { get; set; }
}
