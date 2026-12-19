// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.Events;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Localization;
using FlowOS.Web.Notifications;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Localization;
using FlowOS.Web.Payments;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;
using BookingClientId = FlowOS.Modules.Booking.Domain.ValueObjects.ClientId;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;

namespace FlowOS.Tests.Component;

// #8129 (owner 2026-10-20) — the people booked into a class whose time, place or price changed are told, once per channel and once per EDIT: in-app and e-mail,
// each about their own booking only. A booking made after the change knew the new terms; a cancelled or unconfirmed one has nothing to be told about; a replay is a
// duplicate and not an error; a class with no studio is not skipped.
public sealed class ClassTermsChangedNotificationHandlerTests
{
    private static readonly DateTimeOffset Start = DateTimeOffset.UtcNow.AddDays(5);
    // The change happens AFTER the bookings the helpers make: Booking.Confirm stamps ConfirmedAtUtc with the real clock, so the edit is placed an hour ahead of it.
    private static readonly DateTimeOffset ChangedAt = DateTimeOffset.UtcNow.AddHours(1);
    private static readonly DateTimeOffset ConfirmedAt = ChangedAt.AddHours(-1);

    private readonly TenantId _studio = TenantId.New();
    private readonly Hall _light = Hall.Create(TenantId.New(), "Світлий зал", 14);
    private readonly Hall _chamber = Hall.Create(TenantId.New(), "Камерний зал", 8);

    private ScheduleSlot InHall()
    {
        var slot = ScheduleSlot.Create(_studio, "Хатха", new TimeRange(Start, Start.AddHours(1)), 10, "yoga", HallId.New(), priceKopecks: 30000, hallCapacity: 20);
        slot.OpenBooking(silent: true);
        return slot;
    }

    private ScheduleSlot Venueless(PlatformActorId owner)
    {
        var slot = ScheduleSlot.Create(null, "Онлайн-практика", new TimeRange(Start, Start.AddHours(1)), 10, "yoga", null, location: "Park", ownedBy: SlotOwner.Practitioner(owner), priceKopecks: 30000);
        slot.OpenBooking(silent: true);
        return slot;
    }

