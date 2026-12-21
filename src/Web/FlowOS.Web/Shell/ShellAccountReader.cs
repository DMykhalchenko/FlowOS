// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Account;
using FlowOS.Web.Components;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Profile;
using FlowOS.Web.Student;

namespace FlowOS.Web.Shell;

internal sealed class ShellAccountReader(
    IPractitionerClient practitioners,
    IStudentClient students,
    IAccountIdentityReader identities,
    IPersonAvatarClient avatars) : IShellAccountReader
{
    public async Task<ShellAccount> ReadAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var practitioner = await practitioners.GetOwnProfileAsync(actorId, cancellationToken);
        var student = practitioner is null ? await students.GetOwnProfileAsync(actorId, cancellationToken) : null;
        var who = practitioner?.DisplayName ?? student?.DisplayName;
        var confirmedEmail = who is null ? (await identities.ReadAsync(actorId, cancellationToken))?.ConfirmedEmail : null;
        var face = await avatars.GetAsync(actorId, cancellationToken);
        return new ShellAccount(who, AccountSurface.PublicProfileHrefOf(practitioner), confirmedEmail, face);
    }
}
