// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Domain.Invitations;

namespace FlowOS.Modules.Practitioner.Application.Queries;

public enum InstructorInvitationPreviewState
{
    NotFound = 0,
    Pending = 1,
    Expired = 2,
    Revoked = 3,
    Accepted = 4,
}

public sealed record InstructorInvitationPreview(
    InstructorInvitationPreviewState State, string InviteeName, TenantId? TenantId, DateTimeOffset? ExpiresAt)
{
    public static readonly InstructorInvitationPreview NotFound = new(InstructorInvitationPreviewState.NotFound, string.Empty, null, null);
}

// What the landing needs before anybody is signed in: whether the token is real, and in which state. The
// token space is disjoint from the client and teacher invitations, so a NotFound is the cue for the next.
public sealed class GetInstructorInvitationPreviewHandler
{
    private readonly IInstructorInvitationRepository _invitations;
    private readonly TimeProvider _clock;

    public GetInstructorInvitationPreviewHandler(IInstructorInvitationRepository invitations, TimeProvider? clock = null)
    {
        _invitations = invitations;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task<InstructorInvitationPreview> HandleAsync(string token, CancellationToken cancellationToken)
    {
        var invitation = await _invitations
            .FindByTokenAsync(new InstructorInvitationToken(token), cancellationToken)
            .ConfigureAwait(false);

        if (invitation is null)
            return InstructorInvitationPreview.NotFound;

        var state = invitation.Status switch
        {
            InstructorInvitationStatus.Accepted => InstructorInvitationPreviewState.Accepted,
            InstructorInvitationStatus.Revoked => InstructorInvitationPreviewState.Revoked,
            _ when invitation.IsExpired(_clock.GetUtcNow()) => InstructorInvitationPreviewState.Expired,
            _ => InstructorInvitationPreviewState.Pending,
        };

        return new InstructorInvitationPreview(state, invitation.InviteeName, invitation.TenantId, invitation.ExpiresAt);
    }
}
