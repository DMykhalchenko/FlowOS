// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.Events;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Memberships.Domain;

// #12666 — a teacher's sale with no Order (owner 11.12, option c): the abonement exists only once the teacher accepts the money.
public sealed class TeacherMembershipSaleTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 11);

    private static TeacherMembershipPlan Plan(PlatformActorId teacher) =>
        TeacherMembershipPlan.Create(teacher, "Базовий", 4, false, 30, 80000, Now);

    [Fact]
    public void StartSale_AwaitsPayment_CopiesThePlansTermsAndPrice_AndIssuesNothing()
    {
        var teacher = PlatformActorId.New();
        var student = PlatformActorId.New();

        var sale = Plan(teacher).StartSale(student, Today, Now);

        Assert.Equal(TeacherMembershipSaleStatus.AwaitingPayment, sale.Status);
        Assert.Equal(teacher, sale.ActorId);
        Assert.Equal(student, sale.StudentId);
        Assert.Equal(("Базовий", 4, 30, 80000L), (sale.PlanName, sale.VisitCount, sale.ValidityDays, sale.PriceKopecks));
        Assert.Null(sale.MembershipId);
        Assert.Single(sale.DomainEvents.OfType<TeacherMembershipSaleStarted>());
    }

    [Fact]
    public void AcceptPayment_IssuesTheAbonementOnTheTermsOfTheSale_EvenAfterThePlanChanged()
    {
        var teacher = PlatformActorId.New();
        var student = PlatformActorId.New();
        var plan = Plan(teacher);
        var sale = plan.StartSale(student, Today, Now);
        plan.UpdateDetails("Стандарт", 8, false, 60, 140000, PlanScopes.Default, Now);

        var membership = sale.AcceptPayment(TeacherSalePaymentMethod.Cash, Now.AddHours(1));

        Assert.Equal(TeacherMembershipSaleStatus.Paid, sale.Status);
        Assert.Equal(TeacherSalePaymentMethod.Cash, sale.PaidWith);
        Assert.Equal(membership.Id, sale.MembershipId);
        Assert.Equal((teacher, student, "Базовий", 4), (membership.ActorId, membership.StudentId, membership.PlanName, membership.RemainingVisits));
        var paid = Assert.Single(sale.DomainEvents.OfType<TeacherMembershipSalePaid>());
        Assert.Equal(80000, paid.PriceKopecks);
    }

    [Fact]
    public void AcceptPayment_Twice_IsRefused_SoOneSaleGivesOneAbonement()
    {
        var sale = Plan(PlatformActorId.New()).StartSale(PlatformActorId.New(), Today, Now);
        sale.AcceptPayment(TeacherSalePaymentMethod.Terminal, Now);

        var ex = Assert.Throws<InvalidOperationException>(() => sale.AcceptPayment(TeacherSalePaymentMethod.Cash, Now));

        Assert.Equal("membership.sale_not_awaiting_payment", ex.Message);
    }

    [Fact]
    public void ACancelledSale_CannotBePaid()
    {
        var sale = Plan(PlatformActorId.New()).StartSale(PlatformActorId.New(), Today, Now);
        sale.Cancel(Now);

        Assert.Equal(TeacherMembershipSaleStatus.Cancelled, sale.Status);
        Assert.Throws<InvalidOperationException>(() => sale.AcceptPayment(TeacherSalePaymentMethod.Cash, Now));
    }

    [Fact]
    public void AWithdrawnPlan_IsNotSold_AndATeacherDoesNotSellToThemself()
    {
        var teacher = PlatformActorId.New();
        var plan = Plan(teacher);

        Assert.Equal("membership.sale_to_self", Assert.Throws<InvalidOperationException>(() => plan.StartSale(teacher, Today, Now)).Message);
        plan.Deactivate();
        Assert.Equal("membership.plan_not_offered", Assert.Throws<InvalidOperationException>(() => plan.StartSale(PlatformActorId.New(), Today, Now)).Message);
    }
}
