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
    PractitionerProfileId ProfileId);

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

        var collaboration = StudioCollaboration.Invite(
            command.TenantId,
            command.PractitionerActorId,
            command.ProfileId);

        await _collaborationRepository.AddAsync(collaboration, cancellationToken).ConfigureAwait(false);
        await _collaborationRepository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return CollaborationDto.From(collaboration);
    }
}
