// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.BuildingBlocks.Application.Platform;

/// <summary>
/// One fact that makes a person a student of a teacher with no studio (#10290): an enrollment in one of the teacher's own plans
/// (LearningPaths), or an attended class of theirs (the Relationships act chain). Each module that owns such a fact answers for it, and a
/// caller holds every registered implementation and treats a person as the teacher's student when ANY of them says so — none of them
/// alone is the whole relationship. Declared in the kernel so that <c>Gamification</c> can refuse a teacher's reward to someone who is
/// not their student without referencing the modules that own the facts (DEC-369 item 10). A yes/no only: no ids, no dates, no names.
/// </summary>
public interface IPractitionerStudentFact
{
    Task<bool> HoldsAsync(PlatformActorId practitioner, PlatformActorId student, CancellationToken cancellationToken);
}
