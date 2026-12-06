// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.Modules.Scheduling.Application.Hiding;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.Events;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Modules.Telegram.Domain.Entities;
using FlowOS.Web.Localization;
using FlowOS.Web.Notifications;
using FlowOS.Web.Telegram;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #12147 15c — what the handler of a match notice decides: which classes are still named, which channels, and that a redelivery is silent.
public sealed class SeekMatchNotificationHandlerTests
{
    private static readonly DateTimeOffset Now = new(2036, 3, 2, 12, 0, 0, TimeSpan.Zero);
    private readonly PlatformActorId _student = PlatformActorId.New();
    private readonly List<NotificationRequest> _requests = [];

    // SharedResource is internal, so a mock library cannot proxy its localizer.
    private sealed class Keys : IStringLocalizer<SharedResource>
    {
        public LocalizedString this[string name] => new(name, name);
        public LocalizedString this[string name, params object[] arguments] => this[name];
        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => [];
    }

    private static ScheduleSlot Online()
    {
        var slot = ScheduleSlot.CreateHistoricalFixture(
            TenantId.New(), "Yin", new TimeRange(Now.AddDays(2), Now.AddDays(2).AddHours(1)), 10, "Yoga", null,
            format: ClassFormat.Online, meetingLink: "https://meet.example.com/yin");
        slot.OpenBooking();
        return slot;
    }

