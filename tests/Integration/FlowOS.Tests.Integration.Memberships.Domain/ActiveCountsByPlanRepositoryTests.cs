// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Memberships.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Memberships.Domain;

// #10946 — «N активних» of the kinds list, against the real repository: tenant-scoped, per source kind, Active and not past the last day; a membership with no kind is not counted.
public sealed class ActiveCountsByPlanRepositoryTests
{
    private static readonly DateOnly Today = new(2026, 11, 19);
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly MembershipClientId Client = MembershipClientId.New();

    private static DateTimeOffset At(int days) => new(Today.AddDays(days).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);

    private static Membership Make(TenantId tenant, int daysLeft, Guid? plan) =>
        Membership.Create(tenant, Client, "m", 8, At(-30), At(daysLeft), sourcePlanId: plan);

    [Fact]
    public async Task CountsActiveRunningMemberships_PerSourceKind_InsideTheTenant()
    {
        var db = new MembershipsDbContext(new DbContextOptionsBuilder<MembershipsDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var paused = Make(Tenant, 20, a);
        paused.Suspend("pause");
        db.AddRange(
            Make(Tenant, 20, a), Make(Tenant, 0, a), Make(Tenant, 5, b), Make(Tenant, 5, null),
            Make(Tenant, -1, a), paused, Make(TenantId.New(), 20, a));
        await db.SaveChangesAsync();

        var counts = await new MembershipRepository(db).CountActiveBySourcePlanAsync(Tenant, At(0), CancellationToken.None);

        Assert.Equal(2, counts[a]);   // the one with a day left and the one ending today; not the lapsed, not the paused, not the other tenant's
        Assert.Equal(1, counts[b]);
        Assert.Equal(2, counts.Count);
    }
}
