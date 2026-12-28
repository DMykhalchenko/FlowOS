// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Memberships.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Migrations;

// #11580 — an account merge must carry what the person bought or was given: the teacher's plans and packages (as the teacher and as the student), and the gifts bought or activated. Proved against a real database:
// the reads that find the retired actor's rows and the one save that moves them are what a double cannot show. Each «moved» has a control beside it that is not the retired actor's, and a second run changes nothing.
[Trait("Category", "RequiresContainer")]
[Collection(MigrationsPostgresCollection.Name)]
public sealed class MoveMembershipsOnMergeTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);

    private readonly PlatformActorId _retired = PlatformActorId.New();
    private readonly PlatformActorId _survivor = PlatformActorId.New();
    private readonly PlatformActorId _other = PlatformActorId.New();
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"flowos_move_memberships_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
        await using var ctx = new MembershipsDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<MembershipsDbContext> Options() => new DbContextOptionsBuilder<MembershipsDbContext>().UseNpgsql(_connectionString).Options;

    private async Task RunMergeAsync()
    {
        await using var ctx = new MembershipsDbContext(Options());
        var handler = new MoveMembershipsOnMergeHandler(new TeacherMembershipRepository(ctx), new MembershipGiftRepository(ctx), new MembershipPurchaseRepository(ctx), new MembershipInviteRepository(ctx));
        await handler.HandleAsync(new MoveMembershipsOnMergeCommand(_survivor.Value, _retired.Value), CancellationToken.None);
    }

    [Fact]
    public async Task TheTeachersPlansAndPackages_AndTheStudentsOwn_FollowTheSurvivor_AndAnotherActorsStayPut()
    {
        var retiredPlan = TeacherMembershipPlan.Create(_retired, "Моя", 4, false, 30, 100_000, Now);
        var otherPlan = TeacherMembershipPlan.Create(_other, "Чужа", 4, false, 30, 100_000, Now);
        var soldByRetired = otherPlan.Sell(_other, new DateOnly(2026, 12, 1), Now);   // a package of ANOTHER teacher to ANOTHER student: a control
        var soldByRetiredTeacher = retiredPlan.Sell(_other, new DateOnly(2026, 12, 1), Now);
        var heldByRetiredStudent = otherPlan.Sell(_retired, new DateOnly(2026, 12, 1), Now);
        var saleByRetiredTeacher = retiredPlan.StartSale(_other, new DateOnly(2026, 12, 1), Now);   // #12666 — a sale awaiting payment moves too
        var saleToRetiredStudent = otherPlan.StartSale(_retired, new DateOnly(2026, 12, 1), Now);
        var saleControl = otherPlan.StartSale(_survivor, new DateOnly(2026, 12, 1), Now);

        await using (var ctx = new MembershipsDbContext(Options()))
        {
            ctx.AddRange(retiredPlan, otherPlan, soldByRetired, soldByRetiredTeacher, heldByRetiredStudent, saleByRetiredTeacher, saleToRetiredStudent, saleControl);
            await ctx.SaveChangesAsync();
        }

        await RunMergeAsync();
        await RunMergeAsync();

        await using var verify = new MembershipsDbContext(Options());
        Assert.Equal(_survivor, (await verify.TeacherMembershipPlans.SingleAsync(p => p.Id == retiredPlan.Id)).ActorId);
        Assert.Equal(_other, (await verify.TeacherMembershipPlans.SingleAsync(p => p.Id == otherPlan.Id)).ActorId);

        var teacherSide = await verify.TeacherMemberships.SingleAsync(m => m.Id == soldByRetiredTeacher.Id);
        Assert.Equal((_survivor, _other), (teacherSide.ActorId, teacherSide.StudentId));

        var studentSide = await verify.TeacherMemberships.SingleAsync(m => m.Id == heldByRetiredStudent.Id);
        Assert.Equal((_other, _survivor), (studentSide.ActorId, studentSide.StudentId));

        var control = await verify.TeacherMemberships.SingleAsync(m => m.Id == soldByRetired.Id);
        Assert.Equal((_other, _other), (control.ActorId, control.StudentId));

        var saleTeacherSide = await verify.TeacherMembershipSales.SingleAsync(x => x.Id == saleByRetiredTeacher.Id);
        Assert.Equal((_survivor, _other), (saleTeacherSide.ActorId, saleTeacherSide.StudentId));
        var saleStudentSide = await verify.TeacherMembershipSales.SingleAsync(x => x.Id == saleToRetiredStudent.Id);
        Assert.Equal((_other, _survivor), (saleStudentSide.ActorId, saleStudentSide.StudentId));
        var saleUntouched = await verify.TeacherMembershipSales.SingleAsync(x => x.Id == saleControl.Id);
        Assert.Equal((_other, _survivor), (saleUntouched.ActorId, saleUntouched.StudentId));
    }

    [Fact]
    public async Task TheGiftsBought_AndActivated_AndTheirPurchases_FollowTheSurvivor_AndAnotherBuyersStayPut()
    {
        var tenant = TenantId.New();
        var plan = MembershipPlan.Create(tenant, "8 visits", 8, false, 60, 160_000, giftValidMonths: 6);
        var boughtByRetired = MembershipPurchase.RequestGift(plan, MembershipClientId.New(), _retired, "Марія", null, Now);
        var giftBoughtByRetired = boughtByRetired.IssueGift(GiftCode.New(), Now, TimeZoneInfo.Utc, Now);
        var boughtByOther = MembershipPurchase.RequestGift(plan, MembershipClientId.New(), _other, "Ірина", null, Now);
        var giftOfOther = boughtByOther.IssueGift(GiftCode.New(), Now, TimeZoneInfo.Utc, Now);
        giftOfOther.Activate(_retired, MembershipId.New(), Now);   // activated BY the retired account, bought by another

        await using (var ctx = new MembershipsDbContext(Options()))
        {
            ctx.AddRange(plan, boughtByRetired, boughtByOther);
            ctx.AddRange(giftBoughtByRetired, giftOfOther);
            await ctx.SaveChangesAsync();
        }

        await RunMergeAsync();
        await RunMergeAsync();

        await using var verify = new MembershipsDbContext(Options());
        var bought = await verify.MembershipGifts.SingleAsync(g => g.Id == giftBoughtByRetired.Id);
        Assert.Equal(_survivor, bought.Buyer);
        Assert.Equal(_survivor, (await verify.MembershipPurchases.SingleAsync(p => p.Id == boughtByRetired.Id)).GiftBuyer);

        var activated = await verify.MembershipGifts.SingleAsync(g => g.Id == giftOfOther.Id);
        Assert.Equal((_other, _survivor), (activated.Buyer, activated.ActivatedBy));
        Assert.Equal(_other, (await verify.MembershipPurchases.SingleAsync(p => p.Id == boughtByOther.Id)).GiftBuyer);
    }
}
