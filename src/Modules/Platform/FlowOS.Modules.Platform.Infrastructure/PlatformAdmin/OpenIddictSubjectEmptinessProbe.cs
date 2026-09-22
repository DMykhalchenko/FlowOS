// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using OpenIddict.EntityFrameworkCore.Models;

namespace FlowOS.Modules.Platform.Infrastructure.PlatformAdmin;

/// <summary>
/// #5879 second slice, one of the "settled before code" sources the spec named. OpenIddict owns its own
/// schema (<c>OpenIddictTokens</c>/<c>OpenIddictAuthorizations</c>, mapped in
/// <see cref="PlatformDbContext"/>); its <c>Subject</c> column stores the ASP.NET Identity user id as a
/// string, so this probe is not a domain-entity read like the others and is named as an explicit,
/// non-domain source in the registry-completeness test rather than found by reflection.
///
/// This is also the registry's <see cref="IsIdentitySignal"/> — every signed-in operator holds at least
/// one OpenIddict token, so it is the one source the control check can rely on being non-zero for the
/// account running the check, independent of what else the operator's own account has done.
/// </summary>
public sealed class OpenIddictSubjectEmptinessProbe : IEmptinessProbe
{
    private readonly PlatformDbContext _db;

    public OpenIddictSubjectEmptinessProbe(PlatformDbContext db) => _db = db;

    public string SourceName => "Platform.OpenIddictToken";

    public bool IsIdentitySignal => true;

    public async Task<ProbeAnswer> ProbeAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var subject = actorId.Value.ToString();
        var any = await _db.Set<OpenIddictEntityFrameworkCoreToken>()
            .AnyAsync(t => t.Subject == subject, cancellationToken)
            .ConfigureAwait(false);
        return any ? ProbeAnswer.NonZero : ProbeAnswer.Zero;
    }
}
