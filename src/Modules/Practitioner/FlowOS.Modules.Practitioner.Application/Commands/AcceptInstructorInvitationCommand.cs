// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Domain.Collaborations;
using FlowOS.Modules.Practitioner.Domain.Invitations;

namespace FlowOS.Modules.Practitioner.Application.Commands;

public sealed record AcceptInstructorInvitationCommand(string Token, PlatformActorId ActorId);

public sealed record AcceptedInstructorInvitation(TenantId TenantId, Guid TargetStudioInstructorId);

// DEC-258 D23-L3. Accepting does not link anything by itself: it opens and accepts a StudioCollaboration
// that carries the placeholder's id, and the existing CollaborationActivated roster handler (Web) claims
// the placeholder for the account — the same route a person with a profile already takes (#4456). So the
// classes the placeholder holds stay with the person, and the consent of DEC-032 is the same act.
//
// One SaveChanges for all of it: the three repositories share the module's scoped DbContext, and a spent
// invitation without its collaboration is a link that can never be used again for a person never joined.
public sealed class AcceptInstructorInvitationHandler
{
    private readonly IInstructorInvitationRepository _invitations;
    private readonly IPractitionerProfileRepository _profiles;
    private readonly IStudioCollaborationRepository _collaborations;
    private readonly TimeProvider _clock;

    public AcceptInstructorInvitationHandler(
        IInstructorInvitationRepository invitations,
        IPractitionerProfileRepository profiles,
        IStudioCollaborationRepository collaborations,
        TimeProvider? clock = null)
    {
        _clock = clock ?? TimeProvider.System;
        _invitations = invitations;
        _profiles = profiles;
        _collaborations = collaborations;
    }

    public async Task<AcceptedInstructorInvitation> HandleAsync(
        AcceptInstructorInvitationCommand command,
        CancellationToken cancellationToken)
    {
        var invitation = await _invitations
            .FindByTokenAsync(new InstructorInvitationToken(command.Token), cancellationToken)
            .ConfigureAwait(false)
            ?? throw new InvalidOperationException("practitioner.instructor_invitation_not_found");

        var now = _clock.GetUtcNow();

        // The invitation's own state first: a spent, revoked or lapsed link must be reported as that,
        // not as a duplicate collaboration that only exists because the link WAS spent.
        invitation.EnsureAcceptable(now);

        // Checked before the invitation is spent: refusing afterwards would burn the link for a person who
        // is already on this roster and has nothing to gain from a second collaboration.
        var existing = await _collaborations.GetByActorAsync(command.ActorId, cancellationToken).ConfigureAwait(false);
        if (existing.Any(c => c.TenantId == invitation.TenantId
                && c.Status is CollaborationStatus.Invited or CollaborationStatus.Active or CollaborationStatus.Paused))
            throw new InvalidOperationException("practitioner.collaboration_already_exists");

        invitation.Accept(command.ActorId, now);

        var profile = await _profiles.FindByActorAsync(command.ActorId, cancellationToken).ConfigureAwait(false);
        if (profile is null)
        {
            profile = await FreeSlugProfileFactory
                .CreateAsync(_profiles, command.ActorId, invitation.InviteeName, cancellationToken)
                .ConfigureAwait(false);
            await _profiles.AddAsync(profile, cancellationToken).ConfigureAwait(false);
        }

        var collaboration = StudioCollaboration.Invite(
            invitation.TenantId,
            command.ActorId,
            profile.Id,
            CollaborationParty.Studio(invitation.TenantId),
            invitation.TargetStudioInstructorId);
        collaboration.Accept(CollaborationParty.Practitioner(command.ActorId));

        await _collaborations.AddAsync(collaboration, cancellationToken).ConfigureAwait(false);
        await _invitations.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return new AcceptedInstructorInvitation(invitation.TenantId, invitation.TargetStudioInstructorId);
    }
}
