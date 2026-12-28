// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Memberships.Infrastructure.Persistence;

public sealed class MembershipInviteRepository : IMembershipInviteRepository
{
    private readonly MembershipsDbContext _db;

    public MembershipInviteRepository(MembershipsDbContext db) => _db = db;

    public Task<MembershipInvite?> FindByCodeAsync(GiftCode code, CancellationToken cancellationToken) =>
        _db.MembershipInvites.SingleOrDefaultAsync(i => i.Code == code, cancellationToken);

    public async Task<IReadOnlyList<MembershipInvite>> GetByActorAsync(PlatformActorId actor, CancellationToken cancellationToken) =>
        await _db.MembershipInvites.Where(i => i.InvitedBy == actor || i.AcceptedBy == actor).OrderBy(i => i.Id).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task AddAsync(MembershipInvite invite, CancellationToken cancellationToken)
    {
        _db.MembershipInvites.Add(invite);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => _db.SaveChangesAsync(cancellationToken);
}
