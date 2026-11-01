// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Application.Queries;

public enum TeacherInvitationPreviewState
{
    Acceptable = 0,
    NotFound = 1,
    Expired = 2,
    Revoked = 3,
    Accepted = 4,
}

// Exposes to an anonymous token holder only the teacher's id (the Web layer resolves the display name and
// checks their visibility) and the invitee's first name. TeacherId is null when nothing was found.
public sealed record TeacherInvitationPreview(
    TeacherInvitationPreviewState State,
    PlatformActorId? TeacherId,
    string? InviteeName,
    DateTimeOffset? ExpiresAt = null);

public sealed record PreviewTeacherStudentInvitationQuery(TeacherInvitationToken Token);

public sealed class PreviewTeacherStudentInvitationHandler
{
    private readonly ITeacherStudentInvitationRepository _invitations;

    public PreviewTeacherStudentInvitationHandler(ITeacherStudentInvitationRepository invitations) => _invitations = invitations;

    public async Task<TeacherInvitationPreview> HandleAsync(PreviewTeacherStudentInvitationQuery query, CancellationToken cancellationToken)
    {
        var invitation = await _invitations.FindByTokenAsync(query.Token, cancellationToken).ConfigureAwait(false);
        if (invitation is null)
            return new TeacherInvitationPreview(TeacherInvitationPreviewState.NotFound, null, null);

        var state = invitation.Status switch
        {
            TeacherStudentInvitationStatus.Accepted => TeacherInvitationPreviewState.Accepted,
            TeacherStudentInvitationStatus.Revoked => TeacherInvitationPreviewState.Revoked,
            _ when invitation.IsExpired(DateTimeOffset.UtcNow) => TeacherInvitationPreviewState.Expired,
            _ => TeacherInvitationPreviewState.Acceptable,
        };

        return new TeacherInvitationPreview(state, invitation.TeacherId, invitation.InviteeName, invitation.ExpiresAt);
    }
}
