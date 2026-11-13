// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Tests.Integration.Gamification.Domain;

// #10290 — stands in for the modules that own the teacher↔student facts (LearningPaths, Relationships), which Gamification may not reference.
internal sealed class FixedStudentFact(params (PlatformActorId Teacher, PlatformActorId Student)[] pairs) : IPractitionerStudentFact
{
    public Task<bool> HoldsAsync(PlatformActorId practitioner, PlatformActorId student, CancellationToken cancellationToken)
        => Task.FromResult(pairs.Contains((practitioner, student)));
}
