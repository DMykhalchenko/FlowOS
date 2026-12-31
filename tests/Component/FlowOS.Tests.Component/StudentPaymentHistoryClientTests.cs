// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Practitioner.Application.Hiding;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Web.Booking;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Payments;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #11061 layer 1 — the composition of «Мої оплати»: a person's payments through their clients in every space, who was paid named for the row, the classes drawn from a membership, and the page of
// whole months. The Payments query itself is proved on a real database (PersonPaymentsReadTests); here the substituted repositories stand behind the real handlers.
public sealed class StudentPaymentHistoryClientTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 20, 12, 0, 0, TimeSpan.Zero);
    private static readonly PlatformActorId Person = PlatformActorId.New();
    private static readonly TenantId SpaceA = TenantId.New();
    private static readonly TenantId SpaceB = TenantId.New();

    private readonly IClientRepository _clients = Substitute.For<IClientRepository>();
    private readonly IPaymentRepository _payments = Substitute.For<IPaymentRepository>();
    private readonly ITenantRepository _tenants = Substitute.For<ITenantRepository>();
    private readonly IPractitionerProfileRepository _practitioners = Substitute.For<IPractitionerProfileRepository>();
    private readonly IStudentBookingClient _bookings = Substitute.For<IStudentBookingClient>();
    private readonly IBookingPaymentMarkClient _marks = Substitute.For<IBookingPaymentMarkClient>();
    private readonly FakeTimeProvider _clock = new(Now);
    private readonly IMembershipPurchaseRepository _purchases = Substitute.For<IMembershipPurchaseRepository>();
    private readonly IMembershipGiftRepository _gifts = Substitute.For<IMembershipGiftRepository>();
    private readonly IMembershipRepository _memberships = Substitute.For<IMembershipRepository>();
    private IReleaseFlagGate _flags = new OnlyReleaseFlagGate();

    private IStudentPaymentHistoryClient Sut()
    {
        var services = new ServiceCollection();
        services.AddSingleton<TimeProvider>(_clock);
        services.AddSingleton(new StudioTime(new ConfigurationBuilder().Build(), _clock));
        services.AddSingleton(_flags);
        services.AddSingleton(_clients);
        services.AddSingleton(_payments);
        services.AddSingleton(_tenants);
        services.AddSingleton(_bookings);
        services.AddSingleton(_marks);
        services.AddSingleton(_practitioners);
        services.AddSingleton<IPractitionerHiddenActors, AllVisiblePractitionerHiddenActors>();
        services.AddScoped<GetPersonPaymentsQueryHandler>();
        services.AddSingleton(_purchases);
        services.AddSingleton(_gifts);
        services.AddScoped<GetBuyerGiftsQueryHandler>();
        services.AddSingleton(_memberships);
        services.AddScoped<GetPurchasedMembershipsQueryHandler>();
        services.AddScoped<GetPractitionersByActorIdsHandler>();
        var provider = services.BuildServiceProvider();
        return new StudentPaymentHistoryClient(provider.GetRequiredService<IServiceScopeFactory>());
    }

    private void Names()
    {
        _tenants.FindAsync(SpaceA, Arg.Any<CancellationToken>()).Returns(Tenant.Create(SpaceA, "Простір Дихання", "prostir"));
        _tenants.FindAsync(SpaceB, Arg.Any<CancellationToken>()).Returns(Tenant.Create(SpaceB, "Студія Лис", "lys"));
    }

    private static Payment Paid(TenantId space, PaymentClientId client, string description, DateTimeOffset at)
    {
        var p = Payment.Create(space, OrderId.New(), client, $"ref-{Guid.NewGuid():N}", 35_000, description, provider: PaymentProvider.Monobank);
        p.MarkCompleted("callback", at);
        return p;
    }

    private void Settlements(params PersonSettlement[] rows) =>
        _payments.GetByPersonAsync(Person.Value, Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns(rows.ToList());

    private static EnrichedBookingDto Booking(DateTimeOffset start, string status = "Confirmed", Guid? membership = null, string title = "Вечірня віньяса") =>
        new(Guid.NewGuid(), SpaceA.Value, "Простір Дихання", Guid.NewGuid(), title, start, start.AddHours(1), status, start.AddDays(-3), null, null, MembershipId: membership);

    [Fact]
    public async Task EachSpacesPayments_AreAskedForThroughTheClientRecordOfThePersonInThatSpace()
    {
        var inA = Client.CreateLinked(SpaceA, Person, "a@example.com", "Олена");
        var inB = Client.CreateLinked(SpaceB, Person, "a@example.com", "Олена");
        _clients.GetByLinkedActorAcrossTenantsAsync(Person, Arg.Any<CancellationToken>()).Returns([inA, inB]);
        Settlements();
        _bookings.GetBookingHistoryAsync(Person, Arg.Any<CancellationToken>()).Returns([]);

        await Sut().GetAsync(Person, null, CancellationToken.None);

        await _payments.Received(1).GetByPersonAsync(
            Person.Value,
            Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.Count == 2 && ids.Contains(inA.Id.Value) && ids.Contains(inB.Id.Value)),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task WhoWasPaid_IsTheSpaceForAStudiosPayment_AndTheTeacherForATeachers()
    {
        Names();
        var teacher = PlatformActorId.New();
        _clients.GetByLinkedActorAcrossTenantsAsync(Person, Arg.Any<CancellationToken>()).Returns([]);
        _practitioners.GetByActorIdsAsync(Arg.Any<IReadOnlyList<PlatformActorId>>(), Arg.Any<CancellationToken>())
            .Returns([PractitionerProfile.Create(teacher, "Марія Бондар")]);
        _bookings.GetBookingHistoryAsync(Person, Arg.Any<CancellationToken>()).Returns([]);
        var client = PaymentClientId.ForPlatformActor(Person);
        var toStudio = Paid(SpaceA, client, "Вечірня віньяса", Now.AddDays(-1));
        var toTeacher = Paid(SpaceA, client, "Yin", Now.AddDays(-2));
        Settlements(
            new PersonSettlement(toStudio, ConnectionOwnerKind.Studio, SpaceA.Value),
            new PersonSettlement(toTeacher, ConnectionOwnerKind.Practitioner, teacher.Value));

        var rows = (await Sut().GetAsync(Person, null, CancellationToken.None)).Months.SelectMany(m => m.Rows).ToList();

        var studioRow = rows.Single(r => r.Id == toStudio.Id.Value);
        Assert.Equal(("Простір Дихання", false), (studioRow.PayeeName, studioRow.PayeeIsTeacher));
        var teacherRow = rows.Single(r => r.Id == toTeacher.Id.Value);
        Assert.Equal(("Марія Бондар", true, teacher.Value), (teacherRow.PayeeName, teacherRow.PayeeIsTeacher, teacherRow.PayeeActorId));
    }

    // D52-X39c — a payment of a gift purchase is named as the gift; the link to «Подарунок готовий» stands only on the paid payment of an unactivated gift.
    [Fact]
    public async Task AGiftPayment_CarriesWhatWasGiven_AndOpensTheGiftOnlyWhileItIsPaidAndUnactivated()
    {
        Names();
        _clients.GetByLinkedActorAcrossTenantsAsync(Person, Arg.Any<CancellationToken>()).Returns([]);
        _bookings.GetBookingHistoryAsync(Person, Arg.Any<CancellationToken>()).Returns([]);
        var plan = MembershipPlan.Create(SpaceA, "8 занять", 8, false, 60, 160_000, giftValidMonths: 6);
        var purchase = MembershipPurchase.RequestGift(plan, MembershipClientId.New(), Person, "Марія", null, Now.AddDays(-1));
        var gift = purchase.IssueGift(GiftCode.New(), Now.AddDays(-1), TimeZoneInfo.Utc, Now.AddDays(-1));
        _purchases.GetGiftsOfBuyerAsync(Person, Arg.Any<IReadOnlyCollection<MembershipPurchaseId>>(), Arg.Any<CancellationToken>()).Returns([purchase]);
        _gifts.GetByPurchasesAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns([gift]);
        var client = PaymentClientId.ForPlatformActor(Person);
        var forGift = Payment.Create(SpaceA, OrderId.New(), client, MembershipPurchaseOrderId.For(purchase.Id.Value), 160_000, "Передплата", provider: PaymentProvider.Monobank);
        forGift.MarkCompleted("callback", Now.AddDays(-1));
        var other = Paid(SpaceA, client, "Вечірня віньяса", Now.AddDays(-2));
        Settlements(new PersonSettlement(forGift, ConnectionOwnerKind.Studio, SpaceA.Value), new PersonSettlement(other, ConnectionOwnerKind.Studio, SpaceA.Value));

        var rows = (await Sut().GetAsync(Person, null, CancellationToken.None)).Months.SelectMany(m => m.Rows).ToList();

        var row = rows.Single(r => r.Id == forGift.Id.Value);
        Assert.Equal(("Марія", 8, $"/s/prostir/buy/{plan.Id.Value}?purchase={purchase.Id.Value}"), (row.Gift!.RecipientName, row.Gift.VisitCount, row.Gift.OpenHref));
        Assert.Null(rows.Single(r => r.Id == other.Id.Value).Gift);

        gift.Activate(PlatformActorId.New(), MembershipId.New(), Now);
        var after = (await Sut().GetAsync(Person, null, CancellationToken.None)).Months.SelectMany(m => m.Rows).Single(r => r.Id == forGift.Id.Value);
        Assert.Null(after.Gift!.OpenHref);
    }

    // #13380 — a paid purchase of the person's own says what it bought; one that gave another client the membership answers nothing.
    [Fact]
    public async Task APurchasePayment_CarriesTheMembershipBought_OnlyForThePersonsOwnClient()
    {
        Names();
        var own = Client.CreateLinked(SpaceA, Person, "a@example.com", "Олена");
        _clients.GetByLinkedActorAcrossTenantsAsync(Person, Arg.Any<CancellationToken>()).Returns([own]);
        _bookings.GetBookingHistoryAsync(Person, Arg.Any<CancellationToken>()).Returns([]);
        var plan = MembershipPlan.Create(SpaceA, "8 занять", 8, false, 60, 160_000);
        var (mine, membership) = Bought(plan, new MembershipClientId(own.Id.Value));
        var (theirs, _) = Bought(plan, MembershipClientId.New());
        _purchases.GetByIdsAsync(SpaceA, Arg.Any<IReadOnlyCollection<MembershipPurchaseId>>(), Arg.Any<CancellationToken>()).Returns([mine, theirs]);
        _memberships.GetByClientsAsync(SpaceA, Arg.Is<IReadOnlyCollection<MembershipClientId>>(ids => ids.Count == 1 && ids.Contains(new MembershipClientId(own.Id.Value))), Arg.Any<CancellationToken>()).Returns([membership]);
        var client = PaymentClientId.ForPlatformActor(Person);
        var forMine = PurchasePayment(client, mine);
        var forTheirs = PurchasePayment(client, theirs);
        Settlements(new PersonSettlement(forMine, ConnectionOwnerKind.Studio, SpaceA.Value), new PersonSettlement(forTheirs, ConnectionOwnerKind.Studio, SpaceA.Value));

        var rows = (await Sut().GetAsync(Person, null, CancellationToken.None)).Months.SelectMany(m => m.Rows).ToList();

        Assert.Equal(new StudentPaymentPurchase("8 занять", 8, false, membership.ValidUntilDate), rows.Single(r => r.Id == forMine.Id.Value).Purchase);
        Assert.Null(rows.Single(r => r.Id == forTheirs.Id.Value).Purchase);
    }

    private static (MembershipPurchase, Membership) Bought(MembershipPlan plan, MembershipClientId clientId)
    {
        var purchase = MembershipPurchase.Request(plan, clientId, Now.AddDays(-1));
        var membership = purchase.CreateMembership(clientId, DateOnly.FromDateTime(Now.UtcDateTime), Now);
        purchase.Complete(membership.Id, Now);
        return (purchase, membership);
    }

    private static Payment PurchasePayment(PaymentClientId client, MembershipPurchase purchase)
    {
        var payment = Payment.Create(SpaceA, OrderId.New(), client, MembershipPurchaseOrderId.For(purchase.Id.Value), 160_000, "Абонемент", provider: PaymentProvider.Monobank);
        payment.MarkCompleted("callback", Now.AddDays(-1));
        return payment;
    }

    [Fact]
    public async Task AClassDrawnFromAMembership_IsARowOfNoMoney_OnlyOnceTheClassIsOver()
    {
        Names();
        _clients.GetByLinkedActorAcrossTenantsAsync(Person, Arg.Any<CancellationToken>()).Returns([]);
        Settlements();
        var membership = Guid.NewGuid();
        var over = Booking(Now.AddDays(-2), membership: membership);
        var tomorrow = Booking(Now.AddDays(1), membership: membership);
        var cancelled = Booking(Now.AddDays(-3), status: "Cancelled", membership: membership);
        var paidByCard = Booking(Now.AddDays(-4));
        _bookings.GetBookingHistoryAsync(Person, Arg.Any<CancellationToken>()).Returns([over, tomorrow, cancelled, paidByCard]);

        var rows = (await Sut().GetAsync(Person, null, CancellationToken.None)).Months.SelectMany(m => m.Rows).ToList();

        var use = Assert.Single(rows);
        Assert.Equal((StudentPaymentRowKind.MembershipUse, over.BookingId, 0L, membership), (use.Kind, use.Id, use.AmountKopecks, use.MembershipId));
        Assert.Null(use.Status);
    }

    [Fact]
    public async Task TheHistory_IsPagedByWholeMonths_NewestFirst_WithACursorForTheOlderOnes()
    {
        Names();
        _clients.GetByLinkedActorAcrossTenantsAsync(Person, Arg.Any<CancellationToken>()).Returns([]);
        _bookings.GetBookingHistoryAsync(Person, Arg.Any<CancellationToken>()).Returns([]);
        var client = PaymentClientId.ForPlatformActor(Person);
        Settlements(
            S(Paid(SpaceA, client, "nov-1", new(2026, 11, 4, 15, 0, 0, TimeSpan.Zero))),
            S(Paid(SpaceA, client, "nov-2", new(2026, 11, 18, 15, 0, 0, TimeSpan.Zero))),
            S(Paid(SpaceA, client, "oct", new(2026, 10, 28, 15, 0, 0, TimeSpan.Zero))),
            S(Paid(SpaceA, client, "sep", new(2026, 9, 3, 15, 0, 0, TimeSpan.Zero))),
            S(Paid(SpaceA, client, "aug", new(2026, 8, 3, 15, 0, 0, TimeSpan.Zero))));

        var first = await Sut().GetAsync(Person, null, CancellationToken.None);

        Assert.Equal([new DateOnly(2026, 11, 1), new DateOnly(2026, 10, 1)], first.Months.Select(m => m.Month));
        Assert.Equal(["nov-2", "nov-1"], first.Months[0].Rows.Select(r => r.What));
        Assert.Equal(new DateOnly(2026, 10, 1), first.EarlierBefore);

        var second = await Sut().GetAsync(Person, first.EarlierBefore, CancellationToken.None);

        Assert.Equal([new DateOnly(2026, 9, 1), new DateOnly(2026, 8, 1)], second.Months.Select(m => m.Month));
        Assert.Null(second.EarlierBefore);
    }

    [Fact]
    public async Task ADaysEndInTheStudiosZone_BelongsToThatMonth_NotTheNextOneInUtc()
    {
        Names();
        _clients.GetByLinkedActorAcrossTenantsAsync(Person, Arg.Any<CancellationToken>()).Returns([]);
        _bookings.GetBookingHistoryAsync(Person, Arg.Any<CancellationToken>()).Returns([]);
        var client = PaymentClientId.ForPlatformActor(Person);
        // 23:30 UTC on 31 October is 01:30 on 1 November in Kyiv (UTC+2): the person reads it as November.
        Settlements(S(Paid(SpaceA, client, "late-night", new(2026, 10, 31, 23, 30, 0, TimeSpan.Zero))));

        var page = await Sut().GetAsync(Person, null, CancellationToken.None);

        Assert.Equal(new DateOnly(2026, 11, 1), Assert.Single(page.Months).Month);
    }

    [Fact]
    public async Task ADebt_IsAnUpcomingBookingAwaitingPayment_AndOpensThatClass()
    {
        Names();
        _clients.GetByLinkedActorAcrossTenantsAsync(Person, Arg.Any<CancellationToken>()).Returns([]);
        Settlements();
        _bookings.GetBookingHistoryAsync(Person, Arg.Any<CancellationToken>()).Returns([]);
        var owed = Booking(Now.AddDays(2), title: "Майстер-клас: стійки");
        var paid = Booking(Now.AddDays(3));
        var covered = Booking(Now.AddDays(4), membership: Guid.NewGuid());
        var nothingDue = Booking(Now.AddDays(5));
        _bookings.GetUpcomingBookingsAsync(Person, Arg.Any<CancellationToken>()).Returns([owed, paid, covered, nothingDue]);
        _marks.ReadManyAsync(Arg.Any<IReadOnlyList<(TenantId, Guid, bool)>>(), Arg.Any<CancellationToken>()).Returns(new BookingPaymentRead(
            new Dictionary<Guid, BookingPaymentMark>
            {
                [owed.BookingId] = BookingPaymentMark.AwaitingPayment,
                [paid.BookingId] = BookingPaymentMark.Paid,
                [nothingDue.BookingId] = BookingPaymentMark.AwaitingPayment,
            },
            new Dictionary<Guid, BookingPaymentDue>
            {
                [owed.BookingId] = new(35_000, null),
                [nothingDue.BookingId] = new(0, null),
            }));

        var page = await Sut().GetAsync(Person, null, CancellationToken.None);

        var debt = Assert.Single(page.Debts);
        Assert.Equal((owed.SlotId, owed.BookingId, "Майстер-клас: стійки", "Простір Дихання", 35_000L), (debt.SlotId, debt.BookingId, debt.Title, debt.SpaceName, debt.DueKopecks));
    }

    [Fact]
    public async Task TheDebts_ComeWithTheFirstPageOnly()
    {
        Names();
        _clients.GetByLinkedActorAcrossTenantsAsync(Person, Arg.Any<CancellationToken>()).Returns([]);
        Settlements();
        _bookings.GetBookingHistoryAsync(Person, Arg.Any<CancellationToken>()).Returns([]);
        var owed = Booking(Now.AddDays(2));
        _bookings.GetUpcomingBookingsAsync(Person, Arg.Any<CancellationToken>()).Returns([owed]);
        _marks.ReadManyAsync(Arg.Any<IReadOnlyList<(TenantId, Guid, bool)>>(), Arg.Any<CancellationToken>()).Returns(new BookingPaymentRead(
            new Dictionary<Guid, BookingPaymentMark> { [owed.BookingId] = BookingPaymentMark.AwaitingPayment },
            new Dictionary<Guid, BookingPaymentDue> { [owed.BookingId] = new(35_000, null) }));

        Assert.Single((await Sut().GetAsync(Person, null, CancellationToken.None)).Debts);
        Assert.Empty((await Sut().GetAsync(Person, new DateOnly(2026, 11, 1), CancellationToken.None)).Debts);
    }

    // #11064 — a receipt is of a card payment through monobank acquiring, refunded or not, with the release flag on, and of nothing else.
    [Theory]
    [InlineData(PaymentProvider.Monobank, false, true, true)]
    [InlineData(PaymentProvider.Monobank, true, true, true)]
    [InlineData(PaymentProvider.Monobank, false, false, false)]
    [InlineData(PaymentProvider.LiqPay, false, true, false)]
    [InlineData(PaymentProvider.MonobankTerminal, false, true, false)]
    public async Task AReceipt_IsOfAMonobankCardPayment(PaymentProvider provider, bool refunded, bool flagOn, bool given)
    {
        Names();
        if (flagOn)
            _flags = new OnlyReleaseFlagGate(ReleaseFlags.PaymentsProviderReceipt);
        var client = Client.CreateLinked(SpaceA, Person, "a@example.com", "Олена");
        _clients.GetByLinkedActorAcrossTenantsAsync(Person, Arg.Any<CancellationToken>()).Returns([client]);
        _bookings.GetBookingHistoryAsync(Person, Arg.Any<CancellationToken>()).Returns([]);
        var payment = Payment.Create(SpaceA, OrderId.New(), PaymentClientId.ForCrmClient(client.Id.Value), "ref", 35_000, "Йога", provider: provider);
        payment.MarkCompleted("callback", Now.AddDays(-1));
        if (refunded)
            payment.MarkRefunded("booking.cancelled", Now);
        Settlements(new PersonSettlement(payment, ConnectionOwnerKind.Studio, SpaceA.Value));

        var row = Assert.Single(Assert.Single((await Sut().GetAsync(Person, null, CancellationToken.None)).Months).Rows);

        Assert.Equal(given ? $"/payments/receipt/{SpaceA.Value}/{payment.Id.Value}" : null, row.ReceiptHref);
    }

    [Fact]
    public async Task APersonWithNothing_GetsAnEmptyPage()
    {
        _clients.GetByLinkedActorAcrossTenantsAsync(Person, Arg.Any<CancellationToken>()).Returns([]);
        Settlements();
        _bookings.GetBookingHistoryAsync(Person, Arg.Any<CancellationToken>()).Returns([]);

        var page = await Sut().GetAsync(Person, null, CancellationToken.None);

        Assert.Empty(page.Months);
        Assert.Null(page.EarlierBefore);
    }

    private static PersonSettlement S(Payment payment) => new(payment, ConnectionOwnerKind.Studio, SpaceA.Value);

    private sealed class FakeTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
