// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Relationships.Application.Queries;

// #10290 — a person with an act in the teacher's chain (an attended class of theirs, DEC-097) is that teacher's student.
public sealed class PractitionerClientActStudentFact : IPractitionerStudentFact
{
    private readonly ITeacherClientRepository _chain;

    public PractitionerClientActStudentFact(ITeacherClientRepository chain) => _chain = chain;

    public Task<bool> HoldsAsync(PlatformActorId practitioner, PlatformActorId student, CancellationToken cancellationToken)
        => _chain.AnyActAsync(practitioner, student, cancellationToken);
}
