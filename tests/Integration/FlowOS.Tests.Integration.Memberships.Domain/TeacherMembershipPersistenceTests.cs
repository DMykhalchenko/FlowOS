// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Memberships.Infrastructure.PlatformAdmin;
using FlowOS.Modules.Memberships.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Memberships.Domain;

// #9266 (DEC-417) — a teacher's package is stored apart from a studio's, and the account-merge probe sees it for both the
// teacher and the student. In-memory: these prove the mapping round-trips and the probe's predicates, not the unique index
// (UseInMemoryDatabase enforces none — see ConsumedVisitPersistenceTests).
public sealed class TeacherMembershipPersistenceTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 18, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 11, 18);

    private static MembershipsDbContext NewContext(string name) =>
        new(new DbContextOptionsBuilder<MembershipsDbContext>().UseInMemoryDatabase(name).Options);

    [Fact]
    public async Task PlanAndMembership_RoundTripWithTheirOwnerAndConsumedVisit()
    {
        var name = Guid.NewGuid().ToString();
        var teacher = PlatformActorId.New();
        var student = PlatformActorId.New();
        var attendance = Guid.NewGuid();
        Guid membershipId;
        await using (var db = NewContext(name))
        {
            var plan = TeacherMembershipPlan.Create(teacher, "Пакет 4", 4, false, 30, 80000, Now);
            var membership = plan.Sell(student, Today, Now);
            membership.TryRedeemVisit(attendance, teacher, Today, Now);
            membershipId = membership.Id.Value;
            db.AddRange(plan, membership);
            await db.SaveChangesAsync();
        }

        await using var read = NewContext(name);
        var plans = await read.TeacherMembershipPlans.ToListAsync();
        var held = await read.TeacherMemberships.SingleAsync();
        Assert.Equal(teacher, Assert.Single(plans).ActorId);
        Assert.Equal(membershipId, held.Id.Value);
        Assert.Equal(student, held.StudentId);
        Assert.Equal(3, held.RemainingVisits);
        Assert.Equal(attendance, Assert.Single(held.ConsumedVisits).AttendanceId);
    }

    [Fact]
    public async Task Probe_SeesTheTeacherAndTheStudent_NotAStranger()
    {
        var name = Guid.NewGuid().ToString();
        var teacher = PlatformActorId.New();
        var student = PlatformActorId.New();
        await using var db = NewContext(name);
        var plan = TeacherMembershipPlan.Create(teacher, "Пакет", 4, false, 30, 80000, Now);
        db.AddRange(plan, plan.Sell(student, Today, Now));
        await db.SaveChangesAsync();
        var probe = new TeacherMembershipsEmptinessProbe(db);

        Assert.Equal(ProbeAnswer.NonZero, await probe.ProbeAsync(teacher, default));
        Assert.Equal(ProbeAnswer.NonZero, await probe.ProbeAsync(student, default));
        Assert.Equal(ProbeAnswer.Zero, await probe.ProbeAsync(PlatformActorId.New(), default));
    }

    [Fact]
    public async Task Probe_AnswersForASaleAwaitingPayment_ByItsTeacherAndItsStudent()
    {
        var name = Guid.NewGuid().ToString();
        var teacher = PlatformActorId.New();
        var student = PlatformActorId.New();
        await using var db = NewContext(name);
        var plan = TeacherMembershipPlan.Create(teacher, "Пакет", 4, false, 30, 80000, Now);
        var sale = plan.StartSale(student, Today, Now);
        db.Add(sale);
        await db.SaveChangesAsync();
        var probe = new TeacherMembershipsEmptinessProbe(db);

        Assert.Equal(ProbeAnswer.NonZero, await probe.ProbeAsync(teacher, default));
        Assert.Equal(ProbeAnswer.NonZero, await probe.ProbeAsync(student, default));
        Assert.Equal(ProbeAnswer.Zero, await probe.ProbeAsync(PlatformActorId.New(), default));
    }

    // #12603 — a gift order round-trips with the buyer's words and its plan's terms; only its buyer reads it, and the merge probe sees both sides.
    [Fact]
    public async Task GiftOrder_IsReadByItsBuyer_AndProbedForBothSides()
    {
        var name = Guid.NewGuid().ToString();
        var teacher = PlatformActorId.New();
        var buyer = PlatformActorId.New();
        TeacherGiftOrderId id;
        await using (var db = NewContext(name))
        {
            var plan = TeacherMembershipPlan.Create(teacher, "Пакет", 4, false, 30, 80000, Now);
            plan.SetGiftOffer(6, Now);
            var order = plan.OrderGift(buyer, "Марія", "Більше руху", Now);
            id = order.Id;
            db.AddRange(plan, order);
            await db.SaveChangesAsync();
        }

        await using var read = NewContext(name);
        var repository = new TeacherMembershipRepository(read);
        var held = await repository.FindGiftOrderAsync(id, buyer, default);
        Assert.Equal(("Марія", "Більше руху", 80000L, 6), (held!.RecipientName, held.Wish, held.PriceKopecks, held.ValidMonths));
        Assert.Null(await repository.FindGiftOrderAsync(id, teacher, default));
        Assert.Single(await repository.GetGiftOrdersInvolvingAsync(teacher, default));
        var probe = new TeacherMembershipsEmptinessProbe(read);
        Assert.Equal(ProbeAnswer.NonZero, await probe.ProbeAsync(buyer, default));
    }

    [Fact]
    public async Task Probe_IsNotAnsweredByAStudiosMembershipSharingTheActorsGuid()
    {
        var name = Guid.NewGuid().ToString();
        var actor = PlatformActorId.New();
        await using var db = NewContext(name);
        db.Add(Membership.Create(new TenantId(actor.Value), new MembershipClientId(actor.Value), "plan", 8,
            Now.AddDays(-1), Now.AddDays(30)));
        await db.SaveChangesAsync();

        Assert.Equal(ProbeAnswer.Zero, await new TeacherMembershipsEmptinessProbe(db).ProbeAsync(actor, default));
    }

    [Fact]
    public async Task Gift_RoundTripsByItsCode_AndTheProbeAndTheMergeReadSeeItsParties()
    {
        var name = Guid.NewGuid().ToString();
        var teacher = PlatformActorId.New();
        var buyer = PlatformActorId.New();
        var code = GiftCode.New();
        await using (var db = NewContext(name))
        {
            var repository = new TeacherMembershipRepository(db);
            await repository.AddGiftAsync(
                TeacherMembershipGift.Issue(teacher, MembershipPlanId.New(), "Пакет", Guid.NewGuid(), buyer, "Марія", null, 6, code, Now, TimeZoneInfo.Utc), default);
            await repository.SaveChangesAsync(default);
        }

        await using var read = NewContext(name);
        var found = await new TeacherMembershipRepository(read).FindGiftByCodeAsync(code, default);
        Assert.Equal((teacher, buyer, GiftState.Issued), (found!.ActorId, found.Buyer, found.State));
        Assert.Single(await new TeacherMembershipRepository(read).GetGiftsInvolvingAsync(buyer, default));
        var probe = new TeacherMembershipsEmptinessProbe(read);
        Assert.Equal(ProbeAnswer.NonZero, await probe.ProbeAsync(buyer, default));
        Assert.Equal(ProbeAnswer.NonZero, await probe.ProbeAsync(teacher, default));
        Assert.Equal(ProbeAnswer.Zero, await probe.ProbeAsync(PlatformActorId.New(), default));
    }
}
