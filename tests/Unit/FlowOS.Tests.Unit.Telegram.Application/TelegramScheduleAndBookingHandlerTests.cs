using FlowOS.BuildingBlocks.Domain.Platform;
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
        var actorId = new PlatformActorId(Guid.NewGuid());
        await bind.HandleAsync(new BindTelegramIdentityCommand(Tenant, UserId, ChatId, actorId, null, null), CancellationToken.None);

        var slotId = Guid.NewGuid();
        var bookingPort = Substitute.For<ITelegramBookingPort>();
        bookingPort.RequestBookingAsync(Tenant, actorId, slotId, Arg.Any<CancellationToken>())
            .Returns(new TelegramBookingResult(TelegramBookingOutcome.Confirmed, Guid.NewGuid()));

        var sender = Substitute.For<INotificationSender>();
        var h = BuildCreateBookingHandler(repo, sender, bookingPort);

        await h.HandleAsync(Tenant, new TelegramUpdate(1, "callback_query", null, UserId, ChatId, "cbq", $"booking:create:{slotId}"), CancellationToken.None);

        await sender.Received(1).SendAsync(
            Tenant, ChatId, TelegramTemplateKeys.BookingConfirmed, Arg.Any<string>(), Arg.Any<CancellationToken>(),
            Arg.Any<IReadOnlyDictionary<string, string>?>(), Arg.Is<IReadOnlyList<TelegramButton>?>(b => b != null && b.Count == 1));
    }

    // #6336 — a booking the studio's policy routes to a checkout gets the link IN the booking reply,
    // worded by the policy: prepay for Required, a choice for Optional.
    [Theory]
    [InlineData(true, TelegramTemplateKeys.BookingPaymentRequired)]
    [InlineData(false, TelegramTemplateKeys.BookingPaymentOffered)]
    public async Task CreateBookingHandler_PaymentOwed_SendsTheCheckoutLinkWithTheConfirmation(bool required, string expectedKey)
    {
        var repo = new FakeTelegramBindingRepository();
        var bind = new BindTelegramIdentityHandler(repo);
        var actorId = new PlatformActorId(Guid.NewGuid());
        await bind.HandleAsync(new BindTelegramIdentityCommand(Tenant, UserId, ChatId, actorId, null, null), CancellationToken.None);

        const string checkoutUrl = "https://pay.example/checkout/abc";
        var slotId = Guid.NewGuid();
        var bookingPort = Substitute.For<ITelegramBookingPort>();
        bookingPort.RequestBookingAsync(Tenant, actorId, slotId, Arg.Any<CancellationToken>())
            .Returns(new TelegramBookingResult(TelegramBookingOutcome.Confirmed, Guid.NewGuid(), new TelegramBookingPayment(checkoutUrl, required)));

        var sender = Substitute.For<INotificationSender>();
        var h = BuildCreateBookingHandler(repo, sender, bookingPort);

        await h.HandleAsync(Tenant, new TelegramUpdate(1, "callback_query", null, UserId, ChatId, "cbq", $"booking:create:{slotId}"), CancellationToken.None);

        await sender.Received(1).SendAsync(
            Tenant, ChatId, expectedKey, Arg.Any<string>(), Arg.Any<CancellationToken>(),
            Arg.Is<IReadOnlyDictionary<string, string>>(p => p["PayUrl"] == checkoutUrl));
        await sender.DidNotReceive().SendAsync(
            Tenant, ChatId, TelegramTemplateKeys.BookingConfirmed, Arg.Any<string>(), Arg.Any<CancellationToken>(),
            Arg.Any<IReadOnlyDictionary<string, string>?>());
    }

    // ─── Class full ───────────────────────────────────────────────────────────

    [Fact]
    public async Task CreateBookingHandler_ClassFull_SendsClassFull()
    {
        var repo = new FakeTelegramBindingRepository();
        var bind = new BindTelegramIdentityHandler(repo);
        var actorId = new PlatformActorId(Guid.NewGuid());
        await bind.HandleAsync(new BindTelegramIdentityCommand(Tenant, UserId, ChatId, actorId, null, null), CancellationToken.None);

        var slotId = Guid.NewGuid();
        var bookingPort = Substitute.For<ITelegramBookingPort>();
        bookingPort.RequestBookingAsync(Tenant, actorId, slotId, Arg.Any<CancellationToken>())
            .Returns(new TelegramBookingResult(TelegramBookingOutcome.ClassFull));

        var sender = Substitute.For<INotificationSender>();
        var h = BuildCreateBookingHandler(repo, sender, bookingPort);

        await h.HandleAsync(Tenant, new TelegramUpdate(1, "callback_query", null, UserId, ChatId, "cbq", $"booking:create:{slotId}"), CancellationToken.None);

        await sender.Received(1).SendAsync(Tenant, ChatId, TelegramTemplateKeys.BookingClassFull, Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    // ─── Cancellation window closed ───────────────────────────────────────────

    [Fact]
    public async Task CancelBookingHandler_ClassStarted_SendsCancellationClosed()
    {
        var repo = new FakeTelegramBindingRepository();
        var bind = new BindTelegramIdentityHandler(repo);
        var actorId = new PlatformActorId(Guid.NewGuid());
        await bind.HandleAsync(new BindTelegramIdentityCommand(Tenant, UserId, ChatId, actorId, null, null), CancellationToken.None);

        var bookingId = Guid.NewGuid();
        var bookingPort = Substitute.For<ITelegramBookingPort>();
        bookingPort.CancelBookingAsync(Tenant, actorId, bookingId, Arg.Any<CancellationToken>())
            .Returns(new TelegramBookingResult(TelegramBookingOutcome.ClassStarted));

        var sender = Substitute.For<INotificationSender>();
        var h = BuildCancelBookingHandler(repo, sender, bookingPort);

        await h.HandleAsync(Tenant, new TelegramUpdate(1, "callback_query", null, UserId, ChatId, "cbq", $"booking:cancel_yes:{bookingId}"), CancellationToken.None);

        await sender.Received(1).SendAsync(Tenant, ChatId, TelegramTemplateKeys.BookingCancellationClosed, Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CancelBookingHandler_CancelledWithoutRefund_SaysThePaymentIsKept()
    {
        var repo = new FakeTelegramBindingRepository();
        var bind = new BindTelegramIdentityHandler(repo);
        var actorId = new PlatformActorId(Guid.NewGuid());
        await bind.HandleAsync(new BindTelegramIdentityCommand(Tenant, UserId, ChatId, actorId, null, null), CancellationToken.None);

        var bookingId = Guid.NewGuid();
        var bookingPort = Substitute.For<ITelegramBookingPort>();
        bookingPort.CancelBookingAsync(Tenant, actorId, bookingId, Arg.Any<CancellationToken>())
            .Returns(new TelegramBookingResult(TelegramBookingOutcome.CancelledWithoutRefund));

        var sender = Substitute.For<INotificationSender>();
        var h = BuildCancelBookingHandler(repo, sender, bookingPort);

        await h.HandleAsync(Tenant, new TelegramUpdate(1, "callback_query", null, UserId, ChatId, "cbq", $"booking:cancel_yes:{bookingId}"), CancellationToken.None);

        await sender.Received(1).SendAsync(Tenant, ChatId, TelegramTemplateKeys.BookingCancelledWithoutRefund, Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CancelBookingHandler_MovedLate_NamesTheMove()
    {
        var repo = new FakeTelegramBindingRepository();
        var bind = new BindTelegramIdentityHandler(repo);
        var actorId = new PlatformActorId(Guid.NewGuid());
        await bind.HandleAsync(new BindTelegramIdentityCommand(Tenant, UserId, ChatId, actorId, null, null), CancellationToken.None);

        var bookingId = Guid.NewGuid();
        var bookingPort = Substitute.For<ITelegramBookingPort>();
        bookingPort.CancelBookingAsync(Tenant, actorId, bookingId, Arg.Any<CancellationToken>())
            .Returns(new TelegramBookingResult(TelegramBookingOutcome.CancelledMovedLate));

        var sender = Substitute.For<INotificationSender>();
        var h = BuildCancelBookingHandler(repo, sender, bookingPort);

        await h.HandleAsync(Tenant, new TelegramUpdate(1, "callback_query", null, UserId, ChatId, "cbq", $"booking:cancel_yes:{bookingId}"), CancellationToken.None);

        await sender.Received(1).SendAsync(Tenant, ChatId, TelegramTemplateKeys.BookingCancelledMovedLate, Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    private static TelegramUpdate ACancelCallback(string data) => new(1, "callback_query", null, UserId, ChatId, "cbq", data);

    private static async Task<PlatformActorId> BindAnActor(FakeTelegramBindingRepository repo)
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        await new BindTelegramIdentityHandler(repo).HandleAsync(
            new BindTelegramIdentityCommand(Tenant, UserId, ChatId, actorId, null, null), CancellationToken.None);
        return actorId;
    }

    // DEC-338 / D42-T1 (#7627) — the first tap only asks «Точно?»; nothing is cancelled until the second one.
    [Fact]
    public async Task CancelBookingHandler_TheFirstTap_AsksForConfirmation_WithTwoButtons_AndCancelsNothing()
    {
        var repo = new FakeTelegramBindingRepository();
        await BindAnActor(repo);
        var bookingId = Guid.NewGuid();
        var bookingPort = Substitute.For<ITelegramBookingPort>();
        var sender = Substitute.For<INotificationSender>();
        var h = BuildCancelBookingHandler(repo, sender, bookingPort);

        await h.HandleAsync(Tenant, ACancelCallback($"booking:cancel:{bookingId}"), CancellationToken.None);

        await bookingPort.DidNotReceiveWithAnyArgs().CancelBookingAsync(default, default, default, default);
        var call = Assert.Single(sender.ReceivedCalls());
        var args = call.GetArguments();
        Assert.Equal(TelegramTemplateKeys.BookingCancelConfirm, args[2]);
        var buttons = Assert.IsAssignableFrom<IReadOnlyList<TelegramButton>>(args[6]);
        Assert.Equal([$"booking:cancel_yes:{bookingId}", $"booking:cancel_no:{bookingId}"], buttons.Select(b => b.CallbackData));
        Assert.Equal([TelegramTemplateKeys.ButtonYesCancel, TelegramTemplateKeys.ButtonNo], buttons.Select(b => b.LabelKey));
    }

    [Fact]
    public async Task CancelBookingHandler_No_KeepsTheBooking_AndCancelsNothing()
    {
        var repo = new FakeTelegramBindingRepository();
        await BindAnActor(repo);
        var bookingPort = Substitute.For<ITelegramBookingPort>();
        var sender = Substitute.For<INotificationSender>();
        var h = BuildCancelBookingHandler(repo, sender, bookingPort);

        await h.HandleAsync(Tenant, ACancelCallback($"booking:cancel_no:{Guid.NewGuid()}"), CancellationToken.None);

        await bookingPort.DidNotReceiveWithAnyArgs().CancelBookingAsync(default, default, default, default);
        await sender.Received(1).SendAsync(Tenant, ChatId, TelegramTemplateKeys.BookingCancelKept, Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("booking:cancel:")]
    [InlineData("booking:cancel_yes:")]
    [InlineData("booking:cancel_no:")]
    public async Task CancelBookingHandler_AnUnboundSender_IsRefused_AtEveryStep(string prefix)
    {
        var repo = new FakeTelegramBindingRepository();
        var bookingPort = Substitute.For<ITelegramBookingPort>();
        var sender = Substitute.For<INotificationSender>();
        var h = BuildCancelBookingHandler(repo, sender, bookingPort);

        await h.HandleAsync(Tenant, ACancelCallback($"{prefix}{Guid.NewGuid()}"), CancellationToken.None);

        await bookingPort.DidNotReceiveWithAnyArgs().CancelBookingAsync(default, default, default, default);
        await sender.Received(1).SendAsync(Tenant, ChatId, TelegramTemplateKeys.ErrorBindingRequired, Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("booking:cancel:x")]
    [InlineData("booking:cancel_yes:x")]
    [InlineData("booking:cancel_no:x")]
    public async Task CancelBookingHandler_AnIdThatIsNotAGuid_DoesNothing(string data)
    {
        var repo = new FakeTelegramBindingRepository();
        await BindAnActor(repo);
        var bookingPort = Substitute.For<ITelegramBookingPort>();
        var sender = Substitute.For<INotificationSender>();
        var h = BuildCancelBookingHandler(repo, sender, bookingPort);

        await h.HandleAsync(Tenant, ACancelCallback(data), CancellationToken.None);

        await bookingPort.DidNotReceiveWithAnyArgs().CancelBookingAsync(default, default, default, default);
        Assert.Empty(sender.ReceivedCalls());
    }

    [Fact]
    public void CancelBookingHandler_CanHandle_TheTwoNewCallbacks_AndTheCreateHandlerDoesNot()
    {
        var cancel = BuildCancelBookingHandler(new FakeTelegramBindingRepository(), null, null);
        var create = BuildCreateBookingHandler(new FakeTelegramBindingRepository(), null, null);

        Assert.True(cancel.CanHandle(ACancelCallback("booking:cancel_yes:abc")));
        Assert.True(cancel.CanHandle(ACancelCallback("booking:cancel_no:abc")));
        Assert.False(create.CanHandle(ACancelCallback("booking:cancel_yes:abc")));
        Assert.False(cancel.CanHandle(ACancelCallback("booking:create:abc")));
    }

    // The confirmed booking offers its own cancel; a payment reply (it carries the pay link) does not.
    [Fact]
    public async Task CreateBookingHandler_AConfirmedBooking_OffersItsCancelButton()
    {
        var repo = new FakeTelegramBindingRepository();
        var actorId = await BindAnActor(repo);
        var slotId = Guid.NewGuid();
        var bookingId = Guid.NewGuid();
        var bookingPort = Substitute.For<ITelegramBookingPort>();
        bookingPort.RequestBookingAsync(Tenant, actorId, slotId, Arg.Any<CancellationToken>())
            .Returns(new TelegramBookingResult(TelegramBookingOutcome.Confirmed, bookingId));
        var sender = Substitute.For<INotificationSender>();
        var h = BuildCreateBookingHandler(repo, sender, bookingPort);

        await h.HandleAsync(Tenant, ACancelCallback($"booking:create:{slotId}"), CancellationToken.None);

        var args = Assert.Single(sender.ReceivedCalls()).GetArguments();
        Assert.Equal(TelegramTemplateKeys.BookingConfirmed, args[2]);
        var button = Assert.Single(Assert.IsAssignableFrom<IReadOnlyList<TelegramButton>>(args[6]));
        Assert.Equal($"booking:cancel:{bookingId}", button.CallbackData);
        Assert.Equal(TelegramTemplateKeys.ButtonCancelBooking, button.LabelKey);
    }

    [Fact]
    public async Task CreateBookingHandler_AClassThatIsFull_OffersNoButton()
    {
        var repo = new FakeTelegramBindingRepository();
        var actorId = await BindAnActor(repo);
        var slotId = Guid.NewGuid();
        var bookingPort = Substitute.For<ITelegramBookingPort>();
        bookingPort.RequestBookingAsync(Tenant, actorId, slotId, Arg.Any<CancellationToken>())
            .Returns(new TelegramBookingResult(TelegramBookingOutcome.ClassFull));
        var sender = Substitute.For<INotificationSender>();
        var h = BuildCreateBookingHandler(repo, sender, bookingPort);

        await h.HandleAsync(Tenant, ACancelCallback($"booking:create:{slotId}"), CancellationToken.None);

        var args = Assert.Single(sender.ReceivedCalls()).GetArguments();
        Assert.Null(args[6]);
    }

    // ─── «Взяти місце» (DEC-338, #7627) ───────────────────────────────────────

    private static TelegramTakeSeatHandler BuildTakeSeatHandler(FakeTelegramBindingRepository repo, INotificationSender sender, ITelegramBookingPort port) =>
        new(new GetTelegramIdentityBindingHandler(repo), new UpdateLastSeenHandler(repo), sender, port);

    [Fact]
    public async Task TakeSeatHandler_TheOwnPromotedEntry_SaysTheSeatIsTaken()
    {
        var repo = new FakeTelegramBindingRepository();
        var actorId = await BindAnActor(repo);
        var entryId = Guid.NewGuid();
        var port = Substitute.For<ITelegramBookingPort>();
        port.AcceptPromotionAsync(Tenant, actorId, entryId, Arg.Any<CancellationToken>()).Returns(new TelegramBookingResult(TelegramBookingOutcome.PromotionAccepted));
        var sender = Substitute.For<INotificationSender>();

        await BuildTakeSeatHandler(repo, sender, port).HandleAsync(Tenant, ACancelCallback($"waitlist:take:{entryId}"), CancellationToken.None);

        await sender.Received(1).SendAsync(Tenant, ChatId, TelegramTemplateKeys.WaitlistSeatTaken, Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(TelegramBookingOutcome.PromotionGone)]
    [InlineData(TelegramBookingOutcome.NotFound)]
    [InlineData(TelegramBookingOutcome.Refused)]
    public async Task TakeSeatHandler_AnythingButAnAcceptance_SaysTheOfferIsGone(TelegramBookingOutcome outcome)
    {
        var repo = new FakeTelegramBindingRepository();
        await BindAnActor(repo);
        var port = Substitute.For<ITelegramBookingPort>();
        port.AcceptPromotionAsync(default, default, default, default).ReturnsForAnyArgs(new TelegramBookingResult(outcome));
        var sender = Substitute.For<INotificationSender>();

        await BuildTakeSeatHandler(repo, sender, port).HandleAsync(Tenant, ACancelCallback($"waitlist:take:{Guid.NewGuid()}"), CancellationToken.None);

        await sender.Received(1).SendAsync(Tenant, ChatId, TelegramTemplateKeys.WaitlistOfferGone, Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task TakeSeatHandler_AnUnboundSender_IsRefused_AndNothingIsAccepted()
    {
        var port = Substitute.For<ITelegramBookingPort>();
        var sender = Substitute.For<INotificationSender>();

        await BuildTakeSeatHandler(new FakeTelegramBindingRepository(), sender, port).HandleAsync(Tenant, ACancelCallback($"waitlist:take:{Guid.NewGuid()}"), CancellationToken.None);

        await port.DidNotReceiveWithAnyArgs().AcceptPromotionAsync(default, default, default, default);
        await sender.Received(1).SendAsync(Tenant, ChatId, TelegramTemplateKeys.ErrorBindingRequired, Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task TakeSeatHandler_AnIdThatIsNotAGuid_DoesNothing()
    {
        var repo = new FakeTelegramBindingRepository();
        await BindAnActor(repo);
        var sender = Substitute.For<INotificationSender>();

        await BuildTakeSeatHandler(repo, sender, Substitute.For<ITelegramBookingPort>()).HandleAsync(Tenant, ACancelCallback("waitlist:take:x"), CancellationToken.None);

        Assert.Empty(sender.ReceivedCalls());
    }

    [Fact]
    public void TakeSeatHandler_CanHandle_OnlyItsOwnCallback()
    {
        var h = BuildTakeSeatHandler(new FakeTelegramBindingRepository(), Substitute.For<INotificationSender>(), Substitute.For<ITelegramBookingPort>());

        Assert.True(h.CanHandle(ACancelCallback("waitlist:take:abc")));
        Assert.False(h.CanHandle(ACancelCallback("booking:cancel:abc")));
    }

    // ─── Helpers ──────────────────────────────────────────────────────────────

    private static TelegramGetScheduleHandler BuildScheduleHandler(FakeTelegramBindingRepository repo, INotificationSender? sender)
    {
        var schedulePort = Substitute.For<ITelegramSchedulePort>();
        schedulePort.GetUpcomingSlotsAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(Array.Empty<TelegramSlotDto>());
        return new TelegramGetScheduleHandler(
            new GetTelegramIdentityBindingHandler(repo),
            new UpdateLastSeenHandler(repo),
            sender ?? Substitute.For<INotificationSender>(),
            schedulePort);
    }

    private static TelegramCreateBookingHandler BuildCreateBookingHandler(
        FakeTelegramBindingRepository repo, INotificationSender? sender, ITelegramBookingPort? bookingPort) =>
        new(new GetTelegramIdentityBindingHandler(repo),
            new UpdateLastSeenHandler(repo),
            sender ?? Substitute.For<INotificationSender>(),
            bookingPort ?? Substitute.For<ITelegramBookingPort>());

    private static TelegramCancelBookingHandler BuildCancelBookingHandler(
        FakeTelegramBindingRepository repo, INotificationSender? sender, ITelegramBookingPort? bookingPort) =>
        new(new GetTelegramIdentityBindingHandler(repo),
            new UpdateLastSeenHandler(repo),
            sender ?? Substitute.For<INotificationSender>(),
            bookingPort ?? Substitute.For<ITelegramBookingPort>());

    private static TelegramGetUpcomingBookingsHandler BuildUpcomingBookingsHandler(
        FakeTelegramBindingRepository repo, INotificationSender? sender, ITelegramBookingPort? bookingPort) =>
        new(new GetTelegramIdentityBindingHandler(repo),
            new UpdateLastSeenHandler(repo),
            sender ?? Substitute.For<INotificationSender>(),
            bookingPort ?? Substitute.For<ITelegramBookingPort>());
}
