// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Notifications;
using FlowOS.Web.Scheduling;
using BookingSource = FlowOS.Modules.Booking.Domain.ValueObjects.BookingSource;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #11647 — a student whose teacher has no space is booked into a class with no studio and no CRM client, and the confirmation handler used to leave the message handled and write to nobody. The person is a PlatformActor: the letter goes to their
// account's address and says what the teacher set — the time, the place (free text, there is no hall) and the price.
public sealed class StudioLessBookingConfirmationTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 28, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Start = new(2026, 12, 10, 8, 0, 0, TimeSpan.Zero);   // 10:00 in Kyiv in December

    private readonly PlatformActorId _student = PlatformActorId.New();
    private readonly PlatformActorId _teacher = PlatformActorId.New();
    private readonly List<NotificationRequest> _sent = [];

    private ScheduleSlot Slot(string? location = "Парк Шевченка", long? price = 30_000) =>
        ScheduleSlot.CreateHistoricalFixture(null, "Індивідуальна практика", new TimeRange(Start, Start.AddHours(1)), 1, "Yoga", null, priceKopecks: price, location: location, ownedBy: SlotOwner.Practitioner(_teacher));

    private BookingConfirmedNotificationHandler Handler(ScheduleSlot? slot, string? email = "student@example.com", bool telegram = false)
    {
        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.FindByIdAsync(Arg.Any<ScheduleSlotId>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(slot));
        var notifications = Substitute.For<INotificationRepository>();
        notifications.ExistsForCorrelationAsync(
            Arg.Any<TenantId>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<NotificationChannel>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(false);
        notifications.TryAddAsync(Arg.Any<NotificationRequest>(), Arg.Any<CancellationToken>()).Returns(ci =>
        {
            _sent.Add(ci.ArgAt<NotificationRequest>(0));
            return Task.FromResult(true);
        });
        var request = new RequestNotificationHandler(
            notifications, ExplicitEmailOptIn.Preferences(), ExplicitEmailOptIn.PlatformPreferences(), Substitute.For<IQuietHoursRepository>(),
            Substitute.For<IDigestPreferenceRepository>(), Substitute.For<ITenantNotificationDefaultsRepository>(), TimeProvider.System);

        var users = Substitute.For<UserManager<FlowOSUser>>(Substitute.For<IUserStore<FlowOSUser>>(), null, null, null, null, null, null, null, null);
        users.FindByIdAsync(_student.Value.ToString()).Returns(email is null ? null : ConfirmedAccount(email));

        var halls = Substitute.For<IHallRepository>();
        var tenants = Substitute.For<ITenantRepository>();
        var localizer = new StringLocalizer<FlowOS.Web.Localization.SharedResource>(new ResourceManagerStringLocalizerFactory(
            Microsoft.Extensions.Options.Options.Create(new LocalizationOptions { ResourcesPath = "Resources" }), NullLoggerFactory.Instance));

        return new BookingConfirmedNotificationHandler(
            request, Substitute.For<IClientRepository>(), HostReachability.For(null, false, platformTelegramActor: telegram ? _student : null), slots, new ClassWhereLine(halls, tenants, localizer),
            new StudioTime(new ConfigurationBuilder().Build()), localizer, NullLogger<BookingConfirmedNotificationHandler>.Instance, users);
    }

    // #12190 — a letter goes only to a confirmed address, so the person's address here is confirmed.
    private static FlowOSUser ConfirmedAccount(string email)
    {
        var account = FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create("+380501234567"), email);
        account.EmailConfirmed = true;
        return account;
    }

    private OutboxMessage Created(BookingSource source = BookingSource.SelfService)
    {
        var created = new BookingCreated(null, BookingId.New(), BookingSubject.OfActor(_student), SlotId.New(), Now, source);
        return OutboxMessage.For(TenantId.Platform, typeof(BookingCreated).FullName!, JsonSerializer.Serialize(created), Now);
    }

    [Fact]
    public async Task APersonsBooking_IsConfirmedByE_Mail_WithTheTime_ThePlaceTheTeacherGave_AndThePrice()
    {
        await Handler(Slot()).HandleAsync(Created(), CancellationToken.None);

        var letter = Assert.Single(_sent);
        Assert.Equal("booking.confirmed_solo", letter.TemplateKey);
        Assert.Equal(NotificationChannel.Email, letter.Channel);
        Assert.Equal($"actor:{_student.Value}", letter.RecipientRef);
        Assert.Equal("Індивідуальна практика", letter.Parameters["ClassName"]);
        Assert.Equal("Парк Шевченка", letter.Parameters["Where"]);
        Assert.Contains("10:00", letter.Parameters["When"]);
        Assert.Contains("300", letter.Parameters["Price"]);
        Assert.Equal("student@example.com", letter.Parameters["DeliveredTo"]);
    }

    [Fact]
    public async Task AFreeSession_SaysFree_NotAFieldNobodyFilled()
    {
        await Handler(Slot(price: null)).HandleAsync(Created(), CancellationToken.None);

        Assert.Equal("безкоштовно", Assert.Single(_sent).Parameters["Price"].ToLowerInvariant());
    }

    [Fact]
    public async Task AWalkIn_IsNotToldAfterTheFact_AsBefore()
    {
        await Handler(Slot()).HandleAsync(Created(BookingSource.WalkIn), CancellationToken.None);

        Assert.Empty(_sent);
    }

    [Fact]
    public async Task WithNoAddressOnTheAccount_OrNoSlot_NothingIsRequested_AndNothingThrows()
    {
        await Handler(Slot(), email: null).HandleAsync(Created(), CancellationToken.None);
        await Handler(slot: null).HandleAsync(Created(), CancellationToken.None);

        Assert.Empty(_sent);
    }

    // #12203 — an account signed in with Telegram and holding no e-mail is told through its own Telegram (D52-X63g), with the same facts.
    [Fact]
    public async Task ATelegramAccountWithNoE_Mail_IsConfirmedThroughItsTelegram()
    {
        await Handler(Slot(), email: null, telegram: true).HandleAsync(Created(), CancellationToken.None);

        var message = Assert.Single(_sent);
        Assert.Equal(NotificationChannel.Telegram, message.Channel);
        Assert.Equal("booking.confirmed", message.TemplateKey);
        Assert.Equal($"actor:{_student.Value}", message.RecipientRef);
        Assert.Equal("Індивідуальна практика", message.Parameters["ClassName"]);
        Assert.Equal("Парк Шевченка", message.Parameters["Where"]);
    }

    [Fact]
    public async Task AnAccountWithBoth_IsConfirmedOnBoth_AndOnlyTheLetterNamesTheAddress()
    {
        await Handler(Slot(), telegram: true).HandleAsync(Created(), CancellationToken.None);

        Assert.Equal([NotificationChannel.Email, NotificationChannel.Telegram], _sent.Select(n => n.Channel));
        Assert.Equal("student@example.com", _sent[0].Parameters["DeliveredTo"]);
        Assert.NotEqual("student@example.com", _sent[1].Parameters["DeliveredTo"]);
    }
}