    private BookingAggregate Booked(
        ScheduleSlot slot, Client client, DateTimeOffset requestedAt, bool confirm = true, bool cancel = false, Guid? membershipId = null, bool firstClass = false)
    {
        var booking = BookingAggregate.Create(
            _studio, new BookingClientId(client.Id.Value), new BookingSlotId(slot.Id.Value),
            tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: Start, nowUtc: requestedAt,
            membershipId: membershipId, trialRequested: firstClass, slotIsRegularClass: firstClass, trialIsDiscounted: firstClass);
        if (confirm)
            booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, ConfirmedAt);
        if (cancel)
            booking.Cancel(requestedAt.AddMinutes(1), Start, TimeSpan.Zero, "client_request");
        return booking;
    }

    private static BookingAggregate PersonBooked(ScheduleSlot slot, PlatformActorId person)
    {
        var booking = BookingAggregate.CreateForVenuelessEvent(person, new BookingSlotId(slot.Id.Value), false, true, Start, ChangedAt.AddDays(-3));
        booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, ConfirmedAt);
        return booking;
    }

    private Client LinkedClient() => Client.CreateLinked(_studio, PlatformActorId.New(), $"{Guid.NewGuid():N}@example.test", "Ірина");

    private Client UnlinkedClient() => Client.Create(_studio, "Олег", "Петренко", $"{Guid.NewGuid():N}@example.test", gdprConsentGiven: true);

    // The window is measured from the EARLIER of the two starts: a class that moved away from tomorrow still wakes the student who planned for tomorrow.
    [Theory]
    [InlineData(3, 24 * 7, true)]
    [InlineData(24 * 7, 3, true)]
    [InlineData(24 * 6, 24 * 7, false)]
    public async Task ATimeChange_PushesTheStudentWithADevice_OnlyWhenEitherStartIsWithin24Hours(int previousHours, int newHours, bool pushed)
    {
        var slot = InHall();
        var client = LinkedClient();
        var now = TimeProvider.System.GetUtcNow();
        var changed = new ClassTermsChanged(
            _studio, slot.Id, Guid.NewGuid(), ChangedAt, ClassTermsChange.Time,
            now.AddHours(previousHours), now.AddHours(previousHours + 1), now.AddHours(newHours), now.AddHours(newHours + 1), null, null, 30000, 30000);
        var (handler, sent, _) = Build(slot, [Booked(slot, client, ChangedAt.AddDays(-3))], [client], device: true);

        await handler.HandleAsync(Message(changed), CancellationToken.None);

        var push = sent.Where(s => s.Channel == NotificationChannel.WebPush).ToList();
        Assert.Equal(pushed ? 1 : 0, push.Count);
        if (pushed)
            Assert.Equal($"actor:{client.LinkedActorId!.Value.Value}", push[0].Recipient);
    }

    private sealed record Sent(NotificationChannel Channel, string Recipient, string Template, string Correlation, IReadOnlyDictionary<string, string> Parameters, TenantId? Tenant);

    private (ClassTermsChangedNotificationHandler Handler, List<Sent> Sent, IBookingRepository Bookings) Build(
        ScheduleSlot slot, IReadOnlyList<BookingAggregate> bookings, IReadOnlyList<Client> clients, bool duplicate = false, bool venueless = false, bool flagOn = true, bool device = false)
    {
        var sent = new List<Sent>();

        var bookingRepo = Substitute.For<IBookingRepository>();
        bookingRepo.GetBySlotAsync(_studio, Arg.Any<BookingSlotId>(), Arg.Any<CancellationToken>()).Returns(bookings);
        bookingRepo.GetBySlotAsync(Arg.Is<TenantId>(t => t != _studio), Arg.Any<BookingSlotId>(), Arg.Any<CancellationToken>()).Returns([]);
        bookingRepo.GetBySlotIdsAsync(Arg.Any<IReadOnlyCollection<BookingSlotId>>(), Arg.Any<CancellationToken>()).Returns(bookings);

        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.FindAsync(slot.Id, _studio, Arg.Any<CancellationToken>()).Returns(slot);
        slots.FindByIdAsync(slot.Id, Arg.Any<CancellationToken>()).Returns(slot);

        var hallRepo = Substitute.For<IHallRepository>();
        hallRepo.FindAsync(_light.Id, _studio, Arg.Any<CancellationToken>()).Returns(_light);
        hallRepo.FindAsync(_chamber.Id, _studio, Arg.Any<CancellationToken>()).Returns(_chamber);

        var clientRepo = Substitute.For<IClientRepository>();
        foreach (var c in clients)
            clientRepo.FindAsync(c.Id, _studio, Arg.Any<CancellationToken>()).Returns(c);

        var notifications = Substitute.For<INotificationRepository>();
        notifications.ExistsForCorrelationAsync(
            Arg.Any<TenantId>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<NotificationChannel>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(false);
        notifications.TryAddAsync(Arg.Any<NotificationRequest>(), Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                var r = ci.ArgAt<NotificationRequest>(0);
                sent.Add(new Sent(r.Channel, r.RecipientRef, r.TemplateKey, r.CorrelationKey, r.Parameters, r.TenantIdOrNull));
                return Task.FromResult(!duplicate);
            });

        var request = new RequestNotificationHandler(
            notifications,
            ExplicitEmailOptIn.Preferences(),
            ExplicitEmailOptIn.PlatformPreferences(),
            Substitute.For<IQuietHoursRepository>(),
            Substitute.For<IDigestPreferenceRepository>(),
            Substitute.For<ITenantNotificationDefaultsRepository>(),
            TimeProvider.System);

        var localizer = new StringLocalizer<SharedResource>(
            new ResourceManagerStringLocalizerFactory(
                Microsoft.Extensions.Options.Options.Create(new LocalizationOptions { ResourcesPath = "Resources" }), NullLoggerFactory.Instance));

        var subscriptions = Substitute.For<IPushSubscriptionRepository>();
        if (device && clients.FirstOrDefault()?.LinkedActorId is { } deviceOwner)
            subscriptions.GetByActorAsync(deviceOwner, Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<PushSubscription>>(
                [PushSubscription.Register(deviceOwner, "https://push.example.net/a", "key", "auth", "phone", ChangedAt)]));

        var handler = new ClassTermsChangedNotificationHandler(
            bookingRepo, slots, hallRepo, clientRepo, HostReachability.For(clients.FirstOrDefault()?.LinkedActorId, true), request,
            new StudioTime(new ConfigurationBuilder().Build()), localizer,
            flagOn ? new OnlyReleaseFlagGate(ReleaseFlags.NotificationsClassTermsChanged) : new OffReleaseFlagGate(),
            new HostPushRequester(request, subscriptions, TimeProvider.System, NullLogger<HostPushRequester>.Instance),
            NullLogger<ClassTermsChangedNotificationHandler>.Instance);
        return (handler, sent, bookingRepo);
    }

    private static ClassTermsChanged Changed(
        ScheduleSlot slot, TenantId? tenant, ClassTermsChange what, Guid? changeId = null, HallId? from = null, HallId? to = null,
        long? priceFrom = 30000, long? priceTo = 50000, DateTimeOffset? changedAt = null) =>
        new(tenant, slot.Id, changeId ?? Guid.NewGuid(), changedAt ?? ChangedAt, what,
            Start, Start.AddHours(1), what.HasFlag(ClassTermsChange.Time) ? Start.AddHours(3) : Start, what.HasFlag(ClassTermsChange.Time) ? Start.AddHours(4) : Start.AddHours(1),
            from, to, priceFrom, what.HasFlag(ClassTermsChange.Price) ? priceTo : priceFrom);

    private static OutboxMessage Message(ClassTermsChanged e) =>
        OutboxMessage.For(e.TenantId, typeof(ClassTermsChanged).FullName!, JsonSerializer.Serialize(e), ChangedAt);

    [Fact]
    public async Task EachConfirmedBookingMadeBeforeTheChange_IsToldOncePerChannel_InAppAndEmail_AboutItsOwnBookingOnly()
    {
        var slot = InHall();
        var ira = LinkedClient();
        var oleh = LinkedClient();
        var (handler, sent, _) = Build(slot, [Booked(slot, ira, ChangedAt.AddDays(-3)), Booked(slot, oleh, ChangedAt.AddDays(-2))], [ira, oleh]);

        await handler.HandleAsync(Message(Changed(slot, _studio, ClassTermsChange.Time)), CancellationToken.None);

        Assert.All(sent, s => Assert.Equal("booking.terms_changed", s.Template));
        var forIra = sent.Where(s => s.Recipient == RecipientRef.ForClient(ira.Id.Value).ToString()).ToList();
        Assert.Contains(forIra, s => s.Channel == NotificationChannel.InApp);
        Assert.Contains(forIra, s => s.Channel == NotificationChannel.Email);
        Assert.Equal(2, sent.Select(s => s.Recipient).Distinct().Count());
        Assert.Equal(forIra.Count, sent.Count(s => s.Recipient == RecipientRef.ForClient(oleh.Id.Value).ToString()));   // the same channels for each, no more
        Assert.Equal("Хатха", forIra[0].Parameters["ClassName"]);
        Assert.Equal(NotificationTarget.ForEvent(slot.Id.Value), forIra[0].Parameters[NotificationParameterKeys.TargetRoute]);

        // privacy: nothing in one person's parameters names the other person or their booking
        Assert.DoesNotContain(oleh.Id.Value.ToString(), string.Concat(forIra.SelectMany(s => s.Parameters.Values)));
        Assert.DoesNotContain("Олег", string.Concat(forIra.SelectMany(s => s.Parameters.Values)));
    }

    // The notice is dark until the owner says so (Release.Notifications.ClassTermsChanged): with the flag off a confirmed booking is told NOTHING and the bookings are not even read;
    // with it on, the same booking is told. Both halves on the same booking and event, so the silence is the flag and not a handler that never found anyone.
    [Fact]
    public async Task WithTheFlagOff_NobodyIsTold_AndWithItOn_TheSameBookingIs()
    {
        var slot = InHall();
        var ira = LinkedClient();
        var booking = Booked(slot, ira, ChangedAt.AddDays(-3));
        var (off, sentOff, bookingsOff) = Build(slot, [booking], [ira], flagOn: false);
        var (on, sentOn, _) = Build(slot, [booking], [ira], flagOn: true);
        var message = Message(Changed(slot, _studio, ClassTermsChange.Time));

        await off.HandleAsync(message, CancellationToken.None);
        await on.HandleAsync(message, CancellationToken.None);

        Assert.Empty(sentOff);
        await bookingsOff.DidNotReceive().GetBySlotAsync(Arg.Any<TenantId>(), Arg.Any<BookingSlotId>(), Arg.Any<CancellationToken>());
        Assert.NotEmpty(sentOn);
    }

    [Fact]
    public async Task AClientWithNoLinkedAccount_IsToldByEmailOnly_HasNoInboxToReadAnInAppNoticeIn()
    {
        var slot = InHall();
        var oleh = UnlinkedClient();
        var (handler, sent, _) = Build(slot, [Booked(slot, oleh, ChangedAt.AddDays(-3))], [oleh]);

        await handler.HandleAsync(Message(Changed(slot, _studio, ClassTermsChange.Price)), CancellationToken.None);

        var only = Assert.Single(sent);
        Assert.Equal(NotificationChannel.Email, only.Channel);
    }

    [Fact]
    public async Task ABookingConfirmedAfterTheChange_ACancelledOne_AndAnUnconfirmedOne_AreNotTold()
    {
        var slot = InHall();
        var after = LinkedClient();
        var cancelled = LinkedClient();
        var pending = LinkedClient();
        var (handler, sent, _) = Build(
            slot,
            [Booked(slot, after, ChangedAt.AddDays(-3)), Booked(slot, cancelled, ChangedAt.AddDays(-3), cancel: true), Booked(slot, pending, ChangedAt.AddDays(-3), confirm: false)],
            [after, cancelled, pending]);

        // the edit was a day ago, the helper confirmed `after` just now → that booking knew the new terms
        await handler.HandleAsync(Message(Changed(slot, _studio, ClassTermsChange.Time, changedAt: ConfirmedAt.AddDays(-1))), CancellationToken.None);
        Assert.Empty(sent);

        // the positive half, same bookings: with the edit AFTER the confirmation only the live confirmed one is told (the cancelled and the unconfirmed stay out)
        await handler.HandleAsync(Message(Changed(slot, _studio, ClassTermsChange.Time)), CancellationToken.None);
        Assert.NotEmpty(sent);
        Assert.Single(sent.Select(s => s.Recipient).Distinct());
        Assert.Equal(RecipientRef.ForClient(after.Id.Value).ToString(), sent[0].Recipient);
    }

    [Fact]
    public async Task ARedelivery_IsRefusedAsADuplicate_AndIsNotAnError()
    {
        var slot = InHall();
        var ira = LinkedClient();
        var (handler, _, _) = Build(slot, [Booked(slot, ira, ChangedAt.AddDays(-3))], [ira], duplicate: true);

        await handler.HandleAsync(Message(Changed(slot, _studio, ClassTermsChange.Time)), CancellationToken.None);
    }

    [Fact]
    public async Task TheCorrelationKeyIsTheEdit_TwoEditsTellAPersonTwice_AReplayOfOneTellsThemOnce()
    {
        var slot = InHall();
        var ira = LinkedClient();
        var booking = Booked(slot, ira, ChangedAt.AddDays(-3));
        var (handler, sent, _) = Build(slot, [booking], [ira]);
        var first = Changed(slot, _studio, ClassTermsChange.Time);
        var second = Changed(slot, _studio, ClassTermsChange.Time);

        await handler.HandleAsync(Message(first), CancellationToken.None);
        var keysOfTheFirst = sent.Select(s => s.Correlation).Distinct().ToList();
        await handler.HandleAsync(Message(second), CancellationToken.None);

        Assert.Single(keysOfTheFirst);
        Assert.Equal($"{booking.Id.Value:N}:{first.ChangeId:N}", keysOfTheFirst[0]);
        Assert.Equal(2, sent.Select(s => s.Correlation).Distinct().Count());   // the second edit has its own key: the person is told again
        Assert.Contains($"{booking.Id.Value:N}:{second.ChangeId:N}", sent.Select(s => s.Correlation));
    }

    [Fact]
    public async Task TheChangesText_ListsOnlyWhatMoved_InTheProductLanguage()
    {
        var slot = InHall();
        var ira = LinkedClient();
        var (handler, sent, _) = Build(slot, [Booked(slot, ira, ChangedAt.AddDays(-3))], [ira]);

        await handler.HandleAsync(Message(Changed(slot, _studio, ClassTermsChange.Time)), CancellationToken.None);
        var timeOnly = sent[0].Parameters["Changes"];
        sent.Clear();
        await handler.HandleAsync(Message(Changed(slot, _studio, ClassTermsChange.Price)), CancellationToken.None);
        var priceOnly = sent[0].Parameters["Changes"];

        Assert.StartsWith("час:", timeOnly);
        Assert.DoesNotContain("ціна:", timeOnly);
        Assert.StartsWith("ціна: 300 ₴ → 500 ₴", priceOnly);
        Assert.DoesNotContain("час:", priceOnly);
        Assert.Contains("нова ціна діє для нових записів", priceOnly);   // the booking's own price is not what changes
    }

    // #12057 — the price line names the class price («ваш запис — за старою ціною»). A first class was booked at the studio's first-class price and a
    // membership seat at none, so neither is told a price: a price-only change tells them nothing, a change of time and price tells them the time.
    [Fact]
    public async Task APriceChange_IsToldOnlyToBookingsThatPayTheClassPrice()
    {
        var slot = InHall();
        var (ira, newcomer, member) = (LinkedClient(), LinkedClient(), LinkedClient());
        var paying = Booked(slot, ira, ChangedAt.AddDays(-3));
        var first = Booked(slot, newcomer, ChangedAt.AddDays(-3), firstClass: true);
        var covered = Booked(slot, member, ChangedAt.AddDays(-3), membershipId: Guid.NewGuid());
        var (handler, sent, _) = Build(slot, [paying, first, covered], [ira, newcomer, member]);

        await handler.HandleAsync(Message(Changed(slot, _studio, ClassTermsChange.Price)), CancellationToken.None);

        Assert.NotEmpty(sent);
        Assert.All(sent, s => Assert.StartsWith($"{paying.Id.Value:N}:", s.Correlation));

        sent.Clear();
        await handler.HandleAsync(Message(Changed(slot, _studio, ClassTermsChange.Time | ClassTermsChange.Price)), CancellationToken.None);

        string ChangesFor(BookingAggregate b) => sent.First(s => s.Correlation.StartsWith($"{b.Id.Value:N}:", StringComparison.Ordinal)).Parameters["Changes"];
        Assert.Contains("ціна:", ChangesFor(paying));
        Assert.StartsWith("час:", ChangesFor(first));
        Assert.DoesNotContain("ціна:", ChangesFor(first));
        Assert.StartsWith("час:", ChangesFor(covered));
        Assert.DoesNotContain("ціна:", ChangesFor(covered));
    }

    [Fact]
    public async Task APlaceChange_NamesTheTwoHalls_AndAFreeClassReadsFree()
    {
        var slot = InHall();
        var ira = LinkedClient();
        var (handler, sent, _) = Build(slot, [Booked(slot, ira, ChangedAt.AddDays(-3))], [ira]);

        await handler.HandleAsync(
            Message(Changed(slot, _studio, ClassTermsChange.Place | ClassTermsChange.Price, from: _light.Id, to: _chamber.Id, priceFrom: 30000, priceTo: null)),
            CancellationToken.None);

        var changes = sent[0].Parameters["Changes"];
        Assert.Contains("місце: Світлий зал → Камерний зал", changes);
        Assert.Contains("ціна: 300 ₴ → безкоштовно", changes);
        Assert.DoesNotContain("час:", changes);
    }

    [Fact]
    public async Task AnotherTenantsEvent_TellsNobody_AndNeverAsksForOurBookings()
    {
        var slot = InHall();
        var ira = LinkedClient();
        var (handler, sent, bookings) = Build(slot, [Booked(slot, ira, ChangedAt.AddDays(-3))], [ira]);

        await handler.HandleAsync(Message(Changed(slot, TenantId.New(), ClassTermsChange.Time)), CancellationToken.None);

        Assert.Empty(sent);
        await bookings.DidNotReceive().GetBySlotAsync(_studio, Arg.Any<BookingSlotId>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AClassWithNoStudio_IsNotSkipped_ItsPeopleAreToldByActor_WithANullTenant()
    {
        var teacher = PlatformActorId.New();
        var person = PlatformActorId.New();
        var slot = Venueless(teacher);
        var (handler, sent, bookings) = Build(slot, [PersonBooked(slot, person)], [], venueless: true);

        await handler.HandleAsync(Message(Changed(slot, null, ClassTermsChange.Time)), CancellationToken.None);

        Assert.NotEmpty(sent);
        Assert.All(sent, s => Assert.Equal(RecipientRef.ForActor(person.Value).ToString(), s.Recipient));
        Assert.All(sent, s => Assert.Null(s.Tenant));
        Assert.Contains(sent, s => s.Channel == NotificationChannel.InApp);
        Assert.Contains(sent, s => s.Channel == NotificationChannel.Email);
        await bookings.Received().GetBySlotIdsAsync(Arg.Any<IReadOnlyCollection<BookingSlotId>>(), Arg.Any<CancellationToken>());
        await bookings.DidNotReceive().GetBySlotAsync(Arg.Any<TenantId>(), Arg.Any<BookingSlotId>(), Arg.Any<CancellationToken>());
    }

    // The notice names no link (INV-SCH-012), and the wording keeps the owner's two promises: the booking stays, and the person can leave. Both languages.
    [Theory]
    [InlineData("Email.booking.terms_changed.Body")]
    [InlineData("Email.booking.terms_changed.Body.Templated")]
    [InlineData("Notifications.Type.ClassTermsChanged")]
    public void TheWording_PromisesNoRefund_AndNamesNoLink(string key)
    {
        var localizer = new StringLocalizer<SharedResource>(
            new ResourceManagerStringLocalizerFactory(
                Microsoft.Extensions.Options.Options.Create(new LocalizationOptions { ResourcesPath = "Resources" }), NullLoggerFactory.Instance));

        foreach (var culture in new[] { "en", "uk" })
        {
            var before = System.Globalization.CultureInfo.CurrentUICulture;
            System.Globalization.CultureInfo.CurrentUICulture = System.Globalization.CultureInfo.GetCultureInfo(culture);
            try
            {
                var text = localizer[key].Value;
                Assert.False(localizer[key].ResourceNotFound);
                Assert.DoesNotContain("refund", text, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("поверн", text, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("http", text, StringComparison.OrdinalIgnoreCase);
            }
            finally
            {
                System.Globalization.CultureInfo.CurrentUICulture = before;
            }
        }
    }

    // #12684 — the place of a class with no hall is its address.
    [Fact]
    public async Task ANewAddress_IsNamedInTheMessage_OldAndNew()
    {
        var owner = PlatformActorId.New();
        var slot = Venueless(owner);
        var person = PlatformActorId.New();
        var changed = new ClassTermsChanged(
            null, slot.Id, Guid.NewGuid(), ChangedAt, ClassTermsChange.Place, Start, Start.AddHours(1), Start, Start.AddHours(1), null, null, 30000, 30000,
            "вул. Стара, 1", "вул. Нова, 2");
        var (handler, sent, _) = Build(slot, [PersonBooked(slot, person)], [], venueless: true);

        await handler.HandleAsync(Message(changed), CancellationToken.None);

        Assert.NotEmpty(sent);
        Assert.All(sent, s => Assert.Contains(s.Parameters.Values, v => v.Contains("вул. Стара, 1 → вул. Нова, 2", StringComparison.Ordinal)));
    }
}
