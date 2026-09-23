// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.CRM.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.CRM.Infrastructure.PlatformAdmin;

/// <summary>#6064. Any <c>ClientInvitation</c> the actor accepted (<c>AcceptedBy</c>) — a real action on the person's own account, not audit-of-audit.</summary>
public sealed class ClientInvitationEmptinessProbe : IEmptinessProbe
{
    private readonly CrmDbContext _db;

    public ClientInvitationEmptinessProbe(CrmDbContext db) => _db = db;

    public string SourceName => "CRM.ClientInvitation";

    public async Task<ProbeAnswer> ProbeAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var any = await _db.ClientInvitations
            .AnyAsync(i => i.AcceptedBy == actorId, cancellationToken)
            .ConfigureAwait(false);
        return any ? ProbeAnswer.NonZero : ProbeAnswer.Zero;
    }
}
