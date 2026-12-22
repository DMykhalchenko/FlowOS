// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.AspNetCore.Identity;

namespace FlowOS.Web.Account;

public interface IPersonalInfoIdentityClient
{
    // Null means the account no longer exists — distinct from a non-null snapshot with no link set.
    // The old direct UserManager.GetUserAsync call this replaced bailed OnInitializedAsync entirely on
    // a vanished user (a circuit that outlived an account deletion); collapsing that into "no link"
    // would have silently kept loading/showing this actor's other profile data instead (#5720 review).
    Task<PersonalInfoSnapshot?> GetSnapshotAsync(Guid userId, CancellationToken cancellationToken);

    // Null link clears the field. Returns null when the account no longer exists (caller no-ops,
    // matching UpdateAsync's own silent-skip behaviour for a vanished user).
    Task<IdentityResult?> SetSocialMediaLinkAsync(Guid userId, SocialMediaLink? link, CancellationToken cancellationToken);
}

public sealed record PersonalInfoSnapshot(string? SocialMediaLink);
