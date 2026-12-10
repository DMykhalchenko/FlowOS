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

    // Boards LearningPlanLevels / LearningPlanHours (D52-J3, J4): the ordered level names of a «Рівні» plan and the goal of a «Години» plan, in whole hours.
    // Both edited on the plan sheet until the first student fixes them.
    public List<string> Levels { get; set; } = [];

    public int HoursGoal { get; set; }
}
