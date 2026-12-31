// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Memberships;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #13873 (board MyStudentAbonement) — what the sheet of a sold abonement reads: the visits it was sold with, the classes it was spent on in a space or in none, and the sale of this very abonement.
public sealed class TeacherSoldAbonementReadTests
{
    private static readonly DateTimeOffset Sold = new(2099, 1, 1, 9, 0, 0, TimeSpan.Zero);

    private readonly PlatformActorId _teacher = PlatformActorId.New();
    private readonly PlatformActorId _student = PlatformActorId.New();
    private readonly ITeacherMembershipRepository _memberships = Substitute.For<ITeacherMembershipRepository>();
    private readonly IActOccurrenceRepository _occurrences = Substitute.For<IActOccurrenceRepository>();
    private readonly ISlotOriginReader _origins = Substitute.For<ISlotOriginReader>();
    private readonly IScheduleSlotRepository _slots = Substitute.For<IScheduleSlotRepository>();

    private TeacherMembershipPlansClient Sut() => new(new ServiceCollection()
        .AddSingleton(_memberships).AddSingleton(_occurrences).AddSingleton(_origins).AddSingleton(_slots)
        .AddScoped<GetVisitSlotsQueryHandler>().AddScoped<GetSlotsByIdsQueryHandler>()
        .BuildServiceProvider().GetRequiredService<IServiceScopeFactory>());

    private (TeacherMembershipSale Sale, TeacherMembership Membership) SoldOne()
    {
        var plan = TeacherMembershipPlan.Create(_teacher, "Пакет 4", 4, false, 30, 80000, Sold);
        var sale = plan.StartSale(_student, new DateOnly(2099, 1, 1), Sold);
        var membership = sale.AcceptPayment(TeacherSalePaymentMethod.Cash, Sold.AddHours(1));
        _memberships.FindAsync(membership.Id, _teacher, Arg.Any<CancellationToken>()).Returns(membership);
        _memberships.GetSalesInvolvingAsync(_teacher, Arg.Any<CancellationToken>()).Returns([plan.StartSale(_student, new DateOnly(2099, 1, 1), Sold.AddDays(-3)), sale]);
        return (sale, membership);
    }

    private ScheduleSlot Slot(TenantId? tenant, string title, int day) =>
        ScheduleSlot.CreateHistoricalFixture(tenant, title, new TimeRange(Sold.AddDays(day), Sold.AddDays(day).AddHours(1)), 10, "yoga", null, ownedBy: SlotOwner.Practitioner(_teacher), location: "Studio");

    [Fact]
    public async Task ReadsTheClassesInASpaceAndInNone_AndTheSaleOfThisAbonement()
    {
        var (sale, membership) = SoldOne();
        var hall = TenantId.New();
        var inHall = Slot(hall, "In a hall", 2);
        var ownPlace = Slot(null, "At her own place", 5);
        var (first, second) = (Guid.NewGuid(), Guid.NewGuid());
        Assert.True(membership.TryRedeemVisit(first, _teacher, new DateOnly(2099, 1, 3), Sold.AddDays(2)));
        Assert.True(membership.TryRedeemVisit(second, _teacher, new DateOnly(2099, 1, 6), Sold.AddDays(5)));
        _occurrences.FindSlotsOfPartsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<Guid, Guid> { [first] = inHall.Id.Value, [second] = ownPlace.Id.Value });
        _origins.GetOriginsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns(new Dictionary<Guid, SlotOrigin>
        {
            [inHall.Id.Value] = new(SlotOwnerKind.Practitioner, hall.Value, ClassFormat.InPerson),
            [ownPlace.Id.Value] = new(SlotOwnerKind.Practitioner, null, ClassFormat.InPerson),
        });
        _slots.GetByIdsAsync(hall, Arg.Any<IReadOnlyCollection<ScheduleSlotId>>(), Arg.Any<CancellationToken>()).Returns([inHall]);
        _slots.FindByIdAsync(ownPlace.Id, Arg.Any<CancellationToken>()).Returns(ownPlace);

        var detail = await Sut().GetSoldDetailAsync(_teacher, _student, membership.Id.Value, CancellationToken.None);

        Assert.Equal(4, detail!.TotalVisits);
        Assert.Equal(["At her own place", "In a hall"], detail.Visits.Select(v => v.Title));
        Assert.Equal(new MembershipPurchaseView(sale.SoldAt, 80000), detail.Sale);
    }

    [Fact]
    public async Task AnAbonementOfAnotherStudent_IsNotRead()
    {
        var (_, membership) = SoldOne();

        Assert.Null(await Sut().GetSoldDetailAsync(_teacher, PlatformActorId.New(), membership.Id.Value, CancellationToken.None));
        Assert.NotNull(await Sut().GetSoldDetailAsync(_teacher, _student, membership.Id.Value, CancellationToken.None));
    }
}
