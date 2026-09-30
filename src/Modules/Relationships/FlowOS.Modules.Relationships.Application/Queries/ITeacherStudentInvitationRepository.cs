// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Application.Queries;

// #6652. Every read that is not the anonymous token lookup is scoped to the issuing teacher — the
// platform-scoped equivalent of tenant isolation.
public interface ITeacherStudentInvitationRepository
{
    Task<TeacherStudentInvitation?> FindByTokenAsync(TeacherInvitationToken token, CancellationToken cancellationToken);

    Task<TeacherStudentInvitation?> FindForTeacherAsync(
        PlatformActorId teacherId, TeacherStudentInvitationId id, CancellationToken cancellationToken);

    Task<TeacherStudentInvitation?> FindPendingForContactAsync(
        PlatformActorId teacherId, string normalizedContact, CancellationToken cancellationToken);

    Task<IReadOnlyList<TeacherStudentInvitation>> GetPendingForTeacherAsync(
        PlatformActorId teacherId, DateTimeOffset now, CancellationToken cancellationToken);

    Task AddAsync(TeacherStudentInvitation invitation, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
