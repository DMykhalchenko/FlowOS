// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Application.Commands;

public sealed record RevokeTeacherStudentInvitationCommand(PlatformActorId TeacherId, TeacherStudentInvitationId InvitationId);

public sealed class RevokeTeacherStudentInvitationHandler
{
    private readonly ITeacherStudentInvitationRepository _invitations;

    public RevokeTeacherStudentInvitationHandler(ITeacherStudentInvitationRepository invitations) => _invitations = invitations;

    public async Task HandleAsync(RevokeTeacherStudentInvitationCommand command, CancellationToken cancellationToken)
    {
        // Another teacher's invitation reads as absent, not as forbidden — existence is not leaked.
        var invitation = await _invitations.FindForTeacherAsync(command.TeacherId, command.InvitationId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("relationships.invitation_not_found");

        invitation.Revoke(DateTimeOffset.UtcNow);
        await _invitations.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
