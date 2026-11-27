// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;

namespace FlowOS.Modules.Memberships.Infrastructure.Persistence;

public sealed class MembershipGiftRepository : IMembershipGiftRepository
{
    private readonly MembershipsDbContext _db;
    public MembershipGiftRepository(MembershipsDbContext db) => _db = db;

    public Task AddAsync(MembershipGift gift, CancellationToken cancellationToken)
    {
        _db.MembershipGifts.Add(gift);
        return Task.CompletedTask;
    }
}