    private async Task DeliverAsync(ScheduleSlot[] open, Guid[] told, bool telegramBound = false, bool pushDevice = false, bool weekly = false, bool duplicate = false, SessionInterestRequest? asked = null)
    {
        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.GetAllBookingOpenByDateRangeAsync(Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns(open);
        var bookings = Substitute.For<IBookingRepository>();
        bookings.CountConfirmedForSlotsAsync(default!, default).ReturnsForAnyArgs(new Dictionary<FlowOS.Modules.Booking.Domain.ValueObjects.SlotId, int>());
        var requests = Substitute.For<ISessionInterestRequestRepository>();
        requests.FindAsync(default, default).ReturnsForAnyArgs(asked);
        var bindings = Substitute.For<IPlatformTelegramBindingRepository>();
        bindings.ListActiveByActorAsync(default, default).ReturnsForAnyArgs(
            telegramBound ? [PlatformTelegramBinding.IssueActiveForMerge(_student, 1, 2, Now)] : []);
        var bot = Substitute.For<IPlatformTelegramBotSender>();
        bot.IsConfigured.Returns(true);
        var devices = Substitute.For<FlowOS.Modules.Notifications.Application.Queries.IPushSubscriptionRepository>();
        devices.GetByActorAsync(default, default).ReturnsForAnyArgs(
            pushDevice ? [FlowOS.Modules.Notifications.Domain.Aggregates.PushSubscription.Register(_student, "https://push.example.net/a", "key", "auth", "phone", Now)] : []);
        var offers = Substitute.For<FlowOS.Modules.Scheduling.Application.Queries.ISlotOfferReader>();
        offers.GetAsync(default!, default).ReturnsForAnyArgs(ci => ci.ArgAt<IReadOnlyCollection<Guid>>(0)
            .Select(id => new FlowOS.Modules.Scheduling.Application.Queries.SlotOffer(id, weekly ? Guid.NewGuid() : id, Now, weekly)).ToList());
        var taxonomy = Substitute.For<IDisciplineTaxonomyReader>();
        taxonomy.GetAll().Returns([]);

        var services = new ServiceCollection()
            .AddSingleton(slots)
            .AddSingleton(Substitute.For<IStudioInstructorRepository>())
            .AddSingleton<ISchedulingHiddenActors>(new AllVisibleSchedulingHiddenActors())
            .AddScoped<GetPublicOpenSlotsHandler>()
            .AddSingleton(bookings)
            .AddSingleton(Substitute.For<ICityReference>())
            .AddSingleton(Substitute.For<ITenantRepository>())
            .AddSingleton(requests)
            .AddSingleton(bindings)
            .AddSingleton(bot)
            .AddSingleton(devices)
            .AddSingleton(offers)
            .AddSingleton(taxonomy)
            .BuildServiceProvider();

        var notifications = Substitute.For<INotificationRepository>();
        notifications.ExistsForCorrelationAsync(default(TenantId?), default!, default!, default, default!, default).ReturnsForAnyArgs(duplicate);
        notifications.TryAddAsync(default!, default).ReturnsForAnyArgs(ci =>
        {
            if (!duplicate)
                _requests.Add(ci.ArgAt<NotificationRequest>(0));
            return Task.FromResult(!duplicate);
        });
        var request = new RequestNotificationHandler(
            notifications, ExplicitEmailOptIn.Preferences(), ExplicitEmailOptIn.PlatformPreferences(), Substitute.For<IQuietHoursRepository>(),
            Substitute.For<IDigestPreferenceRepository>(), Substitute.For<ITenantNotificationDefaultsRepository>(), TimeProvider.System);
        var localizer = new Keys();
        var clock = Substitute.For<TimeProvider>();
        clock.GetUtcNow().Returns(Now);

        var found = new SeekMatchFound(
            SeekMatchNoticeId.New(), _student,
            [.. told.Select(id => new SeekNoticeItem(SessionInterestRequestId.New(), Guid.NewGuid(), id))], Now);
        await new SeekMatchNotificationHandler(services, request, localizer, clock).HandleAsync(
            OutboxMessage.For(null, typeof(SeekMatchFound).FullName!, JsonSerializer.Serialize(found), Now), CancellationToken.None);
    }

    [Fact]
    public async Task AClassGoneByDelivery_IsNotNamed_AndWithNoneLeftNothingIsSent()
    {
        var open = Online();
        await DeliverAsync([open], [Guid.NewGuid(), open.Id.Value]);
        var sent = Assert.Single(_requests);
        Assert.True(sent.Parameters.ContainsKey("SeekClass1"));
        Assert.False(sent.Parameters.ContainsKey("SeekClass2"));

        _requests.Clear();
        await DeliverAsync([open], [Guid.NewGuid()]);
        Assert.Empty(_requests);
    }

    [Fact]
    public async Task TelegramIsAskedOnlyForADeliverableBinding()
    {
        var open = Online();
        await DeliverAsync([open], [open.Id.Value]);
        Assert.Equal(NotificationChannel.Email, Assert.Single(_requests).Channel);

        _requests.Clear();
        await DeliverAsync([open], [open.Id.Value], telegramBound: true);
        Assert.Equal([NotificationChannel.Email, NotificationChannel.Telegram], _requests.Select(r => r.Channel));
    }

    // D52-X63r — a person with a push device is also pushed: the title is the letter's subject, the line names the nearest class, and the tap opens it.
    [Fact]
    public async Task APersonWithAPushDevice_IsPushedTheNearestClass()
    {
        var open = Online();
        await DeliverAsync([open], [open.Id.Value], pushDevice: true);

        Assert.Equal([NotificationChannel.Email, NotificationChannel.WebPush], _requests.Select(r => r.Channel));
        var push = _requests.Single(r => r.Channel == NotificationChannel.WebPush);
        Assert.False(string.IsNullOrWhiteSpace(push.Parameters[NotificationParameterKeys.PushTitle]));
        Assert.Contains(push.Parameters["SeekClass1"], push.Parameters[NotificationParameterKeys.PushBody], StringComparison.Ordinal);
        Assert.False(_requests.Single(r => r.Channel == NotificationChannel.Email).Parameters.ContainsKey(NotificationParameterKeys.PushTitle));
    }

    // Board SeekMatchEmail: «ср, 15 жовтня · 19:00 · щотижня» — a class of a weekly series says so, a single class does not.
    [Fact]
    public async Task AWeeklySeriesClass_SaysWeeklyAfterTheTime_AndASingleClassDoesNot()
    {
        var open = Online();
        await DeliverAsync([open], [open.Id.Value], weekly: true);
        Assert.EndsWith(" · Email.seek.match.Weekly", Assert.Single(_requests).Parameters["SeekWhen1"], StringComparison.Ordinal);

        _requests.Clear();
        await DeliverAsync([open], [open.Id.Value]);
        Assert.DoesNotContain("Weekly", Assert.Single(_requests).Parameters["SeekWhen1"], StringComparison.Ordinal);
    }

    [Fact]
    public async Task ARedelivery_IsSwallowed()
    {
        var open = Online();
        await DeliverAsync([open], [open.Id.Value], duplicate: true);
        Assert.Empty(_requests);
    }

    [Fact]
    public async Task TheRequestsLastDay_IsTheLocalOne_NotTheUtcOne()
    {
        var open = Online();
        // 23:30 UTC on 10 March is already 11 March in Kyiv.
        var made = new DateTimeOffset(2036, 3, 10, 23, 30, 0, TimeSpan.Zero) - SessionInterestRequest.ExpiresAfter;
        var asked = SessionInterestRequest.Seek(
            _student, null, new SeekWhen(SeekDays.Monday, PartsOfDay.Evening, null), SessionFormat.Online, null, null, made);

        await DeliverAsync([open], [open.Id.Value], asked: asked);

        Assert.StartsWith("11 ", Assert.Single(_requests).Parameters["ValidUntil"], StringComparison.Ordinal);
    }
}
