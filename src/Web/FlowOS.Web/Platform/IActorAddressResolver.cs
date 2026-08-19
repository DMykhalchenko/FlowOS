// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.AspNetCore.Identity;

namespace FlowOS.Web.Platform;

/// <summary>
/// The email address on a person's own account, read NOW (#3915).
/// </summary>
/// <remarks>
/// The dispatch workers resolve a recipient's address at send time and that is right for almost
/// everything: an address read late is an address that is current. The exception is a message whose
/// subject may not exist by the time it is sent — a caller that needs the address as of the moment it
/// decided to write asks here, and puts the answer on the notification itself.
/// </remarks>
public interface IActorAddressResolver
{
    /// <summary>Null when no account holds this id, or it has no address.</summary>
    Task<string?> ResolveEmailAsync(PlatformActorId actorId, CancellationToken cancellationToken);
}

internal sealed class IdentityActorAddressResolver : IActorAddressResolver
{
    private readonly UserManager<FlowOSUser> _users;

    public IdentityActorAddressResolver(UserManager<FlowOSUser> users) => _users = users;

    public async Task<string?> ResolveEmailAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        // Cross-module rule: only a Web class reads Identity (see IdentityTenantHostResolver, #3142).
        var user = await _users.FindByIdAsync(actorId.Value.ToString()).ConfigureAwait(false);
        return string.IsNullOrWhiteSpace(user?.Email) ? null : user.Email;
    }
}
