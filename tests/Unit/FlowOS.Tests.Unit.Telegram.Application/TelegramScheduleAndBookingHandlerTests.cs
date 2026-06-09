using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application;
using FlowOS.Modules.Telegram.Application.Commands;
using FlowOS.Modules.Telegram.Application.Handlers;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Modules.Telegram.Application.Queries;
using FlowOS.Modules.Telegram.Domain.Entities;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Telegram.Application;

public sealed class TelegramScheduleAndBookingHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private const long UserId = 555L;
    private const long ChatId = 666L;

    // ─── CanHandle ────────────────────────────────────────────────────────────

    [Fact]
    public void GetScheduleHandler_CanHandle_TrueForSlashSchedule()
    {
        var h = BuildScheduleHandler(new FakeTelegramBindingRepository(), null);
        Assert.True(h.CanHandle(new TelegramUpdate(1, "message", "/schedule", UserId, ChatId, null, null)));
        Assert.False(h.CanHandle(new TelegramUpdate(1, "message", "/start", UserId, ChatId, null, null)));
    }

    [Fact]
    public void CreateBookingHandler_CanHandle_TrueForBookingCreateCallback()
    {
        var h = BuildCreateBookingHandler(new FakeTelegramBindingRepository(), null, null);
        Assert.True(h.CanHandle(new TelegramUpdate(1, "callback_query", null, UserId, ChatId, "cbq1", "booking:create:abc")));
        Assert.False(h.CanHandle(new TelegramUpdate(1, "callback_query", null, UserId, ChatId, "cbq1", "booking:cancel:abc")));
    }

    [Fact]
    public void CancelBookingHandler_CanHandle_TrueForBookingCancelCallback()
    {
        var h = BuildCancelBookingHandler(new FakeTelegramBindingRepository(), null, null);
        Assert.True(h.CanHandle(new TelegramUpdate(1, "callback_query", null, UserId, ChatId, "cbq1", "booking:cancel:abc")));
        Assert.False(h.CanHandle(new TelegramUpdate(1, "message", "/bookings", UserId, ChatId, null, null)));
    }

    [Fact]
    public void UpcomingBookingsHandler_CanHandle_TrueForSlashBookings()
    {
        var h = BuildUpcomingBookingsHandler(new FakeTelegramBindingRepository(), null, null);
        Assert.True(h.CanHandle(new TelegramUpdate(1, "message", "/bookings", UserId, ChatId, null, null)));
        Assert.False(h.CanHandle(new TelegramUpdate(1, "message", "/schedule", UserId, ChatId, null, null)));
    }

    // ─── Absent binding → binding_required ───────────────────────────────────

    [Fact]
    public async Task GetScheduleHandler_AbsentBinding_RepliesBindingRequired()
    {
        var repo = new FakeTelegramBindingRepository();
        var sender = Substitute.For<INotificationSender>();
        var h = BuildScheduleHandler(repo, sender);

        await h.HandleAsync(Tenant, new TelegramUpdate(1, "message", "/schedule", UserId, ChatId, null, null), CancellationToken.None);

        await sender.Received(1).SendAsync(Tenant, ChatId, TelegramTemplateKeys.ErrorBindingRequired, Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateBookingHandler_PendingBinding_RepliesBindingRequired()
    {
        var repo = new FakeTelegramBindingRepository();
        var bind = new BindTelegramIdentityHandler(repo);
        await bind.HandleAsync(new BindTelegramIdentityCommand(Tenant, UserId, ChatId, null, null, null), CancellationToken.None);

        var sender = Substitute.For<INotificationSender>();
        var h = BuildCreateBookingHandler(repo, sender, null);

        await h.HandleAsync(Tenant, new TelegramUpdate(1, "callback_query", null, UserId, ChatId, "cbq", $"booking:create:{Guid.NewGuid()}"), CancellationToken.None);

        await sender.Received(1).SendAsync(Tenant, ChatId, TelegramTemplateKeys.ErrorBindingRequired, Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    // ─── Pending binding → binding_required for commands requiring Active ─────

    [Fact]
    public async Task UpcomingBookingsHandler_PendingBinding_RepliesBindingRequired()
    {
        var repo = new FakeTelegramBindingRepository();
        var bind = new BindTelegramIdentityHandler(repo);
        await bind.HandleAsync(new BindTelegramIdentityCommand(Tenant, UserId, ChatId, null, null, null), CancellationToken.None);

        var sender = Substitute.For<INotificationSender>();
        var h = BuildUpcomingBookingsHandler(repo, sender, null);

        await h.HandleAsync(Tenant, new TelegramUpdate(1, "message", "/bookings", UserId, ChatId, null, null), CancellationToken.None);

        await sender.Received(1).SendAsync(Tenant, ChatId, TelegramTemplateKeys.ErrorBindingRequired, Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    // ─── Successful booking ───────────────────────────────────────────────────

    [Fact]
    public async Task CreateBookingHandler_Success_SendsBookingConfirmed()
    {
        var repo = new FakeTelegramBindingRepository();
        var bind = new BindTelegramIdentityHandler(repo);
        var clientId = Guid.NewGuid();
        await bind.HandleAsync(new BindTelegramIdentityCommand(Tenant, UserId, ChatId, clientId, null, null), CancellationToken.None);

        var slotId = Guid.NewGuid();
        var bookingPort = Substitute.For<ITelegramBookingPort>();
        bookingPort.RequestBookingAsync(Tenant, clientId, slotId, Arg.Any<CancellationToken>())
            .Returns(new TelegramBookingResult(TelegramBookingOutcome.Confirmed, Guid.NewGuid()));

        var sender = Substitute.For<INotificationSender>();
        var h = BuildCreateBookingHandler(repo, sender, bookingPort);

        await h.HandleAsync(Tenant, new TelegramUpdate(1, "callback_query", null, UserId, ChatId, "cbq", $"booking:create:{slotId}"), CancellationToken.None);

        await sender.Received(1).SendAsync(Tenant, ChatId, TelegramTemplateKeys.BookingConfirmed, Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    // ─── Class full ───────────────────────────────────────────────────────────

    [Fact]
    public async Task CreateBookingHandler_ClassFull_SendsClassFull()
    {
        var repo = new FakeTelegramBindingRepository();
        var bind = new BindTelegramIdentityHandler(repo);
        var clientId = Guid.NewGuid();
        await bind.HandleAsync(new BindTelegramIdentityCommand(Tenant, UserId, ChatId, clientId, null, null), CancellationToken.None);

        var slotId = Guid.NewGuid();
        var bookingPort = Substitute.For<ITelegramBookingPort>();
        bookingPort.RequestBookingAsync(Tenant, clientId, slotId, Arg.Any<CancellationToken>())
            .Returns(new TelegramBookingResult(TelegramBookingOutcome.ClassFull));

        var sender = Substitute.For<INotificationSender>();
        var h = BuildCreateBookingHandler(repo, sender, bookingPort);

        await h.HandleAsync(Tenant, new TelegramUpdate(1, "callback_query", null, UserId, ChatId, "cbq", $"booking:create:{slotId}"), CancellationToken.None);

        await sender.Received(1).SendAsync(Tenant, ChatId, TelegramTemplateKeys.BookingClassFull, Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    // ─── Cancellation window closed ───────────────────────────────────────────

    [Fact]
    public async Task CancelBookingHandler_WindowClosed_SendsCancellationClosed()
    {
        var repo = new FakeTelegramBindingRepository();
        var bind = new BindTelegramIdentityHandler(repo);
        var clientId = Guid.NewGuid();
        await bind.HandleAsync(new BindTelegramIdentityCommand(Tenant, UserId, ChatId, clientId, null, null), CancellationToken.None);

        var bookingId = Guid.NewGuid();
        var bookingPort = Substitute.For<ITelegramBookingPort>();
        bookingPort.CancelBookingAsync(Tenant, bookingId, Arg.Any<CancellationToken>())
            .Returns(new TelegramBookingResult(TelegramBookingOutcome.CancellationWindowClosed));

        var sender = Substitute.For<INotificationSender>();
        var h = BuildCancelBookingHandler(repo, sender, bookingPort);

        await h.HandleAsync(Tenant, new TelegramUpdate(1, "callback_query", null, UserId, ChatId, "cbq", $"booking:cancel:{bookingId}"), CancellationToken.None);

        await sender.Received(1).SendAsync(Tenant, ChatId, TelegramTemplateKeys.BookingCancellationClosed, Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    // ─── Helpers ──────────────────────────────────────────────────────────────

    private static ITelegramBotConfigurationProvider NoOpConfigProvider()
    {
        var p = Substitute.For<ITelegramBotConfigurationProvider>();
        p.GetByTenantIdAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns((TelegramBotConfiguration?)null);
        return p;
    }

    private static TelegramGetScheduleHandler BuildScheduleHandler(FakeTelegramBindingRepository repo, INotificationSender? sender)
    {
        var schedulePort = Substitute.For<ITelegramSchedulePort>();
        schedulePort.GetUpcomingSlotsAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(Array.Empty<TelegramSlotDto>());
        return new TelegramGetScheduleHandler(
            new GetTelegramIdentityBindingHandler(repo),
            new UpdateLastSeenHandler(repo),
            sender ?? Substitute.For<INotificationSender>(),
            schedulePort,
            NoOpConfigProvider());
    }

    private static TelegramCreateBookingHandler BuildCreateBookingHandler(
        FakeTelegramBindingRepository repo, INotificationSender? sender, ITelegramBookingPort? bookingPort) =>
        new(new GetTelegramIdentityBindingHandler(repo),
            new UpdateLastSeenHandler(repo),
            sender ?? Substitute.For<INotificationSender>(),
            bookingPort ?? Substitute.For<ITelegramBookingPort>(),
            NoOpConfigProvider());

    private static TelegramCancelBookingHandler BuildCancelBookingHandler(
        FakeTelegramBindingRepository repo, INotificationSender? sender, ITelegramBookingPort? bookingPort) =>
        new(new GetTelegramIdentityBindingHandler(repo),
            new UpdateLastSeenHandler(repo),
            sender ?? Substitute.For<INotificationSender>(),
            bookingPort ?? Substitute.For<ITelegramBookingPort>(),
            NoOpConfigProvider());

    private static TelegramGetUpcomingBookingsHandler BuildUpcomingBookingsHandler(
        FakeTelegramBindingRepository repo, INotificationSender? sender, ITelegramBookingPort? bookingPort) =>
        new(new GetTelegramIdentityBindingHandler(repo),
            new UpdateLastSeenHandler(repo),
            sender ?? Substitute.For<INotificationSender>(),
            bookingPort ?? Substitute.For<ITelegramBookingPort>(),
            NoOpConfigProvider());
}
