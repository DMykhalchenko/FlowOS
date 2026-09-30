// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Relationships.Application.Queries;

public sealed record GetPendingStudentInvitationsForTeacherQuery(PlatformActorId TeacherId);

public sealed class GetPendingStudentInvitationsForTeacherHandler
{
    private readonly ITeacherStudentInvitationRepository _invitations;

    public GetPendingStudentInvitationsForTeacherHandler(ITeacherStudentInvitationRepository invitations) => _invitations = invitations;

    public async Task<IReadOnlyList<PendingTeacherInvitationDto>> HandleAsync(
        GetPendingStudentInvitationsForTeacherQuery query, CancellationToken cancellationToken)
    {
        var pending = await _invitations
            .GetPendingForTeacherAsync(query.TeacherId, DateTimeOffset.UtcNow, cancellationToken)
            .ConfigureAwait(false);

        return pending
            .Select(i => new PendingTeacherInvitationDto(i.Id, i.InviteeName ?? string.Empty, i.Contact ?? string.Empty, i.Token, i.ExpiresAt))
            .ToList();
    }
}
