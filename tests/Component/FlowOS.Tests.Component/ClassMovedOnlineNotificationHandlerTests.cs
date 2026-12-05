using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.Events;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Notifications;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Configuration;
using FlowOS.Web.Payments;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;
using BookingClientId = FlowOS.Modules.Booking.Domain.ValueObjects.ClientId;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;

namespace FlowOS.Tests.Component;

// #7902 / DEC-236 — the people booked into a class that was moved from a hall to online are told, once; a booking made after the move knew,
// a cancelled one has nothing to be told about, a redelivery is not an error, and the notice names no link and promises no refund.
public sealed class ClassMovedOnlineNotificationHandlerTests
{
    private const string Room = "https://zoom.us/j/123456789?room=main";
    private static readonly DateTimeOffset Start = DateTimeOffset.UtcNow.AddDays(5);
    private static readonly DateTimeOffset MovedAt = DateTimeOffset.UtcNow;

    private readonly TenantId _studio = TenantId.New();

    private ScheduleSlot InHall()
    {
        var slot = ScheduleSlot.Create(_studio, "Хатха", new TimeRange(Start, Start.AddHours(1)), 10, "yoga", HallId.New());
        slot.OpenBooking();
        return slot;
    }

    private BookingAggregate Booked(ScheduleSlot slot, Client client, DateTimeOffset requestedAt, bool confirm = true, bool cancel = false)
    {
        var booking = BookingAggregate.Create(
            _studio, new BookingClientId(client.Id.Value), new BookingSlotId(slot.Id.Value),
            tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: Start, nowUtc: requestedAt);
        if (confirm)
            booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));
        if (cancel)
            booking.Cancel(requestedAt.AddMinutes(1), Start, TimeSpan.Zero, "client_request");
        return booking;
    }

    private Client LinkedClient() => Client.CreateLinked(_studio, PlatformActorId.New(), $"{Guid.NewGuid():N}@example.test", "Ірина");

    private (ClassMovedOnlineNotificationHandler Handler, List<(NotificationChannel Channel, string Recipient, string Template, string Correlation, IReadOnlyDictionary<string, string> Parameters)> Sent, IBookingRepository Bookings)
        Build(ScheduleSlot slot, IReadOnlyList<BookingAggregate> bookings, IReadOnlyList<Client> clients, bool duplicate = false, bool device = false, Microsoft.AspNetCore.Identity.UserManager<FlowOS.Modules.Platform.Domain.Identity.FlowOSUser>? users = null)
    {
        var sent = new List<(NotificationChannel, string, string, string, IReadOnlyDictionary<string, string>)>();

        var bookingRepo = Substitute.For<IBookingRepository>();
        bookingRepo.GetBySlotAsync(_studio, Arg.Any<BookingSlotId>(), Arg.Any<CancellationToken>()).Returns(bookings);
        bookingRepo.GetBySlotAsync(Arg.Is<TenantId>(t => t != _studio), Arg.Any<BookingSlotId>(), Arg.Any<CancellationToken>()).Returns([]);

        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.FindAsync(slot.Id, _studio, Arg.Any<CancellationToken>()).Returns(slot);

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
                sent.Add((r.Channel, r.RecipientRef, r.TemplateKey, r.CorrelationKey, r.Parameters));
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

        var handler = new ClassMovedOnlineNotificationHandler(
            bookingRepo, slots, clientRepo, HostReachability.For(clients.FirstOrDefault()?.LinkedActorId, true), request,
            new StudioTime(new ConfigurationBuilder().Build()), new HostPushRequester(request, PushDevices.For(device ? clients.FirstOrDefault()?.LinkedActorId : null), TimeProvider.System, NullLogger<HostPushRequester>.Instance), NullLogger<ClassMovedOnlineNotificationHandler>.Instance, users);
        return (handler, sent, bookingRepo);
    }

    private static OutboxMessage Message(ScheduleSlot slot, TenantId? tenant) =>
        OutboxMessage.For(
            tenant, typeof(ClassMovedOnline).FullName!, JsonSerializer.Serialize(new ClassMovedOnline(tenant, slot.Id, MovedAt)), MovedAt);

    [Fact]
    public async Task EachConfirmedBookingMadeBeforeTheMove_IsToldOncePerChannel_WithTheClassAndTheWay_ToTheClassPage()
    {
        var slot = InHall();
        var ira = LinkedClient();
        var oleh = LinkedClient();
        var (handler, sent, _) = Build(slot, [Booked(slot, ira, MovedAt.AddDays(-3)), Booked(slot, oleh, MovedAt.AddDays(-2))], [ira, oleh]);

        await handler.HandleAsync(Message(slot, _studio), CancellationToken.None);

        Assert.All(sent, s => Assert.Equal("booking.class_moved_online", s.Template));
        var forIra = sent.Where(s => s.Recipient == RecipientRef.ForClient(ira.Id.Value).ToString()).ToList();
        Assert.NotEmpty(forIra);
        Assert.Contains(forIra, s => s.Channel == NotificationChannel.Email);
        Assert.Equal(2, sent.Select(s => s.Recipient).Distinct().Count());
        var parameters = forIra[0].Parameters;
        Assert.Equal("Хатха", parameters["ClassName"]);
        Assert.Equal(NotificationTarget.ForEvent(slot.Id.Value), parameters[NotificationParameterKeys.TargetRoute]);
    }

    // #11922 — a client who booked with a phone alone has no address; an Email row for them could only fail at dispatch and show
    // in their bell as «Немає адреси для Email». The other channels of the same person are untouched.
    [Fact]
    public async Task AClientWithNoEmailAddress_IsNotAskedForAnEmail()
    {
        var slot = InHall();
        var phoneOnly = Client.CreateLinked(_studio, PlatformActorId.New(), null, "Ірина", phone: "+380671234567");
        var (handler, sent, _) = Build(slot, [Booked(slot, phoneOnly, MovedAt.AddDays(-3))], [phoneOnly]);

        await handler.HandleAsync(Message(slot, _studio), CancellationToken.None);

        Assert.DoesNotContain(sent, s => s.Channel == NotificationChannel.Email);
    }

    // The address of a linked client is the one on their ACCOUNT (delivery reads it there), not the snapshot on the CRM row: a phone-only guest who
    // later adds an e-mail to the account is still told by e-mail.
    [Fact]
    public async Task AClientWhoseAccountHasAnAddress_IsStillAskedForAnEmail_WhenTheSnapshotHasNone()
    {
        var slot = InHall();
        var actor = PlatformActorId.New();
        var phoneOnly = Client.CreateLinked(_studio, actor, null, "Ірина", phone: "+380671234567");
        var users = Substitute.For<Microsoft.AspNetCore.Identity.UserManager<FlowOS.Modules.Platform.Domain.Identity.FlowOSUser>>(
            Substitute.For<Microsoft.AspNetCore.Identity.IUserStore<FlowOS.Modules.Platform.Domain.Identity.FlowOSUser>>(), null, null, null, null, null, null, null, null);
        var account = FlowOS.Modules.Platform.Domain.Identity.FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create("+380671234567"));
        account.Email = "later@example.test";
        account.EmailConfirmed = true;
        users.FindByIdAsync(actor.Value.ToString()).Returns(account);
        var (handler, sent, _) = Build(slot, [Booked(slot, phoneOnly, MovedAt.AddDays(-3))], [phoneOnly], users: users);

        await handler.HandleAsync(Message(slot, _studio), CancellationToken.None);

        Assert.Contains(sent, s => s.Channel == NotificationChannel.Email);
    }

    [Fact]
    public async Task TheNotice_NamesNoLink()
    {
        var slot = InHall();
        var ira = LinkedClient();
        var (handler, sent, _) = Build(slot, [Booked(slot, ira, MovedAt.AddDays(-3))], [ira]);

        await handler.HandleAsync(Message(slot, _studio), CancellationToken.None);

        Assert.NotEmpty(sent);
        Assert.All(sent, s => Assert.DoesNotContain(Room, string.Concat(s.Parameters.Values)));
        Assert.All(sent, s => Assert.DoesNotContain("zoom", string.Concat(s.Parameters.Values), StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task ABookingMadeAfterTheMove_ACancelledOne_AndAnUnconfirmedOne_AreNotTold()
    {
        var slot = InHall();
        var after = LinkedClient();
        var cancelled = LinkedClient();
        var pending = LinkedClient();
        var (handler, sent, _) = Build(
            slot,
            [Booked(slot, after, MovedAt.AddMinutes(5)), Booked(slot, cancelled, MovedAt.AddDays(-3), cancel: true), Booked(slot, pending, MovedAt.AddDays(-3), confirm: false)],
            [after, cancelled, pending]);

        await handler.HandleAsync(Message(slot, _studio), CancellationToken.None);

        Assert.Empty(sent);
    }

    [Fact]
    public async Task ARedelivery_IsRefusedAsADuplicate_AndIsNotAnError()
    {
        var slot = InHall();
        var ira = LinkedClient();
        var (handler, _, _) = Build(slot, [Booked(slot, ira, MovedAt.AddDays(-3))], [ira], duplicate: true);

        await handler.HandleAsync(Message(slot, _studio), CancellationToken.None);
    }

    [Fact]
    public async Task OnlyTheEventsOwnTenantIsAsked_AndAnEventWithNoTenantTellsNobody()
    {
        var slot = InHall();
        var ira = LinkedClient();
        var (handler, sent, bookings) = Build(slot, [Booked(slot, ira, MovedAt.AddDays(-3))], [ira]);

        await handler.HandleAsync(Message(slot, null), CancellationToken.None);
        await handler.HandleAsync(Message(slot, TenantId.New()), CancellationToken.None);

        Assert.Empty(sent);
        await bookings.DidNotReceive().GetBySlotAsync(_studio, Arg.Any<BookingSlotId>(), Arg.Any<CancellationToken>());
    }

    // The wording promises nothing about money: a booking paid by a membership has no money to return, and the consumer that restores its visit does
    // not exist yet. The way to leave is stated; the refund is the cancel path's business.
    [Theory]
    [InlineData("Email.booking.class_moved_online.Body")]
    [InlineData("Email.booking.class_moved_online.Body.Templated")]
    [InlineData("Notifications.Type.ClassMovedOnline")]
    public void TheWording_PromisesNoRefund(string key)
    {
        var localizer = new Microsoft.Extensions.Localization.StringLocalizer<FlowOS.Web.Localization.SharedResource>(
            new Microsoft.Extensions.Localization.ResourceManagerStringLocalizerFactory(
                Microsoft.Extensions.Options.Options.Create(new Microsoft.Extensions.Localization.LocalizationOptions { ResourcesPath = "Resources" }),
                NullLoggerFactory.Instance));

        foreach (var culture in new[] { "en", "uk" })
        {
            using var _ = new CultureScope(culture);
            var text = localizer[key].Value;
            Assert.DoesNotContain("refund", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("поверн", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("гроші", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(Room, text);
        }
    }

    private sealed class CultureScope : IDisposable
    {
        private readonly System.Globalization.CultureInfo _before = System.Globalization.CultureInfo.CurrentUICulture;

        public CultureScope(string name) => System.Globalization.CultureInfo.CurrentUICulture = System.Globalization.CultureInfo.GetCultureInfo(name);

        public void Dispose() => System.Globalization.CultureInfo.CurrentUICulture = _before;
    }
    [Theory]
    [InlineData(3, true)]
    [InlineData(72, false)]
    public async Task AStudentWithADevice_IsPushed_OnlyWhenTheClassIsWithin24Hours(int hours, bool pushed)
    {
        var now = TimeProvider.System.GetUtcNow();
        var slot = ScheduleSlot.Create(_studio, "Хатха", new TimeRange(now.AddHours(hours), now.AddHours(hours + 1)), 10, "yoga", HallId.New());
        slot.OpenBooking();
        var ira = LinkedClient();
        var (handler, sent, _) = Build(slot, [Booked(slot, ira, MovedAt.AddDays(-3))], [ira], device: true);

        await handler.HandleAsync(Message(slot, _studio), CancellationToken.None);

        var push = sent.Where(s => s.Channel == NotificationChannel.WebPush).ToList();
        Assert.Equal(pushed ? 1 : 0, push.Count);
        if (pushed)
            Assert.Equal(RecipientRef.ForActor(ira.LinkedActorId!.Value.Value).ToString(), push[0].Recipient);
    }

}
