// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Ports;
using FlowOS.Modules.Practitioner.Application.Queries;

namespace FlowOS.Modules.Practitioner.Application.Commands;

public sealed record ErasePractitionerProfileCommand(PlatformActorId Actor);

// #12080 (owner, 04.12) — a deleted account's practitioner profile: Deleted at once, what the person wrote about themselves erased with the name, the photos gone from storage, the address freed
// (PractitionerProfile.EraseForAccountDeletion). The files are deleted BEFORE the profile is saved: a failure leaves the profile as it was, so a redelivery finds the photos again, and deleting a file twice is
// harmless. Quiet for an actor with no profile, and for one already erased.
public sealed class ErasePractitionerProfileHandler
{
    private readonly IPractitionerProfileRepository _profiles;
    private readonly IPractitionerPhotoFiles _photos;
    private readonly TimeProvider _clock;

    public ErasePractitionerProfileHandler(IPractitionerProfileRepository profiles, IPractitionerPhotoFiles photos, TimeProvider clock)
    {
        _profiles = profiles;
        _photos = photos;
        _clock = clock;
    }

    /// <summary>True when a profile was erased by this call.</summary>
    public async Task<bool> HandleAsync(ErasePractitionerProfileCommand command, CancellationToken cancellationToken)
    {
        var profile = await _profiles.FindByActorAsync(command.Actor, cancellationToken).ConfigureAwait(false);
        if (profile is null || profile.IsErased)
            return false;

        if (profile.Gallery.Count > 0)
            await _photos.DeleteAsync([.. profile.Gallery], cancellationToken).ConfigureAwait(false);

        profile.EraseForAccountDeletion(_clock.GetUtcNow());
        await _profiles.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }
}
