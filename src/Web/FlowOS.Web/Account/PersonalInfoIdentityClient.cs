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

// #5720 — PersonalInfoSettingsBody used to inject UserManager<FlowOSUser> directly, which sits on the
// circuit-scoped PlatformDbContext: a sibling component's own UserManager/DbContext call on the same
// circuit could race it (InvalidOperationException: "a second operation was started on this context
// instance", the #2453 / ADR-0014 hazard). Each operation here resolves UserManager from a fresh DI
// child scope instead — same pattern as ActiveFacetClient/PasskeyPromptClient.
public sealed class PersonalInfoIdentityClient : IPersonalInfoIdentityClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public PersonalInfoIdentityClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<PersonalInfoSnapshot?> GetSnapshotAsync(Guid userId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();

        var user = await users.FindByIdAsync(userId.ToString()).ConfigureAwait(false);
        return user is null ? null : new PersonalInfoSnapshot(user.SocialMediaLink?.Value);
    }

    public async Task<IdentityResult?> SetSocialMediaLinkAsync(Guid userId, SocialMediaLink? link, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();

        var user = await users.FindByIdAsync(userId.ToString()).ConfigureAwait(false);
        if (user is null)
            return null;

        if (link is null)
            user.ClearSocialMediaLink();
        else
            user.SetSocialMediaLink(link.Value);

        return await users.UpdateAsync(user).ConfigureAwait(false);
    }
}
