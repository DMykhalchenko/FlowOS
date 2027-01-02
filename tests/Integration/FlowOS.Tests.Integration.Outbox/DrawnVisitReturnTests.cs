// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Memberships.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

// DEC-459 against a real database: a returned visit is a deleted row of an owned collection, and the lookups by attendance translate.
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class DrawnVisitReturnTests : IClassFixture<OutboxFixture>
{
    private static readonly DateTimeOffset Now = new(2026, 3, 10, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Day = new(2026, 3, 10);

    private readonly OutboxFixture _db;

    public DrawnVisitReturnTests(OutboxFixture db) => _db = db;

    private MembershipsDbContext Memberships() => new(new DbContextOptionsBuilder<MembershipsDbContext>().UseNpgsql(_db.ConnectionString).Options);

    private static async Task<IReadOnlySet<Guid>> DrawnAsync(MembershipsDbContext db, TenantId? tenant, params Guid[] attendances)
        => await new GetDrawnVisitsQueryHandler(new MembershipRepository(db), new TeacherMembershipRepository(db))
            .HandleAsync(new GetDrawnVisitsQuery(tenant, attendances), CancellationToken.None);

    private static async Task<bool> ReturnAsync(MembershipsDbContext db, TenantId? tenant, Guid attendance)
        => await new GiveBackVisitHandler(new MembershipRepository(db), new TeacherMembershipRepository(db), TimeProvider.System)
            .HandleAsync(new GiveBackVisitCommand(tenant, attendance), CancellationToken.None);

    [Fact]
    public async Task TheStudiosVisit_IsFoundByItsAttendance_ReturnedOnce_AndOnlyToThatStudio()
    {
        var tenant = TenantId.New();
        var attendance = Guid.NewGuid();
        var membership = Membership.Create(tenant, MembershipClientId.New(), "Базовий", 4,
            new DateTimeOffset(2026, 3, 1, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 3, 31, 0, 0, 0, TimeSpan.Zero));
        membership.TryConsumeVisit(attendance, Guid.NewGuid(), Day, Now);
        await using (var write = Memberships())
        {
            write.Memberships.Add(membership);
            await write.SaveChangesAsync();
        }

        await using (var read = Memberships())
        {
            Assert.Equal([attendance], await DrawnAsync(read, tenant, attendance, Guid.NewGuid()));
            Assert.Empty(await DrawnAsync(read, TenantId.New(), attendance));
        }

        await using (var other = Memberships())
            Assert.False(await ReturnAsync(other, TenantId.New(), attendance));
        await using (var give = Memberships())
            Assert.True(await ReturnAsync(give, tenant, attendance));
        await using (var again = Memberships())
            Assert.False(await ReturnAsync(again, tenant, attendance));

        await using var after = Memberships();
        var stored = await after.Memberships.SingleAsync(m => m.Id == membership.Id);
        Assert.Equal(4, stored.RemainingVisits);
        Assert.Empty(stored.ConsumedVisits);
    }

    [Fact]
    public async Task TheTeachersVisit_IsFoundAndReturned_ForAClassWithNoStudio()
    {
        var teacher = PlatformActorId.New();
        var attendance = Guid.NewGuid();
        var abonement = TeacherMembershipPlan.Create(teacher, "Пакет", 8, false, 30, 80000, Now).Sell(PlatformActorId.New(), Day, Now);
        abonement.TryRedeemVisit(attendance, teacher, Day, Now);
        await using (var write = Memberships())
        {
            write.TeacherMemberships.Add(abonement);
            await write.SaveChangesAsync();
        }

        await using (var read = Memberships())
            Assert.Equal([attendance], await DrawnAsync(read, null, attendance));
        await using (var give = Memberships())
            Assert.True(await ReturnAsync(give, null, attendance));

        await using var after = Memberships();
        var stored = await after.TeacherMemberships.SingleAsync(m => m.Id == abonement.Id);
        Assert.Equal(8, stored.RemainingVisits);
        Assert.Empty(stored.ConsumedVisits);
    }
}
