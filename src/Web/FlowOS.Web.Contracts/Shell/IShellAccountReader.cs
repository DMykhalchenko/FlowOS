// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Web.Shell;

// What the shell's account key needs to know about the signed-in person, read in one call: the display name (the practitioner profile's first, then the student's), the public profile address (only for an ACTIVE practitioner profile, #6696), the confirmed e-mail (read only when there is no name, #12190) and the avatar's media key.
public sealed record ShellAccount(string? DisplayName, string? PublicProfileHref, string? ConfirmedEmail, string? AvatarRef);

public interface IShellAccountReader
{
    Task<ShellAccount> ReadAsync(PlatformActorId actorId, CancellationToken cancellationToken);
}
