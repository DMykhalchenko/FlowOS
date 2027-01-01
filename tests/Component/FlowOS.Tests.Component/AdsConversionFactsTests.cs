// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Integrations.Application.AdsConversions;
using FlowOS.Modules.Integrations.Domain.AdsConversions;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Web.Integrations;
using FlowOS.Web.Payments;
using Microsoft.Extensions.Configuration;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #13976 — when a booking or a purchase counts, and for how much.
public sealed class AdsConversionFactsTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly TenantId Space = TenantId.New();
    private static readonly PlatformActorId Teacher = PlatformActorId.New();
    private static readonly AdsRecipient.Space ToSpace = new(Space);
    private static readonly AdsRecipient.Teacher ToTeacher = new(Teacher);

    private readonly IBookingRepository _bookings = Substitute.For<IBookingRepository>();
    private readonly IMembershipPurchaseRepository _purchases = Substitute.For<IMembershipPurchaseRepository>();
    private readonly IOrderRepository _orders = Substitute.For<IOrderRepository>();
    private readonly IPaymentRepository _payments = Substitute.For<IPaymentRepository>();
    private readonly ITeacherMembershipRepository _teacherMemberships = Substitute.For<ITeacherMembershipRepository>();
    private readonly ITenantRepository _tenants = Substitute.For<ITenantRepository>();
    private readonly IPractitionerProfileRepository _profiles = Substitute.For<IPractitionerProfileRepository>();
    private readonly PractitionerProfile _profile = PractitionerProfile.Create(Teacher, "Олена");

    public AdsConversionFactsTests()
    {
        _tenants.FindAsync(Space, Arg.Any<CancellationToken>()).Returns(Tenant.Create(Space, "Studio", "studio"));
        _profiles.FindByActorAsync(Teacher, Arg.Any<CancellationToken>()).Returns(_profile);
    }

    private Task<AdsConversionFact> ReadAsync(AdsRecipient recipient, AdsConversionKind kind, Guid subject, string? origin = "https://flowos.example/") =>
        new AdsConversionFacts(_bookings, _purchases, _orders, _payments, _teacherMemberships, _tenants, _profiles,
            new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Account:BaseUrl"] = origin }).Build()).ReadAsync(recipient, kind, subject, CancellationToken.None);

    private Booking Booked(bool confirmed = true)
    {
        var booking = Booking.Create(Space, new ClientId(Guid.NewGuid()), new SlotId(Guid.NewGuid()), tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, Now.AddDays(2), Now);
        if (confirmed)
            booking.Confirm(5, duplicateActiveBooking: false, Now.AddSeconds(1));
        _bookings.GetByIdsAsync(Arg.Is<IReadOnlyCollection<BookingId>>(ids => ids.Contains(booking.Id)), Arg.Any<CancellationToken>()).Returns([booking]);
        return booking;
    }

    // The address names the owner's page: no class id and no class title in it (rule 5).
    [Fact]
    public async Task AConfirmedBooking_Counts_WithTheOwnersPage_AndNoSum()
    {
        var booking = Booked();

        Assert.Equal(new AdsConversionFact.Happened(Now.AddSeconds(1), "https://flowos.example/s/studio", null), await ReadAsync(ToSpace, AdsConversionKind.Booking, booking.Id.Value));
        Assert.Equal(new AdsConversionFact.Happened(Now.AddSeconds(1), $"https://flowos.example/p/{_profile.Slug.Value}", null), await ReadAsync(ToTeacher, AdsConversionKind.Booking, booking.Id.Value));
    }

    [Fact]
    public async Task ABookingNotYetConfirmed_Waits_AndAnUnknownOneNeverCounts()
    {
        _bookings.GetByIdsAsync(Arg.Any<IReadOnlyCollection<BookingId>>(), Arg.Any<CancellationToken>()).Returns([]);
        Assert.IsType<AdsConversionFact.WillNotHappen>(await ReadAsync(ToSpace, AdsConversionKind.Booking, Guid.NewGuid()));

        Assert.IsType<AdsConversionFact.Waiting>(await ReadAsync(ToSpace, AdsConversionKind.Booking, Booked(confirmed: false).Id.Value));
    }

    [Fact]
    public async Task AHostWithoutAPublicAddress_SendsNothing() =>
        Assert.IsType<AdsConversionFact.Waiting>(await ReadAsync(ToSpace, AdsConversionKind.Booking, Booked().Id.Value, origin: ""));

    private MembershipPurchase Purchased(params (SettlementKind Kind, long Kopecks, bool Settled)[] rows)
    {
        var plan = MembershipPlan.Create(Space, "8", 8, false, 60, 560_000);
        var purchase = MembershipPurchase.Request(plan, new MembershipClientId(Guid.NewGuid()), Now);
        _purchases.FindAsync(purchase.Id, Space, Arg.Any<CancellationToken>()).Returns(purchase);
        var payer = PaymentClientId.ForCrmClient(Guid.NewGuid());
        var order = Order.Create(Space, ConnectionOwner.Studio(Space), payer, MembershipPurchaseOrderId.For(purchase.Id.Value), 560_000, "8", Now);
        _orders.FindBySubjectRefAsync(Space, MembershipPurchaseOrderId.For(purchase.Id.Value), Arg.Any<CancellationToken>()).Returns(order);
        _payments.GetByOrderAsync(order.Id, Space, Arg.Any<CancellationToken>()).Returns(rows.Select((row, i) =>
        {
            var payment = Payment.Create(Space, order.Id, payer, $"ref-{i}", row.Kopecks, "8", row.Kind);
            if (row.Settled)
                payment.Accept("cash", Now);
            return payment;
        }).ToList());
        return purchase;
    }

    [Fact]
    public async Task AMembershipPaidAtTheDesk_CountsWhenTheMoneyIsRecorded_ForWhatWasPaid()
    {
        var purchase = Purchased((SettlementKind.Charge, 560_000, false), (SettlementKind.Cash, 500_000, true));
        Assert.IsType<AdsConversionFact.Waiting>(await ReadAsync(ToSpace, AdsConversionKind.MembershipPurchase, purchase.Id.Value));

        purchase.Complete(MembershipId.New(), Now.AddHours(1));

        Assert.Equal(new AdsConversionFact.Happened(Now.AddHours(1), "https://flowos.example/s/studio", 500_000), await ReadAsync(ToSpace, AdsConversionKind.MembershipPurchase, purchase.Id.Value));
    }

    [Fact]
    public async Task AWaivedMembership_IsNoPurchase_AndNeitherIsACancelledOne()
    {
        var waived = Purchased((SettlementKind.Comp, 560_000, true));
        waived.Complete(MembershipId.New(), Now);
        Assert.IsType<AdsConversionFact.WillNotHappen>(await ReadAsync(ToSpace, AdsConversionKind.MembershipPurchase, waived.Id.Value));

        var cancelled = Purchased();
        cancelled.Cancel("client", Now);
        Assert.IsType<AdsConversionFact.WillNotHappen>(await ReadAsync(ToSpace, AdsConversionKind.MembershipPurchase, cancelled.Id.Value));
    }

    [Fact]
    public async Task ATeachersGift_CountsWhenTheTeacherConfirmsTheMoney()
    {
        var plan = TeacherMembershipPlan.Create(Teacher, "4", 4, false, 30, 80_000, Now, giftValidMonths: 6);
        var order = plan.OrderGift(PlatformActorId.New(), "Марія", null, Now);
        _teacherMemberships.FindGiftOrderOfTeacherAsync(order.Id, Teacher, Arg.Any<CancellationToken>()).Returns(order);
        Assert.IsType<AdsConversionFact.Waiting>(await ReadAsync(ToTeacher, AdsConversionKind.TeacherGiftOrder, order.Id.Value));

        order.ConfirmPayment(default, GiftCode.New(), Now.AddDays(1), TimeZoneInfo.Utc);

        Assert.Equal(new AdsConversionFact.Happened(Now.AddDays(1), $"https://flowos.example/p/{_profile.Slug.Value}", 80_000), await ReadAsync(ToTeacher, AdsConversionKind.TeacherGiftOrder, order.Id.Value));
    }
}
