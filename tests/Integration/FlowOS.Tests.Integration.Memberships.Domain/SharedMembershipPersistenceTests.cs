// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Memberships.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Memberships.Domain;

// DEC-451 (#13667)
public sealed class SharedMembershipPersistenceTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 20, 9, 0, 0, TimeSpan.Zero);

    private static MembershipsDbContext NewContext(string dbName) =>
        new(new DbContextOptionsBuilder<MembershipsDbContext>().UseInMemoryDatabase(dbName).Options);

    [Fact]
    public async Task AMember_SurvivesAReload_AndFindsTheMembershipInTheirOwnTenantOnly()
    {
        var dbName = Guid.NewGuid().ToString();
        var tenant = TenantId.New();
        var member = MembershipClientId.New();
        var membership = Membership.Create(tenant, MembershipClientId.New(), "Family", 8, Now, Now.AddDays(30), purchasedAt: Now, seats: 2);

        using (var db = NewContext(dbName))
        {
            db.Add(membership);
            await db.SaveChangesAsync();
        }

        using (var db = NewContext(dbName))
        {
            var loaded = db.Memberships.Single(m => m.Id == membership.Id);
            loaded.AddMember(member, isChild: false, Now);
            await db.SaveChangesAsync();
        }

        using (var db = NewContext(dbName))
        {
            var repository = new MembershipRepository(db);

            var found = Assert.Single(await repository.GetSharedWithClientAsync(tenant, member, CancellationToken.None));
            Assert.Equal(2, found.Seats);
            Assert.True(found.IsUsedBy(member));
            Assert.Empty(await repository.GetByClientAsync(tenant, member, 0, 10, CancellationToken.None));
            Assert.Empty(await repository.GetSharedWithClientAsync(TenantId.New(), member, CancellationToken.None));
        }
    }
}
