// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Domain.Collaborations;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;

namespace FlowOS.Modules.Practitioner.Application.Commands;

public sealed record InviteCollaborationCommand(
    TenantId TenantId,
    PlatformActorId PractitionerActorId,
    PractitionerProfileId ProfileId,
    // #5544 — the inviter's own identities. StudioCollaboration.Invite resolves which side they are and
    // records it as InitiatedBy, because since #4785 an invitation travels in both directions and nothing
    // downstream can tell the two apart afterwards.
    CollaborationParty InvitedBy,
    // #4456 — opaque host designation: "this invite is for that existing, unlinked StudioInstructor
    // placeholder row". Raw Guid, not Scheduling's StudioInstructorId — Practitioner cannot reference
    // Scheduling. Null = no placeholder designated (today's create-or-link-by-actor behaviour).
    Guid? TargetStudioInstructorId = null);

public sealed class InviteCollaborationHandler
{
    private readonly IStudioCollaborationRepository _collaborationRepository;
    private readonly IPractitionerProfileRepository _profileRepository;

    public InviteCollaborationHandler(
        IStudioCollaborationRepository collaborationRepository,
        IPractitionerProfileRepository profileRepository)
    {
        _collaborationRepository = collaborationRepository;
        _profileRepository = profileRepository;
    }

    public async Task<CollaborationDto> HandleAsync(
        InviteCollaborationCommand command,
        CancellationToken cancellationToken)
    {
        var profile = await _profileRepository.FindAsync(command.ProfileId, cancellationToken)
            .ConfigureAwait(false)
            ?? throw new InvalidOperationException("practitioner.profile_not_found");

        if (profile.Status != PractitionerStatus.Active)
            throw new InvalidOperationException("practitioner.profile_not_active");

        // #2543 — a studio cannot invite the same practitioner twice. The handler had no such guard, and
        // nothing exposed that: the browse page offered NO action at all, so the second invite was never
        // pressed. It would have created a SECOND collaboration row, silently, every time. Guarding it here
        // rather than in the UI, because a rule the domain does not hold is a rule that holds until someone
        // calls the handler from anywhere else (the invite page can already do exactly this).
        //
        // Live states are the ones a new invite would duplicate — Invited (already asked) and Active/Paused
        // (already working together). A Declined / Withdrawn / Ended collaboration is finished history, and
        // asking again after a refusal is a legitimate move, not a duplicate.
        var existing = await _collaborationRepository
            .GetByActorAsync(command.PractitionerActorId, cancellationToken)
            .ConfigureAwait(false);

        if (existing.Any(c => c.TenantId == command.TenantId && IsLive(c.Status)))
            throw new InvalidOperationException("practitioner.collaboration_already_exists");

        var collaboration = StudioCollaboration.Invite(
            command.TenantId,
            command.PractitionerActorId,
            command.ProfileId,
            command.InvitedBy,
            command.TargetStudioInstructorId);

        await _collaborationRepository.AddAsync(collaboration, cancellationToken).ConfigureAwait(false);
        await _collaborationRepository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return CollaborationDto.From(collaboration);
    }

    private static bool IsLive(CollaborationStatus status) =>
        status is CollaborationStatus.Invited or CollaborationStatus.Active or CollaborationStatus.Paused;
}
