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

namespace FlowOS.Tests.Integration.Memberships.Domain;

// #9266 (DEC-417) — a package never crosses the owner boundary (DEC-276 G1), one test per direction, and the application
// handlers run against the real repository. In-memory: these prove which rows a read can reach, not the unique index.
public sealed class TeacherMembershipIsolationTests
{
    private static readonly DateOnly Today = new(2026, 11, 18);
    private readonly FixedClock _time = new(new DateTimeOffset(2026, 11, 18, 10, 0, 0, TimeSpan.Zero));

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static MembershipsDbContext NewContext(string name) =>
        new(new DbContextOptionsBuilder<MembershipsDbContext>().UseInMemoryDatabase(name).Options);

    [Fact]
    public async Task TeacherRead_NeverReturnsAStudiosMembershipOfTheSamePerson()
    {
        var name = Guid.NewGuid().ToString();
        var teacher = PlatformActorId.New();
        var student = PlatformActorId.New();
        await using var db = NewContext(name);
        var studio = Membership.Create(TenantId.New(), new MembershipClientId(student.Value), "Studio pack", 8,
            _time.GetUtcNow().AddDays(-1), _time.GetUtcNow().AddDays(30));
        db.Add(studio);
        await db.SaveChangesAsync();

        var repository = new TeacherMembershipRepository(db);
        var read = await new GetTeacherMembershipsForStudentsHandler(repository)
            .HandleAsync(new GetTeacherMembershipsForStudentsQuery(teacher, [student]), default);

        Assert.Empty(read);
    }

    [Fact]
    public async Task StudioRead_NeverReturnsATeachersPackage()
    {
        var name = Guid.NewGuid().ToString();
        var teacher = PlatformActorId.New();
        var student = PlatformActorId.New();
        var tenant = TenantId.New();
        await using var db = NewContext(name);
        var teachers = new TeacherMembershipRepository(db);
        var plan = await new CreateTeacherMembershipPlanHandler(teachers, _time)
            .HandleAsync(new CreateTeacherMembershipPlanCommand(teacher, "Пакет 4", 4, false, 30, 80000), default);
        await new SellTeacherMembershipHandler(teachers, _time)
            .HandleAsync(new SellTeacherMembershipCommand(teacher, new MembershipPlanId(plan.Id), student, Today), default);

        var studio = new MembershipRepository(db);
        Assert.Empty(await studio.GetByClientsAsync(tenant, [new MembershipClientId(student.Value)], default));
        Assert.Empty(await new MembershipPlanRepository(db).GetAllAsync(tenant, default));
        Assert.Empty(await db.Memberships.ToListAsync());
        Assert.Empty(await db.MembershipPlans.ToListAsync());
    }

    [Fact]
    public async Task AnotherTeacher_CannotSellOrRedeemSomeoneElsesPackage()
    {
        var name = Guid.NewGuid().ToString();
        var owner = PlatformActorId.New();
        var other = PlatformActorId.New();
        var student = PlatformActorId.New();
        await using var db = NewContext(name);
        var repository = new TeacherMembershipRepository(db);
        var plan = await new CreateTeacherMembershipPlanHandler(repository, _time)
            .HandleAsync(new CreateTeacherMembershipPlanCommand(owner, "Пакет", 4, false, 30, 80000), default);
        var sold = await new SellTeacherMembershipHandler(repository, _time)
            .HandleAsync(new SellTeacherMembershipCommand(owner, new MembershipPlanId(plan.Id), student, Today), default);

        var sell = await Assert.ThrowsAsync<InvalidOperationException>(() => new SellTeacherMembershipHandler(repository, _time)
            .HandleAsync(new SellTeacherMembershipCommand(other, new MembershipPlanId(plan.Id), student, Today), default));
        var redeem = await Assert.ThrowsAsync<InvalidOperationException>(() => new RedeemTeacherMembershipVisitHandler(repository, _time)
            .HandleAsync(new RedeemTeacherMembershipVisitCommand(other, new MembershipId(sold.Id), Guid.NewGuid(), Today), default));

        Assert.Equal("membership.plan_not_found", sell.Message);
        Assert.Equal("membership.not_found", redeem.Message);
    }

    [Fact]
    public async Task Redeem_OnTheOwnersClass_TakesAVisitAndTheTeachersReadShowsIt()
    {
        var name = Guid.NewGuid().ToString();
        var teacher = PlatformActorId.New();
        var student = PlatformActorId.New();
        await using var db = NewContext(name);
        var repository = new TeacherMembershipRepository(db);
        var plan = await new CreateTeacherMembershipPlanHandler(repository, _time)
            .HandleAsync(new CreateTeacherMembershipPlanCommand(teacher, "Пакет 4", 4, false, 30, 80000), default);
        var sold = await new SellTeacherMembershipHandler(repository, _time)
            .HandleAsync(new SellTeacherMembershipCommand(teacher, new MembershipPlanId(plan.Id), student, Today), default);

        await new RedeemTeacherMembershipVisitHandler(repository, _time)
            .HandleAsync(new RedeemTeacherMembershipVisitCommand(teacher, new MembershipId(sold.Id), Guid.NewGuid(), Today), default);

        var read = await new GetTeacherMembershipsForStudentsHandler(repository)
            .HandleAsync(new GetTeacherMembershipsForStudentsQuery(teacher, [student]), default);
        Assert.Equal(3, Assert.Single(read).RemainingVisits);
    }
}
