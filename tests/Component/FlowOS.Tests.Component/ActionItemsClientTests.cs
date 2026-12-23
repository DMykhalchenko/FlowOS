using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.Rentals;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Notifications.ActionItems;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;
using BookingId = FlowOS.Modules.Booking.Domain.ValueObjects.BookingId;

namespace FlowOS.Tests.Component;

// #7311 slice 2b — the client that reads «Потребує дії». Run on the real query handler over a list-backed repository (the InMemory provider cannot sort the struct id the production
// query orders by): what is worth
// checking is what the CLIENT adds — the spaces come from the account, the class names come from ONE batched read per module, and a
// subject that names no class leaves the row without one.
public sealed class ActionItemsClientTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 19, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid Actor = Guid.NewGuid();

    private sealed class CountingTitles(IReadOnlyDictionary<ScheduleSlotId, string> titles) : IScheduleSlotTitleLookup
    {
        public List<IReadOnlyCollection<ScheduleSlotId>> Calls { get; } = [];

        public Task<IReadOnlyDictionary<ScheduleSlotId, string>> GetTitlesAsync(IReadOnlyCollection<ScheduleSlotId> ids, CancellationToken cancellationToken)
        {
            Calls.Add(ids);
            return Task.FromResult<IReadOnlyDictionary<ScheduleSlotId, string>>(
                ids.Where(titles.ContainsKey).ToDictionary(id => id, id => titles[id]));
        }
    }

    private sealed class CountingOccurrences(IReadOnlyDictionary<ActOccurrenceId, Guid> slots) : IActOccurrenceSlotLookup
    {
        public int Calls { get; private set; }

        public Task<IReadOnlyDictionary<ActOccurrenceId, Guid>> GetSlotIdsAsync(IReadOnlyCollection<ActOccurrenceId> ids, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult<IReadOnlyDictionary<ActOccurrenceId, Guid>>(ids.Where(slots.ContainsKey).ToDictionary(id => id, id => slots[id]));
        }
    }

    // The handler's contract with the store: the open items of these recipients visible at `now`. The ordering is the store's job and
    // is not what this suite checks.
    private sealed class ListItems(IReadOnlyList<ActionItem> items) : IActionItemRepository
    {
        public Task<IReadOnlyList<ActionItem>> GetOpenVisibleAsync(IReadOnlyCollection<string> recipientRefs, DateTimeOffset now, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ActionItem>>(
                [.. items.Where(i => i.Status == ActionItemStatus.Open && recipientRefs.Contains(i.RecipientRef) && i.VisibleFromUtc <= now)]);

        public Task<bool> TryAddAsync(ActionItem item, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<ActionItem?> FindAsync(TenantId? tenantId, string recipientRef, ActionItemType type, ActionItemSubjectKind subjectKind, Guid subjectId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<ActionItem>> GetClosedAsync(IReadOnlyCollection<string> recipientRefs, int take, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<ActionItem>> GetOpenBySubjectAsync(ActionItemType type, ActionItemSubjectKind subjectKind, Guid subjectId, string? recipientRef, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<ActionItem>> GetForSpacesAsync(IReadOnlyCollection<ActionItemType> types, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<ActionItem>> GetOpenWithDeadlineBetweenAsync(IReadOnlyCollection<ActionItemType> types, DateTimeOffset from, DateTimeOffset to, int take, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<ActionItem>> GetDueForExpiryAsync(DateTimeOffset now, int take, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<Guid>> GetOpenSubjectIdsAsync(ActionItemType type, ActionItemSubjectKind subjectKind, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<ActionItem>> GetByRecipientAcrossTenantsAsync(string recipientRef, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task RemoveAsync(ActionItem item, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class Bookings(IReadOnlyDictionary<BookingId, Guid> slots) : IBookingSlotLookup
    {
        public List<IReadOnlyCollection<BookingId>> Calls { get; } = [];

        public Task<IReadOnlyDictionary<BookingId, Guid>> GetSlotIdsAsync(IReadOnlyCollection<BookingId> ids, CancellationToken cancellationToken)
        {
            Calls.Add(ids);
            return Task.FromResult<IReadOnlyDictionary<BookingId, Guid>>(ids.Where(slots.ContainsKey).ToDictionary(id => id, id => slots[id]));
        }
    }

    private sealed class PaymentSubjects(IReadOnlyDictionary<PaymentId, string> subjects) : IPaymentOrderSubjectLookup
    {
        public Task<IReadOnlyDictionary<PaymentId, string>> GetCurrentSubjectRefsAsync(IReadOnlyCollection<PaymentId> ids, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<PaymentId, string>>(ids.Where(subjects.ContainsKey).ToDictionary(id => id, id => subjects[id]));
    }

    private sealed class RequestHalls(IReadOnlyDictionary<HallRentalRequestId, Guid> halls, IReadOnlyDictionary<HallRentalRequestId, PlatformActorId>? requesters = null) : IHallRentalRequestHallLookup
    {
        public Task<IReadOnlyDictionary<HallRentalRequestId, PlatformActorId>> GetRequesterIdsAsync(IReadOnlyCollection<HallRentalRequestId> ids, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<HallRentalRequestId, PlatformActorId>>(
                ids.Where(id => requesters?.ContainsKey(id) == true).ToDictionary(id => id, id => requesters![id]));

        public Task<IReadOnlyDictionary<HallRentalRequestId, Guid>> GetHallIdsAsync(IReadOnlyCollection<HallRentalRequestId> ids, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<HallRentalRequestId, Guid>>(ids.Where(halls.ContainsKey).ToDictionary(id => id, id => halls[id]));
    }

    private static FlowOS.Web.Practitioner.IPractitionerClient PractitionersNamed(IReadOnlyDictionary<Guid, string> names)
    {
        var client = Substitute.For<FlowOS.Web.Practitioner.IPractitionerClient>();
        client.GetOwnProfileAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()).Returns(call =>
            names.TryGetValue(call.ArgAt<PlatformActorId>(0).Value, out var name)
                ? new FlowOS.Modules.Practitioner.Application.Queries.PractitionerProfileDto(Guid.NewGuid(), call.ArgAt<PlatformActorId>(0).Value, name, "slug", "Active", [], [], null, null, Now)
                : null);
        return client;
    }

    private sealed class Starts(IReadOnlyDictionary<ScheduleSlotId, DateTimeOffset> starts) : IScheduleSlotStartLookup
    {
        public Task<IReadOnlyDictionary<ScheduleSlotId, DateTimeOffset>> GetStartsAsync(IReadOnlyCollection<ScheduleSlotId> ids, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<ScheduleSlotId, DateTimeOffset>>(ids.Where(starts.ContainsKey).ToDictionary(id => id, id => starts[id]));
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static ActionItem ForActor(ActionItemType type, ActionItemSubjectKind kind, Guid subject, TenantId? tenant = null) =>
        ActionItem.Create(
            tenant, ActionItemRecipient.From(RecipientRef.ForActor(Actor)), type, kind, subject,
            visibleFromUtc: Now.AddHours(-1), now: Now.AddHours(-2), classStartsAtUtc: Now.AddHours(3));

    private static (ActionItemsClient Client, CountingTitles Titles, CountingOccurrences Occurrences) Arrange(
        IReadOnlyList<ActionItem> items, IReadOnlyList<TenantId> spaces,
        IReadOnlyDictionary<ScheduleSlotId, string>? titles = null, IReadOnlyDictionary<ActOccurrenceId, Guid>? occurrences = null,
        Bookings? bookings = null, IReadOnlyDictionary<PaymentId, string>? paymentSubjects = null,
        IReadOnlyDictionary<HallRentalRequestId, Guid>? requestHalls = null,
        IReadOnlyDictionary<HallRentalRequestId, PlatformActorId>? requestRequesters = null, IReadOnlyDictionary<Guid, string>? practitionerNames = null,
        IReadOnlyDictionary<ScheduleSlotId, DateTimeOffset>? starts = null,
        FlowOS.Modules.Payments.Domain.Aggregates.Order? order = null, IReadOnlyList<FlowOS.Modules.Payments.Domain.Aggregates.Payment>? settlements = null,
        Action<FlowOS.Modules.Payments.Application.Queries.IPaymentRepository>? configurePayments = null, FlowOS.Web.Student.IStudentClient? students = null,
        FlowOS.Modules.Leasing.Domain.HallSeeks.HallSeekOffer? hallOffer = null, string? hallName = null,
        FlowOS.Modules.Relationships.Domain.Aggregates.TeacherSeekRequest? teacherSeek = null)
    {
        var seeks = Substitute.For<FlowOS.Modules.Relationships.Application.Queries.ITeacherSeekRepository>();
        if (teacherSeek is not null)
            seeks.FindRequestForAnswerAsync(teacherSeek.Id, Arg.Any<CancellationToken>()).Returns(Task.FromResult<FlowOS.Modules.Relationships.Domain.Aggregates.TeacherSeekRequest?>(teacherSeek));
        var taxonomy = Substitute.For<FlowOS.BuildingBlocks.Domain.Taxonomy.IDisciplineTaxonomyReader>();
        taxonomy.GetAll().Returns([new FlowOS.BuildingBlocks.Domain.Taxonomy.DisciplineTaxonomyEntry("Vinyasa", "Wood", "Віньяса")]);
        var orderRepository = Substitute.For<FlowOS.Modules.Payments.Application.Queries.IOrderRepository>();
        var paymentRepository = Substitute.For<FlowOS.Modules.Payments.Application.Queries.IPaymentRepository>();
        configurePayments?.Invoke(paymentRepository);
        if (order is not null)
        {
            orderRepository.FindAsync(order.Id, Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<FlowOS.Modules.Payments.Domain.Aggregates.Order?>(order));
            paymentRepository.GetByOrderAsync(order.Id, Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(settlements ?? []);
        }

        var clients = Substitute.For<IClientRepository>();
        clients.GetByLinkedActorAcrossTenantsAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<Client>>([]));

        var authority = Substitute.For<ISpaceAuthority>();
        authority.GetSpacesOfAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(spaces));
        authority.IsOwnerOrAdminAsync(Arg.Any<PlatformActorId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(spaces.Contains(call.ArgAt<TenantId>(1))));

        var titleLookup = new CountingTitles(titles ?? new Dictionary<ScheduleSlotId, string>());
        var occurrenceLookup = new CountingOccurrences(occurrences ?? new Dictionary<ActOccurrenceId, Guid>());

        var offers = Substitute.For<IHallSeekOfferRepository>();
        offers.ListByIdsAsync(Arg.Any<IReadOnlyCollection<FlowOS.Modules.Leasing.Domain.HallSeeks.HallSeekOfferId>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<FlowOS.Modules.Leasing.Domain.HallSeeks.HallSeekOffer>>(hallOffer is null ? [] : [hallOffer]));
        var hallNames = Substitute.For<IHallNameLookup>();
        hallNames.GetNamesAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyDictionary<Guid, string>>(hallOffer is null || hallName is null ? new Dictionary<Guid, string>() : new Dictionary<Guid, string> { [hallOffer.HallId] = hallName }));

        var provider = new ServiceCollection()
            .AddLogging()
            .AddLocalization(o => o.ResourcesPath = "Resources")
            .AddScoped<IActionItemRepository>(_ => new ListItems(items))
            .AddScoped<ActionItemAudience>()
            .AddScoped<GetOpenActionsQueryHandler>()
            .AddScoped(_ => Substitute.For<IPlatformNotificationPreferenceRepository>())
            .AddScoped(_ => clients)
            .AddScoped(_ => authority)
            .AddScoped<IScheduleSlotTitleLookup>(_ => titleLookup)
            .AddScoped<IScheduleSlotStartLookup>(_ => new Starts(starts ?? new Dictionary<ScheduleSlotId, DateTimeOffset>()))
            .AddScoped(_ => orderRepository)
            .AddScoped(_ => paymentRepository)
            .AddScoped<FlowOS.Modules.CRM.Application.Queries.GetClientQueryHandler>()
            .AddScoped<IActOccurrenceSlotLookup>(_ => occurrenceLookup)
            .AddScoped<IBookingSlotLookup>(_ => bookings ?? new Bookings(new Dictionary<BookingId, Guid>()))
            .AddScoped<IPaymentOrderSubjectLookup>(_ => new PaymentSubjects(paymentSubjects ?? new Dictionary<PaymentId, string>()))
            .AddScoped<IHallRentalRequestHallLookup>(_ => new RequestHalls(requestHalls ?? new Dictionary<HallRentalRequestId, Guid>(), requestRequesters))
            .AddScoped(_ => PractitionersNamed(practitionerNames ?? new Dictionary<Guid, string>()))
            .AddScoped(_ => students ?? Substitute.For<FlowOS.Web.Student.IStudentClient>())
            .AddScoped(_ => offers)
            .AddScoped(_ => hallNames)
            .AddScoped(_ => seeks)
            .AddScoped(_ => taxonomy)
            .AddScoped(_ => Substitute.For<FlowOS.Modules.Platform.Application.Tenants.ITenantRepository>())
            .BuildServiceProvider();

        return (new ActionItemsClient(provider.GetRequiredService<IServiceScopeFactory>(), new FixedTime(Now)), titleLookup, occurrenceLookup);
    }

    // #12375 — a space's request for a teacher names the discipline in Ukrainian, not by its taxonomy key.
    [Fact]
    public async Task ATeacherSeekRow_NamesTheDisciplineInUkrainian()
    {
        var request = FlowOS.Modules.Relationships.Domain.Aggregates.TeacherSeekRequest.Publish(
            new TenantId(Guid.NewGuid()), PlatformActorId.New(), "Vinyasa",
            new FlowOS.Modules.Relationships.Domain.ValueObjects.SeekWhen(FlowOS.Modules.Relationships.Domain.ValueObjects.SeekDays.Tuesday, FlowOS.Modules.Relationships.Domain.ValueObjects.PartsOfDay.Evening, null),
            FlowOS.Modules.Relationships.Domain.Aggregates.SessionInterestRequest.DefaultFormat, FlowOS.Modules.Relationships.Domain.ValueObjects.TeacherSeekArrangement.InSchedule, null, Now);
        var item = ForActor(ActionItemType.TeacherSeekRequest, ActionItemSubjectKind.TeacherSeekRequest, request.Id.Value);
        var (client, _, _) = Arrange([item], [], teacherSeek: request);

        var before = System.Globalization.CultureInfo.CurrentUICulture;
        System.Globalization.CultureInfo.CurrentUICulture = new System.Globalization.CultureInfo("uk");
        try
        {
            Assert.Equal("Віньяса", Assert.Single(await client.GetOpenAsync(Actor, CancellationToken.None)).Title);
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentUICulture = before;
        }
    }

    // Bug #9021 (D52-R16) — the row of an unpaid booking begins with the time of the CLASS, not the pay-by deadline: the item the client hands over carries the class's start.
    [Fact]
    public async Task AnUnpaidBooking_CarriesTheStartOfItsClass_NotOnlyTheDeadline()
    {
        var booking = Guid.NewGuid();
        var slot = Guid.NewGuid();
        var classStart = Now.AddHours(5);
        var item = ActionItem.Create(
            new TenantId(Guid.NewGuid()), ActionItemRecipient.From(RecipientRef.ForActor(Actor)), ActionItemType.PaymentAwaiting, ActionItemSubjectKind.Booking, booking,
            visibleFromUtc: Now.AddHours(-1), now: Now.AddHours(-2), deadlineUtc: Now.AddHours(4), classStartsAtUtc: null);
        var (client, _, _) = Arrange(
            [item], [], new Dictionary<ScheduleSlotId, string> { [new ScheduleSlotId(slot)] = "Хатха" },
            bookings: new Bookings(new Dictionary<BookingId, Guid> { [new BookingId(booking)] = slot }),
            starts: new Dictionary<ScheduleSlotId, DateTimeOffset> { [new ScheduleSlotId(slot)] = classStart });

        var row = Assert.Single(await client.GetOpenAsync(Actor, CancellationToken.None));

        Assert.Equal(classStart, row.Item.ClassStartsAtUtc);
        Assert.Equal(Now.AddHours(4), row.Item.DeadlineUtc);
        Assert.Equal("Хатха", row.Title);
    }

    private static (FlowOS.Modules.Payments.Domain.Aggregates.Order Order, List<FlowOS.Modules.Payments.Domain.Aggregates.Payment> Settlements) AnOverSettledOrder(TenantId tenant, string subjectRef, string description)
    {
        var order = FlowOS.Modules.Payments.Domain.Aggregates.Order.Create(
            tenant, ConnectionOwner.Studio(tenant), PaymentClientId.ForCrmClient(Guid.NewGuid()), subjectRef, 50000, description, Now);
        var settlements = new List<FlowOS.Modules.Payments.Domain.Aggregates.Payment>();
        for (var i = 0; i < 2; i++)
        {
            var payment = FlowOS.Modules.Payments.Domain.Aggregates.Payment.Create(
                tenant, order.Id, PaymentClientId.ForCrmClient(Guid.NewGuid()), Guid.NewGuid().ToString(), 50000, description, SettlementKind.Cash);
            payment.Accept("cash", Now);
            settlements.Add(payment);
        }

        return (order, settlements);
    }

    // #10937 H6 (board ActualHostOverpaid) — the row of an over-settled order names the CLASS of the booking the order was for, its start, and how much the order holds above its price.
    [Fact]
    public async Task AnOverSettledOrder_CarriesItsClass_ItsStart_AndTheExcess()
    {
        var tenant = new TenantId(Guid.NewGuid());
        var booking = Guid.NewGuid();
        var slot = Guid.NewGuid();
        var (order, settlements) = AnOverSettledOrder(tenant, FlowOS.Web.Payments.BookingPaymentOrderId.For(booking), "Хатха");
        var item = ActionItem.Create(
            tenant, ActionItemRecipient.ForSpace(tenant), ActionItemType.OverSettled, ActionItemSubjectKind.Order, order.Id.Value,
            visibleFromUtc: Now.AddHours(-1), now: Now.AddHours(-2), deadlineUtc: null, classStartsAtUtc: null);
        var (client, _, _) = Arrange(
            [item], [tenant], new Dictionary<ScheduleSlotId, string> { [new ScheduleSlotId(slot)] = "Вечірня віньяса" },
            bookings: new Bookings(new Dictionary<BookingId, Guid> { [new BookingId(booking)] = slot }),
            starts: new Dictionary<ScheduleSlotId, DateTimeOffset> { [new ScheduleSlotId(slot)] = Now.AddHours(5) },
            order: order, settlements: settlements);

        var row = Assert.Single(await client.GetOpenAsync(Actor, CancellationToken.None));

        Assert.Equal(slot, row.SlotId);
        Assert.Equal("Вечірня віньяса", row.Title);
        Assert.Equal(Now.AddHours(5), row.Item.ClassStartsAtUtc);
        Assert.Equal(50000, row.OverpaidKopecks);
        Assert.Equal(ActionItemSheetKind.OverSettled, ActionItemSheets.KindOf(row));
    }

    // An order of something that is not a class (a membership, a shop order) has no class to name: the row says what the order was for.
    [Fact]
    public async Task AnOverSettledOrder_OfNoClass_NamesWhatItWasFor()
    {
        var tenant = new TenantId(Guid.NewGuid());
        var (order, settlements) = AnOverSettledOrder(tenant, "membership:" + Guid.NewGuid(), "Абонемент");
        var item = ActionItem.Create(
            tenant, ActionItemRecipient.ForSpace(tenant), ActionItemType.OverSettled, ActionItemSubjectKind.Order, order.Id.Value,
            visibleFromUtc: Now.AddHours(-1), now: Now.AddHours(-2), deadlineUtc: null, classStartsAtUtc: null);
        var (client, _, _) = Arrange([item], [tenant], order: order, settlements: settlements);

        var row = Assert.Single(await client.GetOpenAsync(Actor, CancellationToken.None));

        Assert.Null(row.SlotId);
        Assert.Equal("Абонемент", row.Title);
        Assert.Equal(50000, row.OverpaidKopecks);
        Assert.True(row.IsControl);
    }

    // D52-X63b (#12320, board HallOfferSheet) — the teacher's row of a host's offer reads «<hall> · пропозиція» and the days and time of the series, and opens no sheet yet (layer 7).
    [Fact]
    public async Task AHallOffer_NamesTheHall_TheDaysAndTheTime()
    {
        var offer = FlowOS.Modules.Leasing.Domain.HallSeeks.HallSeekOffer.Offer(
            TenantId.New(), FlowOS.Modules.Leasing.Domain.HallSeeks.HallSeekRequestId.New(), new PlatformActorId(Actor), Guid.NewGuid(),
            FlowOS.Modules.Leasing.Domain.HallSeeks.HallSeekDays.Tuesday | FlowOS.Modules.Leasing.Domain.HallSeeks.HallSeekDays.Thursday, new TimeOnly(19, 0),
            FlowOS.Modules.Leasing.Domain.HallSeeks.HallSeekDuration.OneAndHalfHours, new DateOnly(2026, 11, 3), new DateOnly(2026, 11, 26), 45_000, Now.AddDays(-1));
        var item = ForActor(ActionItemType.HallSeekOffer, ActionItemSubjectKind.HallSeekOffer, offer.Id.Value);
        var (client, _, _) = Arrange([item], [], hallOffer: offer, hallName: "Світлий зал");

        var row = Assert.Single(await client.GetOpenAsync(Actor, CancellationToken.None));

        Assert.Equal("Світлий зал · offer", row.Title);
        Assert.Equal("Tue, Thu 19:00", row.WhenText);
        Assert.True(row.IsControl, "since layer 7 the row opens HallOfferSheet");
    }

    // #11704 — a practitioner's own row: a person who booked by the actor route is no studio's client, so the row names them from their profile. A space's row does not read profiles.
    [Theory]
    [InlineData(false, "Ірина Ш.")]
    [InlineData(true, null)]
    public async Task AnActorPayer_IsNamedFromTheirProfile_OnAPractitionersOwnRowOnly(bool spacesRow, string? expected)
    {
        var tenant = new TenantId(Guid.NewGuid());
        var payer = PlatformActorId.New();
        var order = FlowOS.Modules.Payments.Domain.Aggregates.Order.Create(
            tenant, ConnectionOwner.Practitioner(new PlatformActorId(Actor)), PaymentClientId.ForPlatformActor(payer), "membership:" + Guid.NewGuid(), 50000, "Абонемент", Now);
        var settlements = Enumerable.Range(0, 2).Select(_ =>
        {
            var payment = FlowOS.Modules.Payments.Domain.Aggregates.Payment.Create(
                tenant, order.Id, order.ClientId, Guid.NewGuid().ToString(), 50000, "Абонемент", SettlementKind.Cash);
            payment.Accept("cash", Now);
            return payment;
        }).ToList();
        var item = ActionItem.Create(
            tenant, spacesRow ? ActionItemRecipient.ForSpace(tenant) : ActionItemRecipient.From(RecipientRef.ForActor(Actor)), ActionItemType.OverSettled, ActionItemSubjectKind.Order, order.Id.Value,
            visibleFromUtc: Now.AddHours(-1), now: Now.AddHours(-2), deadlineUtc: null, classStartsAtUtc: null);
        var students = Substitute.For<FlowOS.Web.Student.IStudentClient>();
        students.GetOwnProfileAsync(payer, Arg.Any<CancellationToken>())
            .Returns(new FlowOS.Modules.Relationships.Application.Queries.StudentProfileDto(Guid.NewGuid(), payer.Value, "Ірина Шевчук", "Active", [], false, null, Now));
        var (client, _, _) = Arrange([item], [tenant], order: order, settlements: settlements, students: students);

        var row = Assert.Single(await client.GetOpenAsync(Actor, CancellationToken.None));

        Assert.Equal(expected, row.PayerName);
    }

    [Theory]
    [InlineData("Ірина", "Шевчук", "Ірина Ш.")]
    [InlineData("Ірина", "", "Ірина")]
    [InlineData(" Ірина ", " шевчук", "Ірина Ш.")]
    public void ShortName_IsTheNameAndTheInitialOfTheSurname(string first, string last, string expected) =>
        Assert.Equal(expected, ActionItemsClient.ShortName(first, last));

    [Fact]
    public void ShortName_WithoutAName_IsNull() => Assert.Null(ActionItemsClient.ShortName(" ", "Шевчук"));

    [Fact]
    public async Task ASlotItem_CarriesTheClassNameAndItsSlot()
    {
        var slot = Guid.NewGuid();
        var (client, _, _) = Arrange(
            [ForActor(ActionItemType.TakeSeat, ActionItemSubjectKind.Slot, slot)], [],
            titles: new Dictionary<ScheduleSlotId, string> { [new ScheduleSlotId(slot)] = "Ранкова хатха" });

        var row = Assert.Single(await client.GetOpenAsync(Actor, default));

        Assert.Equal("Ранкова хатха", row.Title);
        Assert.Equal(slot, row.SlotId);
    }

    [Fact]
    public async Task AnOccurrenceItem_TakesTheNameOfTheClassItBelongsTo()
    {
        var slot = Guid.NewGuid();
        var occurrence = Guid.NewGuid();
        var (client, _, _) = Arrange(
            [ForActor(ActionItemType.MarkAttendance, ActionItemSubjectKind.Occurrence, occurrence, new TenantId(Guid.NewGuid()))], [],
            titles: new Dictionary<ScheduleSlotId, string> { [new ScheduleSlotId(slot)] = "Вечірня віньяса" },
            occurrences: new Dictionary<ActOccurrenceId, Guid> { [new ActOccurrenceId(occurrence)] = slot });

        var row = Assert.Single(await client.GetOpenAsync(Actor, default));

        Assert.Equal("Вечірня віньяса", row.Title);
        Assert.Equal(slot, row.SlotId);
    }

    // The batching claim: N rows are ONE read per module, however many there are, and two items about one class ask for it once.
    [Fact]
    public async Task ManyItems_AreOneBatchPerModule_AndASharedClassIsAskedForOnce()
    {
        var shared = Guid.NewGuid();
        var other = Guid.NewGuid();
        var occurrenceA = Guid.NewGuid();
        var occurrenceB = Guid.NewGuid();
        var (client, titles, occurrences) = Arrange(
            [
                ForActor(ActionItemType.TakeSeat, ActionItemSubjectKind.Slot, shared),
                ForActor(ActionItemType.JoinOnline, ActionItemSubjectKind.Slot, other),
                ForActor(ActionItemType.MarkAttendance, ActionItemSubjectKind.Occurrence, occurrenceA, new TenantId(Guid.NewGuid())),
                ForActor(ActionItemType.MarkAttendance, ActionItemSubjectKind.Occurrence, occurrenceB, new TenantId(Guid.NewGuid())),
            ], [],
            titles: new Dictionary<ScheduleSlotId, string> { [new ScheduleSlotId(shared)] = "А", [new ScheduleSlotId(other)] = "Б" },
            occurrences: new Dictionary<ActOccurrenceId, Guid> { [new ActOccurrenceId(occurrenceA)] = shared, [new ActOccurrenceId(occurrenceB)] = shared });

        var rows = await client.GetOpenAsync(Actor, default);

        Assert.Equal(4, rows.Count);
        Assert.Equal(1, occurrences.Calls);
        var call = Assert.Single(titles.Calls);
        Assert.Equal(2, call.Count);
    }

    [Fact]
    public async Task ASubjectThatNamesNoClass_LeavesTheRowWithoutOne()
    {
        var (client, _, _) = Arrange([ForActor(ActionItemType.PaymentAwaiting, ActionItemSubjectKind.Booking, Guid.NewGuid())], []);

        var row = Assert.Single(await client.GetOpenAsync(Actor, default));

        Assert.Null(row.Title);
        Assert.Null(row.SlotId);
    }

    [Fact]
    public async Task AClassThatIsGone_LeavesTheRowWithoutAName()
    {
        var (client, _, _) = Arrange([ForActor(ActionItemType.TakeSeat, ActionItemSubjectKind.Slot, Guid.NewGuid())], []);

        var row = Assert.Single(await client.GetOpenAsync(Actor, default));

        Assert.Null(row.Title);
        Assert.Null(row.SlotId);
    }

    // Spaces come from the ACCOUNT: an item addressed to a studio the person administers is theirs whichever role they are acting in,
    // and an item for a studio they are not in is not.
    [Fact]
    public async Task ItemsOfEverySpaceThePersonActsIn_AreRead_AndOthersAreNot()
    {
        var mine = new TenantId(Guid.NewGuid());
        var alsoMine = new TenantId(Guid.NewGuid());
        var notMine = new TenantId(Guid.NewGuid());

        ActionItem ForSpace(TenantId space) => ActionItem.Create(
            space, ActionItemRecipient.ForSpace(space), ActionItemType.HallRentalRequest, ActionItemSubjectKind.HallRentalRequest,
            Guid.NewGuid(), visibleFromUtc: Now.AddHours(-1), now: Now.AddHours(-2));

        var (client, _, _) = Arrange([ForSpace(mine), ForSpace(alsoMine), ForSpace(notMine)], [mine, alsoMine]);

        var rows = await client.GetOpenAsync(Actor, default);

        Assert.Equal(2, rows.Count);
    }

    [Fact]
    public async Task NothingOpen_IsAnEmptyList_AndNoLookupRuns()
    {
        var (client, titles, occurrences) = Arrange([], []);

        Assert.Empty(await client.GetOpenAsync(Actor, default));
        Assert.Empty(titles.Calls);
        Assert.Equal(0, occurrences.Calls);
    }

    [Fact]
    public async Task ABookingItem_TakesTheNameOfTheClassTheBookingIsFor_AndOpensIt()
    {
        var slot = Guid.NewGuid();
        var booking = Guid.NewGuid();
        var (client, _, _) = Arrange(
            [ForActor(ActionItemType.PaymentAwaiting, ActionItemSubjectKind.Booking, booking)], [],
            titles: new Dictionary<ScheduleSlotId, string> { [new ScheduleSlotId(slot)] = "Хатха-йога" },
            bookings: new Bookings(new Dictionary<BookingId, Guid> { [new BookingId(booking)] = slot }));

        var row = Assert.Single(await client.GetOpenAsync(Actor, default));

        Assert.Equal("Хатха-йога", row.Title);
        Assert.Equal(slot, row.SlotId);
    }

    // A refund is about a PAYMENT; what it was paid for is the order's current subject, and only a booking's subject leads to a class.
    [Fact]
    public async Task APaymentItem_LeadsToTheClassThroughTheOrdersBooking()
    {
        var slot = Guid.NewGuid();
        var booking = Guid.NewGuid();
        var payment = Guid.NewGuid();
        var (client, _, _) = Arrange(
            [ForActor(ActionItemType.RefundOwed, ActionItemSubjectKind.Payment, payment)], [],
            titles: new Dictionary<ScheduleSlotId, string> { [new ScheduleSlotId(slot)] = "Вечірня віньяса" },
            bookings: new Bookings(new Dictionary<BookingId, Guid> { [new BookingId(booking)] = slot }),
            paymentSubjects: new Dictionary<PaymentId, string> { [new PaymentId(payment)] = $"booking-{booking}" });

        var row = Assert.Single(await client.GetOpenAsync(Actor, default));

        Assert.Equal("Вечірня віньяса", row.Title);
        Assert.Equal(slot, row.SlotId);
    }

    [Fact]
    public async Task APaymentForSomethingThatIsNotAClass_LeadsNowhere_AndIsNotAControl()
    {
        var payment = Guid.NewGuid();
        var (client, _, _) = Arrange(
            [ForActor(ActionItemType.RefundOwed, ActionItemSubjectKind.Payment, payment)], [],
            paymentSubjects: new Dictionary<PaymentId, string> { [new PaymentId(payment)] = $"membership-{Guid.NewGuid()}" });

        var row = Assert.Single(await client.GetOpenAsync(Actor, default));

        Assert.Null(row.Title);
        Assert.Null(row.SlotId);
    }

    // #11758 (boards ActualTeacherMoney, Payments) — a refund of money that is not a class has no class to name it: the row says who is owed and how much, and where the studio knows no payer, what the money was for.
    [Theory]
    [InlineData("Софія Бондар", "Софія Бондар")]
    [InlineData(null, "Абонемент 8 занять")]
    public async Task ARefundThatIsNotAClasses_NamesWhoIsOwedAndHowMuch(string? payer, string expectedTitle)
    {
        var tenant = TenantId.New();
        var payment = CompletedOwed(FlowOS.Modules.Payments.Domain.Aggregates.Payment.Create(
            tenant, FlowOS.Modules.Payments.Domain.ValueObjects.OrderId.New(), FlowOS.Modules.Payments.Domain.ValueObjects.PaymentClientId.ForCrmClient(Guid.NewGuid()),
            "membership-purchase-gift", 240000, "Абонемент 8 занять", clientDisplayName: payer, provider: FlowOS.Modules.Payments.Domain.ValueObjects.PaymentProvider.LiqPay));
        var (client, _, _) = Arrange(
            [ForActor(ActionItemType.RefundOwed, ActionItemSubjectKind.Payment, payment.Id.Value, tenant)], [tenant],
            paymentSubjects: new Dictionary<PaymentId, string> { [payment.Id] = $"membership-purchase-{Guid.NewGuid()}" },
            configurePayments: payments => payments.FindAsync(payment.Id, tenant, Arg.Any<CancellationToken>()).Returns(payment));

        var row = Assert.Single(await client.GetOpenAsync(Actor, default));

        Assert.Equal(expectedTitle, row.Title);
        Assert.Equal(240000, row.RefundKopecks);
        Assert.Null(row.SlotId);
    }

    // The row of a class keeps its class name and carries no figure.
    [Fact]
    public async Task ARefundOfAClass_KeepsTheClassName_AndCarriesNoFigure()
    {
        var tenant = TenantId.New();
        var slot = Guid.NewGuid();
        var booking = Guid.NewGuid();
        var payment = CompletedOwed(FlowOS.Modules.Payments.Domain.Aggregates.Payment.Create(
            tenant, FlowOS.Modules.Payments.Domain.ValueObjects.OrderId.New(), FlowOS.Modules.Payments.Domain.ValueObjects.PaymentClientId.ForCrmClient(Guid.NewGuid()),
            $"booking-{booking}", 25000, "Вечірня віньяса", clientDisplayName: "Ірина Мороз", provider: FlowOS.Modules.Payments.Domain.ValueObjects.PaymentProvider.LiqPay));
        var (client, _, _) = Arrange(
            [ForActor(ActionItemType.RefundOwed, ActionItemSubjectKind.Payment, payment.Id.Value, tenant)], [tenant],
            titles: new Dictionary<ScheduleSlotId, string> { [new ScheduleSlotId(slot)] = "Вечірня віньяса" },
            bookings: new Bookings(new Dictionary<BookingId, Guid> { [new BookingId(booking)] = slot }),
            paymentSubjects: new Dictionary<PaymentId, string> { [payment.Id] = $"booking-{booking}" },
            configurePayments: payments => payments.FindAsync(payment.Id, tenant, Arg.Any<CancellationToken>()).Returns(payment));

        var row = Assert.Single(await client.GetOpenAsync(Actor, default));

        Assert.Equal("Вечірня віньяса", row.Title);
        Assert.Null(row.RefundKopecks);
    }

    // A booking whose slot can no longer be titled is not a class the row can name either: it says who is owed (#11758).
    [Fact]
    public async Task ARefundOfAClassThatCannotBeTitled_NamesWhoIsOwed()
    {
        var tenant = TenantId.New();
        var booking = Guid.NewGuid();
        var payment = CompletedOwed(FlowOS.Modules.Payments.Domain.Aggregates.Payment.Create(
            tenant, FlowOS.Modules.Payments.Domain.ValueObjects.OrderId.New(), FlowOS.Modules.Payments.Domain.ValueObjects.PaymentClientId.ForCrmClient(Guid.NewGuid()),
            $"booking-{booking}", 25000, "Вечірня віньяса", clientDisplayName: "Ірина Мороз", provider: FlowOS.Modules.Payments.Domain.ValueObjects.PaymentProvider.LiqPay));
        var (client, _, _) = Arrange(
            [ForActor(ActionItemType.RefundOwed, ActionItemSubjectKind.Payment, payment.Id.Value, tenant)], [tenant],
            bookings: new Bookings(new Dictionary<BookingId, Guid> { [new BookingId(booking)] = Guid.NewGuid() }),
            paymentSubjects: new Dictionary<PaymentId, string> { [payment.Id] = $"booking-{booking}" },
            configurePayments: payments => payments.FindAsync(payment.Id, tenant, Arg.Any<CancellationToken>()).Returns(payment));

        var row = Assert.Single(await client.GetOpenAsync(Actor, default));

        Assert.Equal("Ірина Мороз", row.Title);
        Assert.Equal(25000, row.RefundKopecks);
    }

    // The booking batch is shared: an item about a booking and a refund of the same booking ask Booking once, for that booking once.
    [Fact]
    public async Task ABookingAndAPaymentOfTheSameBooking_AreOneBatch_ForOneBooking()
    {
        var slot = Guid.NewGuid();
        var booking = Guid.NewGuid();
        var payment = Guid.NewGuid();
        var bookings = new Bookings(new Dictionary<BookingId, Guid> { [new BookingId(booking)] = slot });
        var (client, _, _) = Arrange(
            [
                ForActor(ActionItemType.PaymentAwaiting, ActionItemSubjectKind.Booking, booking),
                ForActor(ActionItemType.RefundOwed, ActionItemSubjectKind.Payment, payment),
            ], [],
            titles: new Dictionary<ScheduleSlotId, string> { [new ScheduleSlotId(slot)] = "Хатха-йога" },
            bookings: bookings,
            paymentSubjects: new Dictionary<PaymentId, string> { [new PaymentId(payment)] = $"booking-{booking}" });

        var rows = await client.GetOpenAsync(Actor, default);

        Assert.Equal(2, rows.Count);
        Assert.All(rows, r => Assert.Equal("Хатха-йога", r.Title));
        var call = Assert.Single(bookings.Calls);
        Assert.Single(call);
    }

    // A rental request is about a HALL, not a class: there is no class to open, so the row is not a control, and no hall name is read (the fixture registers no IHallNameLookup, so a read would throw).
    [Fact]
    public async Task ARentalRequestItem_OpensNothing_AndIsNotTitledByTheHall()
    {
        var hall = Guid.NewGuid();
        var request = Guid.NewGuid();
        var (client, _, _) = Arrange(
            [ForActor(ActionItemType.HallRentalRequest, ActionItemSubjectKind.HallRentalRequest, request)], [],
            requestHalls: new Dictionary<HallRentalRequestId, Guid> { [new HallRentalRequestId(request)] = hall });

        var row = Assert.Single(await client.GetOpenAsync(Actor, default));

        Assert.EndsWith(" · rental", row.Title);
        Assert.Null(row.SlotId);
    }

    // Board ActualRent (#11654): the host's row is ONE line, «Ірина К. · оренда» — who asks, not the hall (the sheet it opens names the hall); a teacher whose profile cannot be read is the
    // unknown-requester word of the sheet and the halls list, with the same «оренда».
    [Fact]
    public async Task ARentalRequestItem_IsTitledByWhoAsks_AndNotByTheHall()
    {
        var hall = Guid.NewGuid();
        var named = Guid.NewGuid();
        var unnamed = Guid.NewGuid();
        var teacher = PlatformActorId.New();
        var stranger = PlatformActorId.New();
        var (client, _, _) = Arrange(
            [ForActor(ActionItemType.HallRentalRequest, ActionItemSubjectKind.HallRentalRequest, named), ForActor(ActionItemType.HallRentalRequest, ActionItemSubjectKind.HallRentalRequest, unnamed)], [],
            requestHalls: new Dictionary<HallRentalRequestId, Guid> { [new HallRentalRequestId(named)] = hall, [new HallRentalRequestId(unnamed)] = hall },
            requestRequesters: new Dictionary<HallRentalRequestId, PlatformActorId> { [new HallRentalRequestId(named)] = teacher, [new HallRentalRequestId(unnamed)] = stranger },
            practitionerNames: new Dictionary<Guid, string> { [teacher.Value] = "Ірина Коваль" });

        var rows = await client.GetOpenAsync(Actor, default);

        Assert.Equal("Ірина К. · rental", rows.Single(r => r.Item.SubjectId == named).Title);
        var nameless = rows.Single(r => r.Item.SubjectId == unnamed).Title;
        Assert.EndsWith(" · rental", nameless);
        Assert.All(rows, r => Assert.Null(r.PayerName));
    }

    // The chain can break at any link: the order is there but its booking is gone. The row keeps its verb, loses the name, and is not a control —
    // and one broken link does not hide the other rows.
    [Fact]
    public async Task APaymentWhoseBookingIsGone_LeavesThatRowBare_AndDoesNotHideTheOthers()
    {
        var slot = Guid.NewGuid();
        var gone = Guid.NewGuid();
        var payment = Guid.NewGuid();
        var (client, _, _) = Arrange(
            [
                ForActor(ActionItemType.RefundOwed, ActionItemSubjectKind.Payment, payment),
                ForActor(ActionItemType.TakeSeat, ActionItemSubjectKind.Slot, slot),
            ], [],
            titles: new Dictionary<ScheduleSlotId, string> { [new ScheduleSlotId(slot)] = "Хатха-йога" },
            bookings: new Bookings(new Dictionary<BookingId, Guid>()),
            paymentSubjects: new Dictionary<PaymentId, string> { [new PaymentId(payment)] = $"booking-{gone}" });

        var rows = await client.GetOpenAsync(Actor, default);

        Assert.Equal(2, rows.Count);
        var refund = Assert.Single(rows, r => r.Item.Type == ActionItemType.RefundOwed);
        Assert.Null(refund.Title);
        Assert.Null(refund.SlotId);
        Assert.Equal("Хатха-йога", Assert.Single(rows, r => r.Item.Type == ActionItemType.TakeSeat).Title);
    }

    // #10937 layer 7 (board ActualHostRefundUnconfirmed) — a refund owed whose attempt the provider could not confirm is the same row, now «Ім'я · повернення не підтверджено» with the pill «Перевірити».
    [Fact]
    public async Task ARefundOwedWhoseAttemptIsUnconfirmed_SaysSo_AndAsksTheHostToCheck()
    {
        var tenant = TenantId.New();
        var original = FlowOS.Modules.Payments.Domain.Aggregates.Payment.Create(
            tenant, FlowOS.Modules.Payments.Domain.ValueObjects.OrderId.New(), FlowOS.Modules.Payments.Domain.ValueObjects.PaymentClientId.ForCrmClient(Guid.NewGuid()),
            "order-unconfirmed", 25000, "Мобільність", clientDisplayName: "Ірина Мороз", provider: FlowOS.Modules.Payments.Domain.ValueObjects.PaymentProvider.LiqPay);
        var attempt = FlowOS.Modules.Payments.Domain.Aggregates.Payment.CreateRefundAttempt(
            tenant, original.OrderId, CompletedOwed(original), 25000, "order-unconfirmed:refund:1", "host_settled", new DateTimeOffset(2026, 11, 21, 9, 0, 0, TimeSpan.Zero));
        attempt.MarkRefundUnconfirmed(new DateTimeOffset(2026, 11, 22, 10, 0, 0, TimeSpan.Zero));
        var item = ForActor(ActionItemType.RefundOwed, ActionItemSubjectKind.Payment, original.Id.Value, tenant);
        var (client, _, _) = Arrange(
            [item], [tenant],
            configurePayments: payments =>
            {
                payments.FindUnconfirmedRefundOfAsync(tenant, original.Id, Arg.Any<CancellationToken>()).Returns(attempt);
                payments.FindAsync(original.Id, tenant, Arg.Any<CancellationToken>()).Returns(original);
            });

        var row = Assert.Single(await client.GetOpenAsync(Actor, default));

        // Component tests render the neutral (English) copy.
        Assert.Equal("Check", row.Pill);
        Assert.Equal("Ірина Мороз · refund not confirmed", row.Note);
    }

    private static FlowOS.Modules.Payments.Domain.Aggregates.Payment CompletedOwed(FlowOS.Modules.Payments.Domain.Aggregates.Payment payment)
    {
        payment.MarkCompleted("callback", new DateTimeOffset(2026, 11, 20, 9, 0, 0, TimeSpan.Zero));
        payment.MarkRefundOwed(FlowOS.Modules.Payments.Domain.Aggregates.RefundOwedReason.BookingCancelled, new DateTimeOffset(2026, 11, 20, 10, 0, 0, TimeSpan.Zero));
        return payment;
    }
}
