// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Application.Queries;
using Microsoft.Extensions.Logging.Abstractions;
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

    // #12603 — the teacher confirms: the closed order and its gift are stored together; the sweep lapses only what is still waiting past its seven days.
    [Fact]
    public async Task GiftOrder_ConfirmStoresTheGift_AndTheSweepLapsesOnlyWhatIsDue()
    {
        var name = Guid.NewGuid().ToString();
        var teacher = PlatformActorId.New();
        var plan = TeacherMembershipPlan.Create(teacher, "Пакет", 4, false, 30, 80000, Now);
        plan.SetGiftOffer(6, Now);
        var confirmed = plan.OrderGift(PlatformActorId.New(), "Марія", null, Now);
        var waiting = plan.OrderGift(PlatformActorId.New(), "Ірина", null, Now);
        var fresh = plan.OrderGift(PlatformActorId.New(), "Анна", null, Now.AddDays(3));
        await using (var db = NewContext(name))
        {
            db.AddRange(plan, confirmed, waiting, fresh);
            await db.SaveChangesAsync();
        }

        await using (var db = NewContext(name))
        {
            await new ConfirmTeacherGiftOrderHandler(new TeacherMembershipRepository(db), new At(Now.AddDays(1)))
                .HandleAsync(new ConfirmTeacherGiftOrderCommand(teacher, confirmed.Id, TeacherSalePaymentMethod.Transfer, TimeZoneInfo.Utc), default);
        }

        await using (var db = NewContext(name))
        {
            var lapsed = await new LapseTeacherGiftOrdersHandler(new TeacherMembershipRepository(db))
                .HandleAsync(new LapseTeacherGiftOrdersCommand(Now.AddDays(TeacherGiftOrder.ConfirmationDays)), default);
            Assert.Equal(1, lapsed);
        }

        await using var read = NewContext(name);
        var repository = new TeacherMembershipRepository(read);
        var stored = await repository.FindGiftOrderOfTeacherAsync(confirmed.Id, teacher, default);
        var gift = Assert.Single(await repository.GetGiftsInvolvingAsync(teacher, default));
        Assert.Equal((TeacherGiftOrderStatus.Confirmed, (TeacherMembershipGiftId?)gift.Id), (stored!.Status, stored.GiftId));
        Assert.Equal(TeacherGiftOrderStatus.Lapsed, (await repository.FindGiftOrderOfTeacherAsync(waiting.Id, teacher, default))!.Status);
        Assert.Equal(TeacherGiftOrderStatus.AwaitingPayment, (await repository.FindGiftOrderOfTeacherAsync(fresh.Id, teacher, default))!.Status);
        Assert.Null(await repository.FindGiftOrderOfTeacherAsync(confirmed.Id, PlatformActorId.New(), default));
    }

    // #12603 — the sweep stores Expired only for gifts past their date; the teacher lists them as owed and records the return.
    [Fact]
    public async Task GiftPastItsDate_IsExpiredListedAsOwedAndReturned()
    {
        var name = Guid.NewGuid().ToString();
        var teacher = PlatformActorId.New();
        var plan = TeacherMembershipPlan.Create(teacher, "Пакет", 4, false, 30, 80000, Now);
        plan.SetGiftOffer(1, Now);
        var early = plan.OrderGift(PlatformActorId.New(), "Марія", null, Now);
        var late = plan.OrderGift(PlatformActorId.New(), "Андрій", null, Now);
        await using var db = NewContext(name);
        db.Add(early);
        db.Add(late);
        var gone = early.ConfirmPayment(TeacherSalePaymentMethod.Cash, GiftCode.New(), Now, TimeZoneInfo.Utc);
        var live = late.ConfirmPayment(TeacherSalePaymentMethod.Cash, GiftCode.New(), Now.AddDays(6), TimeZoneInfo.Utc);
        db.AddRange(gone, live);
        await db.SaveChangesAsync();
        var repository = new TeacherMembershipRepository(db);
        var after = gone.ValidUntil.AddSeconds(1);

        var expired = await new ExpireTeacherGiftsHandler(repository, NullLogger<ExpireTeacherGiftsHandler>.Instance)
            .HandleAsync(new ExpireTeacherGiftsCommand(after), default);
        var listed = await new GetTeacherOpenGiftsHandler(repository, new At(after)).HandleAsync(new GetTeacherOpenGiftsQuery(teacher), default);

        Assert.Equal(1, expired);
        Assert.Equal(("Марія", true, 80000L), (listed[0].RecipientName, listed[0].ReturnDue, listed[0].PriceKopecks));
        Assert.Equal(("Андрій", false), (listed[1].RecipientName, listed[1].ReturnDue));

        var refund = new RefundTeacherGiftHandler(repository, new At(after));
        await Assert.ThrowsAsync<InvalidOperationException>(() => refund.HandleAsync(new RefundTeacherGiftCommand(PlatformActorId.New(), gone.Id, TeacherSalePaymentMethod.Cash), default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => refund.HandleAsync(new RefundTeacherGiftCommand(teacher, live.Id, TeacherSalePaymentMethod.Cash), default));
        await refund.HandleAsync(new RefundTeacherGiftCommand(teacher, gone.Id, TeacherSalePaymentMethod.Transfer), default);

        Assert.Equal((GiftState.Refunded, (TeacherSalePaymentMethod?)TeacherSalePaymentMethod.Transfer), (gone.State, gone.RefundedWith));
        Assert.Equal("Андрій", Assert.Single(await new GetTeacherOpenGiftsHandler(repository, new At(after)).HandleAsync(new GetTeacherOpenGiftsQuery(teacher), default)).RecipientName);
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

    private sealed class At(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
