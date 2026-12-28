// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Memberships.Infrastructure.Persistence;
using FlowOS.Tests.TestKit;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

// DEC-451 (#13667) — the members table and the shared read on a real PostgreSQL: the query is translated SQL and the person index is unique.
[Trait("Category", "RequiresContainer")]
public sealed class SharedMembershipPostgresTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 11, 20, 9, 0, 0, TimeSpan.Zero);

    private readonly SharedPostgresContainer _postgres = new();
    private readonly string _databaseName = "flowos_shared_membership_test_" + Guid.NewGuid().ToString("N");
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        await _postgres.InitializeAsync();
        await _postgres.EnsureDatabaseAsync(_databaseName);
        _connectionString = _postgres.GetConnectionString(_databaseName);
        await using var context = NewContext();
        await context.Database.MigrateAsync();
    }

    public async ValueTask DisposeAsync() => await _postgres.DisposeAsync();

    private MembershipsDbContext NewContext()
        => new(new DbContextOptionsBuilder<MembershipsDbContext>().UseNpgsql(_connectionString).Options);

    [Fact]
    public async Task AMembersVisit_IsStoredWithTheirName_AndARemovedMemberNoLongerFindsIt()
    {
        var tenant = TenantId.New();
        var member = MembershipClientId.New();
        var membership = Membership.Create(tenant, MembershipClientId.New(), "Family", 8, Now, Now.AddDays(30), purchasedAt: Now, seats: 2);

        await using (var context = NewContext())
        {
            membership.AddMember(member, isChild: false, Now);
            context.Add(membership);
            await context.SaveChangesAsync();
        }

        await using (var context = NewContext())
        {
            var found = Assert.Single(await new MembershipRepository(context).GetSharedWithClientAsync(tenant, member, CancellationToken.None));
            Assert.True(found.TryConsumeVisit(Guid.NewGuid(), Guid.NewGuid(), new DateOnly(2026, 11, 20), Now, member));
            await context.SaveChangesAsync();
        }

        await using (var context = NewContext())
        {
            var repository = new MembershipRepository(context);
            var found = Assert.Single(await repository.GetSharedWithClientAsync(tenant, member, CancellationToken.None));
            Assert.Equal(7, found.RemainingVisits);
            Assert.Equal(member.Value, Assert.Single(found.ConsumedVisits).MemberClientId);

            found.RemoveMember(member, Now);
            await context.SaveChangesAsync();
            Assert.Empty(await repository.GetSharedWithClientAsync(tenant, member, CancellationToken.None));
        }
    }

    [Fact]
    public async Task AnInviteLink_AddsOnePerson_AndCannotBeUsedTwice()
    {
        var tenant = TenantId.New();
        var owner = MembershipClientId.New();
        var guest = MembershipClientId.New();
        var clock = new FixedClock(Now);
        var membership = Membership.Create(tenant, owner, "Family", 8, Now, Now.AddDays(30), purchasedAt: Now, seats: 3);
        await using (var context = NewContext())
        {
            context.Add(membership);
            await context.SaveChangesAsync();
        }

        GiftCode code;
        await using (var context = NewContext())
        {
            code = await new CreateMembershipInviteHandler(new MembershipRepository(context), new MembershipInviteRepository(context), clock)
                .HandleAsync(new CreateMembershipInviteCommand(tenant, membership.Id, owner, PlatformActorId.New()), CancellationToken.None);
        }

        var person = PlatformActorId.New();
        await using (var context = NewContext())
        {
            await new AcceptMembershipInviteHandler(new MembershipRepository(context), new MembershipInviteRepository(context), clock)
                .HandleAsync(new AcceptMembershipInviteCommand(code, guest, person), CancellationToken.None);
        }

        await using (var context = NewContext())
        {
            Assert.Single(await new MembershipRepository(context).GetSharedAcrossTenantsAsync([guest], CancellationToken.None));
            Assert.Single(await new MembershipInviteRepository(context).GetByActorAsync(person, CancellationToken.None));
            var handler = new AcceptMembershipInviteHandler(new MembershipRepository(context), new MembershipInviteRepository(context), clock);
            var again = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                handler.HandleAsync(new AcceptMembershipInviteCommand(code, MembershipClientId.New(), PlatformActorId.New()), CancellationToken.None));
            Assert.Equal("membership.invite_unavailable", again.Message);
        }
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
