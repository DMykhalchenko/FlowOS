// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Memberships.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Memberships.Domain;

// #7332 — the SQL cut under GetExpiringMembershipsQuery, against the real repository: tenant-scoped, Active only,
// not past the last day, and either ending inside the horizon or count-based with the last visit left.
public sealed class ExpiringCandidatesRepositoryTests
{
    private static readonly DateOnly Today = new(2026, 6, 10);
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly MembershipClientId Client = MembershipClientId.New();

    private static DateTimeOffset At(int days) => new(Today.AddDays(days).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);

    private static Membership Make(TenantId tenant, string name, int visits, int daysLeft, bool unlimited = false) =>
        Membership.Create(tenant, Client, name, visits, At(-30), At(daysLeft), unlimited);

    [Fact]
    public async Task ExpiringQuery_AgainstTheRepository_IsTenantScoped_AndAppliesTheSingleRule()
    {
        var db = new MembershipsDbContext(new DbContextOptionsBuilder<MembershipsDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var paused = Make(Tenant, "paused", 9, 3);
        paused.Suspend("pause");
        db.AddRange(
            Make(Tenant, "in7", 9, 7), Make(Tenant, "in8", 9, 8), Make(Tenant, "last-visit", 1, 90),
            Make(Tenant, "two-visits", 2, 90), Make(Tenant, "unlimited-far", 0, 90, unlimited: true),
            Make(Tenant, "lapsed", 9, -1), paused, Make(TenantId.New(), "other-tenant", 1, 2));
        await db.SaveChangesAsync();

        var result = await new GetExpiringMembershipsQueryHandler(new MembershipRepository(db))
            .HandleAsync(new GetExpiringMembershipsQuery(Tenant, Today), CancellationToken.None);

        Assert.Equal(["in7", "last-visit"], result.Select(r => r.PlanName));
    }
}
