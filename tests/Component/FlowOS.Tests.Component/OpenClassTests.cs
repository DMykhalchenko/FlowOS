// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Web.Booking;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Payments;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace FlowOS.Tests.Component;

// #13836 (boards Detail, DetailPayOnSite, DetailGateClosed, DetailContactLine, EventStudentCancelled / Ongoing / Past) — the app's sheet of a class not booked yet.
public sealed class OpenClassTests : FlowOSTestContext
{
    // 12:00 in Kyiv.
    private static readonly DateTimeOffset Now = new(2027, 1, 12, 10, 0, 0, TimeSpan.Zero);

    private sealed class StoppedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private readonly IOpenClassClient _client = Substitute.For<IOpenClassClient>();
    private readonly IEventDetailClient _events = Substitute.For<IEventDetailClient>();
    private readonly PlatformActorId _actor = new(Guid.NewGuid());
    private readonly Guid _slot = Guid.NewGuid();
    private readonly List<bool> _booked = [];
    private readonly List<string> _web = [];
    private readonly IDevicePush _push = Substitute.For<IDevicePush>();
    private readonly IBookedClassClient _mine = Substitute.For<IBookedClassClient>();

    public OpenClassTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        var clock = new StoppedClock();
        Services.AddSingleton<TimeProvider>(clock);
        Services.AddSingleton(new StudioTime(new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build(), clock));
        Services.AddSingleton(_client);
        Services.AddSingleton(_events);
        Services.AddSingleton(_push);
        Services.AddSingleton(_mine);
    }

    private OpenClassDto Open(OpenClassAction action = OpenClassAction.Book, OpenClassPayment payment = OpenClassPayment.None, long? price = null) => new(
        _slot, "Vinyasa flow", Now.AddHours(30), Now.AddHours(31), action, SpaceName: "Простір Дихання", HallName: "Зала 1", Address: "вул. Сагайдачного, 12, Київ",
        RoutableAddress: "вул. Сагайдачного, 12, Київ", TeacherName: "Марія Бондар", Capacity: 10, Booked: 4, PriceKopecks: price, Payment: payment, FreeCancelUntilUtc: Now.AddHours(18));

    private void Answer(OpenClassDto? open) => _client.GetAsync(_actor, _slot, Arg.Any<CancellationToken>()).Returns(open);

    private void Register(RegisterOutcome outcome) => _events.RegisterAsync(_slot, _actor, BookingPayTiming.PayAfter, Arg.Any<AttendanceMode?>(), Arg.Any<CancellationToken>()).Returns(outcome);

    private IRenderedComponent<OpenClass> Draw(Func<Exception, bool>? onFailure = null) => Render<OpenClass>(p => p
        .Add(x => x.ActorId, _actor.Value).Add(x => x.SlotId, _slot).Add(x => x.OnFailure, onFailure)
        .Add(x => x.OnBooked, EventCallback.Factory.Create<bool>(this, owed => _booked.Add(owed)))
        .Add(x => x.OnWeb, EventCallback.Factory.Create<string>(this, _web.Add)));

    private DockContext? Dock => Services.GetRequiredService<ShellDockState>().Current;

    private Task Press(IRenderedComponent<OpenClass> cut) => cut.InvokeAsync(() => Assert.Single(Dock!.Keys!).OnClick.InvokeAsync());

    [Fact]
    public void AnOpenClass_SaysWhereAndWho_AndOffersToBook()
    {
        Answer(Open() with { PhoneSeenBySpace = "Простір Дихання", PhoneSeenByTeacher = "Марія Бондар" });

        var text = Draw().Markup;

        foreach (var said in new[] { "Vinyasa flow", "Зала 1", "Сагайдачного", "Марія Бондар", "06:00" })
            Assert.Contains(said, text);
        var key = Assert.Single(Dock!.Keys!);
        Assert.Equal(("Book", DockKeyKind.Primary), (key.Label, key.Kind));
    }

    [Theory]
    [InlineData(OpenClassPayment.Membership, "Covered by your membership")]
    [InlineData(OpenClassPayment.FirstFree, "Trial class")]
    [InlineData(OpenClassPayment.Online, "Pay online")]
    [InlineData(OpenClassPayment.AtThePlace, null)]
    [InlineData(OpenClassPayment.None, null)]
    public void HowItIsPaid_IsOneFact(OpenClassPayment payment, string? said)
    {
        Answer(Open(payment: payment, price: 30000) with { FirstPriceKopecks = payment == OpenClassPayment.FirstFree ? 0 : null });

        Assert.Equal(said, Draw().FindAll("[data-testid=class-pay]").SingleOrDefault()?.TextContent);
    }

    [Theory]
    [InlineData(RegisterOutcome.Booked, OpenClassPayment.None, false)]
    [InlineData(RegisterOutcome.Booked, OpenClassPayment.AtThePlace, true)]
    [InlineData(RegisterOutcome.BookedPaymentDue, OpenClassPayment.Online, true)]
    public async Task ABooking_IsMadeOnce_AndTheHostIsToldWhetherMoneyIsOwed(RegisterOutcome outcome, OpenClassPayment payment, bool owed)
    {
        Answer(Open(payment: payment));
        Register(outcome);

        await Press(Draw());

        await _events.Received(1).RegisterAsync(_slot, _actor, BookingPayTiming.PayAfter, null, Arg.Any<CancellationToken>());
        Assert.Equal([owed], _booked);
        Assert.Empty(_web);
    }

    // #14075 (board OnlineHyb) — a hybrid class asks the hall or online; the hall while it has a seat.
    [Theory]
    [InlineData(4, null, AttendanceMode.InPerson)]
    [InlineData(4, 1, AttendanceMode.Online)]
    [InlineData(10, null, AttendanceMode.Online)]
    [InlineData(10, 0, AttendanceMode.Online)]
    public async Task AHybridClass_IsBookedForTheHallOrOnline(int hallBooked, int? pressed, AttendanceMode booked)
    {
        Answer(Open() with { IsHybrid = true, Booked = hallBooked, MeetingProvider = "Zoom" });
        Register(RegisterOutcome.Booked);
        var cut = Draw();
        if (pressed is { } segment)
            cut.FindAll("[data-testid=attendance-choice] button")[segment].Click();

        var row = cut.Find("[data-testid=attendance-row]").TextContent;
        Assert.Contains(booked == AttendanceMode.Online ? "Zoom" : "Зала 1", row);
        Assert.Contains(hallBooked == 4 ? "6 seats" : "0 seats", cut.Find("[data-testid=attendance-choice]").TextContent);
        await Press(cut);

        await _events.Received(1).RegisterAsync(_slot, _actor, BookingPayTiming.PayAfter, booked, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void AClassThatIsNotHybrid_AsksNothing()
    {
        Answer(Open());

        Assert.Empty(Draw().FindAll("[data-testid=attendance-choice]"));
    }

    [Fact]
    public async Task ARefusal_IsSaid_AndTheClassIsReadAgain()
    {
        _client.GetAsync(_actor, _slot, Arg.Any<CancellationToken>()).Returns(Open(), Open(OpenClassAction.Queue) with { Booked = 10 });
        Register(RegisterOutcome.Failed);
        var cut = Draw();

        await Press(cut);

        Assert.Empty(_booked);
        Assert.Contains("Couldn't book.", System.Net.WebUtility.HtmlDecode(cut.Markup));
        Assert.Equal("Join the waitlist", Assert.Single(Dock!.Keys!).Label);
    }

    // The answer was lost after the last seat was taken: the class reads as full, and its queue is not for the person who is on it.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ALostAnswer_IsTheBookingItMade_AndWithoutOneARefusal(bool made)
    {
        _client.GetAsync(_actor, _slot, Arg.Any<CancellationToken>()).Returns(Open(), Full());
        _events.RegisterAsync(default, default, default, default, default).ThrowsAsyncForAnyArgs(new HttpRequestException("lost"));
        _mine.GetAsync(_actor, _slot, Arg.Any<CancellationToken>()).Returns(new BookedClassDto(Guid.NewGuid(), _slot, "Vinyasa flow", Now.AddHours(30), Now.AddHours(31), Now) { IsCancelled = !made });
        var cut = Draw();

        await Press(cut);

        Assert.Equal(made ? 1 : 0, _booked.Count);
        Assert.Equal(!made, cut.Nodes.Any(n => n.TextContent.Contains("Couldn't book.", StringComparison.Ordinal)));
    }

    // The line stands under the facts, behind the dock of a phone: each refusal is brought into view, the same one pressed again too.
    [Fact]
    public async Task ARefusal_IsBroughtIntoView_EachTime()
    {
        var reveal = JSInterop.SetupModule($"./js/reveal.js?v={FlowOS.Web.AssetVersion.Current}").SetupVoid("reveal", _ => true);
        reveal.SetVoidResult();
        Answer(Open());
        Register(RegisterOutcome.Failed);
        var cut = Draw();
        Assert.Empty(reveal.Invocations);

        await Press(cut);
        cut.WaitForAssertion(() => Assert.Single(reveal.Invocations));
        await Press(cut);
        cut.WaitForAssertion(() => Assert.Equal(2, reveal.Invocations.Count));
    }

    [Fact]
    public async Task ABookingThatIsNotOpenYet_SaysWhen()
    {
        _client.GetAsync(_actor, _slot, Arg.Any<CancellationToken>()).Returns(Open(), Open(OpenClassAction.None) with { OpensAtUtc = Now.AddDays(1) });
        Register(RegisterOutcome.BookingNotOpen);
        var cut = Draw();

        await Press(cut);

        Assert.Contains("The space opens 13 January", cut.Markup);
        Assert.Empty(Dock!.Keys!);
        Assert.Equal("Booking opens 13 January", Dock.Note);
    }

    [Fact]
    public async Task WhatOnlyTheWebDoes_OpensTheClassThere_AndBooksNothing()
    {
        Answer(Open(OpenClassAction.BookOnWeb));
        var cut = Draw();
        Assert.Equal("Book", Assert.Single(Dock!.Keys!).Label);

        await Press(cut);

        Assert.Equal([$"/me/event/{_slot}"], _web);
        await _events.DidNotReceiveWithAnyArgs().RegisterAsync(default, default, default, default, default);
    }

    [Theory]
    [InlineData("cancelled", "Cancelled")]
    [InlineData("past", null)]
    [InlineData("own", null)]
    public void WhereNothingCanBeDone_NoKeyStands(string which, string? said)
    {
        var none = Open(OpenClassAction.None);
        Answer(which switch
        {
            "cancelled" => none with { IsCancelled = true },
            "past" => none with { StartUtc = Now.AddHours(-3), EndUtc = Now.AddHours(-2), OpensAtUtc = Now.AddDays(1) },
            _ => none,
        });

        var cut = Draw();

        Assert.Null(Dock);
        Assert.Contains("Vinyasa flow", cut.Markup);
        if (said is not null)
            Assert.Contains(said, cut.Markup);
    }

    private OpenClassDto Full() => Open(OpenClassAction.Queue, price: 30000) with { Booked = 10 };

    private OpenClassDto Waits() => Full() with { Action = OpenClassAction.Waiting, Payment = OpenClassPayment.AtThePlace, Queue = new OpenClassQueue(Guid.NewGuid(), 2, TelegramConnected: true) };

    private OpenClassDto Held(DateTimeOffset until, OpenClassPayment payment = OpenClassPayment.Membership) =>
        Open(OpenClassAction.TakeSeat, payment, 30000) with { Offer = new OpenClassOffer(Guid.NewGuid(), until) };

    private Task Press(IRenderedComponent<OpenClass> cut, string label) => cut.InvokeAsync(() => Assert.Single(Dock!.Keys!, k => k.Label == label).OnClick.InvokeAsync());

    private static string Said(IRenderedComponent<OpenClass> cut) => System.Net.WebUtility.HtmlDecode(cut.Markup);

    // #14073 (board EventQueue).
    [Fact]
    public async Task AFullClass_IsQueuedFor_AndTheSheetSaysThePlaceAndHowTheOfferComes()
    {
        _client.GetAsync(_actor, _slot, Arg.Any<CancellationToken>()).Returns(Full(), Waits());
        _events.JoinWaitlistAsync(_slot, _actor, Arg.Any<CancellationToken>()).Returns(RegisterOutcome.Waitlisted);
        _push.Read().Returns(FlowOS.Web.Settings.DevicePushState.On);
        var cut = Draw();

        await Press(cut, "Join the waitlist");

        Assert.Contains("You are number 2 in the queue.", Said(cut));
        Assert.Contains("allowed", cut.Find("[data-testid=eqv-push]").TextContent);
        Assert.Contains("connected", cut.Find("[data-testid=eqv-telegram]").TextContent);
        Assert.Contains("300", cut.Find("[data-testid=eqv-pay]").TextContent);
        Assert.Equal("Leave the queue", Assert.Single(Dock!.Keys!).Label);
        Assert.Empty(_web);
    }

    [Fact]
    public async Task AQueueNotJoined_IsSaid_AndAnAnswerThatWasLostShowsThePlace()
    {
        Answer(Full());
        _events.JoinWaitlistAsync(_slot, _actor, Arg.Any<CancellationToken>()).Returns(RegisterOutcome.Failed);
        var cut = Draw();

        await Press(cut, "Join the waitlist");
        Assert.Contains("Couldn't complete that.", Said(cut));
        Assert.Equal("Join the waitlist", Assert.Single(Dock!.Keys!).Label);

        _events.JoinWaitlistAsync(_slot, _actor, Arg.Any<CancellationToken>()).ThrowsAsync(new HttpRequestException("down"));
        Answer(Waits());
        await Press(cut, "Join the waitlist");
        Assert.DoesNotContain("Couldn't complete that.", Said(cut));
        Assert.Contains("You are number 2 in the queue.", Said(cut));
    }

    // A sheet scrolled to its foot kept its scroll, with the place in the queue over the edge.
    [Fact]
    public async Task JoiningTheQueue_BringsTheSheetToItsTop_AndOpeningAQueueDoesNot()
    {
        var top = JSInterop.SetupModule($"./js/reveal.js?v={FlowOS.Web.AssetVersion.Current}").SetupVoid("bringIntoView", _ => true);
        top.SetVoidResult();
        _client.GetAsync(_actor, _slot, Arg.Any<CancellationToken>()).Returns(Full(), Waits());

        await Press(Draw());
        Assert.Single(top.Invocations);

        Draw().Find("[data-testid=eqv]");
        Assert.Single(top.Invocations);
    }

    private sealed class Device : IDeviceReturn
    {
        public event Action? InFront;

        public bool Heard => InFront is not null;

        public void Return() => InFront?.Invoke();
    }

    // The notice «Взяти місце» is pressed over the sheet of the queue: the address is the same, so nothing else reads it anew.
    [Fact]
    public async Task ComingBackToTheApp_ShowsTheSeatOfferedMeanwhile_AndAFailedReadKeepsTheSheet()
    {
        var device = new Device();
        Services.AddSingleton<IDeviceReturn>(device);
        var waits = Waits();
        Answer(waits);
        var cut = Draw();

        _client.GetAsync(_actor, _slot, Arg.Any<CancellationToken>()).ThrowsAsync(new HttpRequestException("down"));
        device.Return();
        cut.Find("[data-testid=eqv]");
        Assert.Equal("Leave the queue", Assert.Single(Dock!.Keys!).Label);

        Answer(Held(Now.AddHours(2)));
        device.Return();
        cut.WaitForAssertion(() => Assert.Contains(Dock!.Keys!, k => k.Label == "Take the seat"));
        Assert.Empty(cut.FindAll("[data-testid=eqv]"));

        await DisposeComponentsAsync();
        Assert.False(device.Heard);
    }

    [Fact]
    public async Task LeavingTheQueue_WaitsForItsToast_AndCanBeTakenBack()
    {
        var waits = Waits();
        Answer(waits);
        var cut = Draw();
        var notices = Services.GetRequiredService<ShellNotices>();

        await Press(cut, "Leave the queue");
        Assert.Null(Dock);
        Assert.DoesNotContain("You are number", Said(cut));
        await _events.DidNotReceiveWithAnyArgs().LeaveMyQueueAsync(default, default, default);

        await cut.InvokeAsync(() => notices.Toast!.Undo!());
        notices.DismissToast(commit: false);
        Assert.Contains("You are number 2", Said(cut));

        await Press(cut, "Leave the queue");
        Answer(Full());
        await notices.Toast!.Commit!();
        await _events.Received(1).LeaveMyQueueAsync(waits.Queue!.EntryId, _actor, Arg.Any<CancellationToken>());
        cut.WaitForAssertion(() => Assert.Equal("Join the waitlist", Assert.Single(Dock!.Keys!).Label));
    }

    [Fact]
    public async Task AQueueNotLeft_IsSaid_AndThePlaceStands_AndAClosedSheetStillSendsIt()
    {
        var waits = Waits();
        Answer(waits);
        _events.LeaveMyQueueAsync(default, default, default).ThrowsAsyncForAnyArgs(new HttpRequestException("down"));
        var cut = Draw();
        var notices = Services.GetRequiredService<ShellNotices>();

        await Press(cut, "Leave the queue");
        await notices.Toast!.Commit!();
        Assert.Equal("Couldn't complete that.", notices.Announcement);
        cut.WaitForAssertion(() => Assert.Contains("You are number 2", Said(cut)));
        notices.DismissToast(commit: false);

        await Press(cut, "Leave the queue");
        var commit = notices.Toast!.Commit!;
        await DisposeComponentsAsync();
        await commit();
        await _events.Received(2).LeaveMyQueueAsync(waits.Queue!.EntryId, _actor, Arg.Any<CancellationToken>());
    }

    // #14073 (board TakeSeat): «до 14:00», the way of paying, and the two keys.
    [Fact]
    public async Task ASeatHeld_IsTakenByBookingIt()
    {
        Answer(Held(Now.AddHours(2)));
        Register(RegisterOutcome.Booked);
        var cut = Draw();

        Assert.Contains("until 14:00", Said(cut));
        Assert.Equal(["Decline", "Take the seat"], Dock!.Keys!.Select(k => k.Label));
        await Press(cut, "Take the seat");

        await _events.Received(1).RegisterAsync(_slot, _actor, BookingPayTiming.PayAfter, null, Arg.Any<CancellationToken>());
        Assert.Equal([false], _booked);
    }

    [Theory]
    [InlineData(-1, "We were holding the seat, but the time ran out.")]
    [InlineData(60, "Couldn't book.")]
    public async Task ASeatNotTaken_SaysWhetherTheTimeRanOut(int minutesLeft, string said)
    {
        _client.GetAsync(_actor, _slot, Arg.Any<CancellationToken>()).Returns(Held(Now.AddMinutes(minutesLeft)), Full());
        Register(RegisterOutcome.Failed);
        var cut = Draw();

        await Press(cut, "Take the seat");

        Assert.Contains(said, Said(cut));
        Assert.Equal("Join the waitlist", Assert.Single(Dock!.Keys!).Label);
    }

    [Fact]
    public async Task ASeat_IsDeclined_AndAFailureIsSaidWhileItIsStillHeld()
    {
        var held = Held(Now.AddHours(2));
        Answer(held);
        _events.DeclineMyOfferAsync(default, default, default, default).ThrowsAsyncForAnyArgs(new HttpRequestException("down"));
        var cut = Draw();
        await Press(cut, "Decline");
        Assert.Contains("Could not decline the seat. Try again.", Said(cut));

        Answer(Full());
        await Press(cut, "Decline");
        await _events.Received(2).DeclineMyOfferAsync(_slot, held.Offer!.EntryId, _actor, Arg.Any<CancellationToken>());
        Assert.DoesNotContain("Could not decline", Said(cut));
        Assert.Equal("Join the waitlist", Assert.Single(Dock!.Keys!).Label);
    }

    [Fact]
    public async Task ASessionThatEnded_IsTheHostsToSay_ForTheQueueAndTheSeat()
    {
        var ended = new HttpRequestException("signed out");
        _events.JoinWaitlistAsync(default, default, default).ThrowsAsyncForAnyArgs(ended);
        _events.DeclineMyOfferAsync(default, default, default, default).ThrowsAsyncForAnyArgs(ended);
        var told = 0;
        Answer(Full());
        var cut = Draw(_ => ++told > 0);
        await Press(cut, "Join the waitlist");
        Assert.Equal(1, told);

        Answer(Held(Now.AddHours(2)));
        await DisposeComponentsAsync();
        await Press(Draw(_ => ++told > 0), "Decline");
        Assert.Equal(2, told);
    }

    // As on the web: the hall while it has a seat, otherwise online.
    [Theory]
    [InlineData(4, AttendanceMode.InPerson)]
    [InlineData(10, AttendanceMode.Online)]
    public async Task ASeatOfAHybridClass_IsTakenInTheHallWhileItHasOne(int hallBooked, AttendanceMode taken)
    {
        Answer(Held(Now.AddHours(2)) with { IsHybrid = true, Booked = hallBooked });
        Register(RegisterOutcome.Booked);

        await Press(Draw(), "Take the seat");

        Assert.Empty(_web);
        await _events.Received(1).RegisterAsync(_slot, _actor, BookingPayTiming.PayAfter, taken, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void NoSuchClass_IsSaid_AndAFailedReadOffersARetry()
    {
        Answer(null);
        Draw().Find("[data-testid=class-none]");

        _client.GetAsync(_actor, _slot, Arg.Any<CancellationToken>()).ThrowsAsync(new HttpRequestException("no network"));
        var cut = Draw();
        Assert.Single(cut.FindAll("[role=alert]"));
        Assert.Contains("Failed to load the event.", cut.Find("[role=alert]").TextContent);   // #14028
        Assert.Null(Dock);

        Answer(Open());
        cut.Find(".fer-retry").Click();
        cut.WaitForAssertion(() => Assert.Contains("Vinyasa flow", cut.Markup));
    }

    [Fact]
    public async Task AFailureTheHostAnswers_DrawsNoError()
    {
        Answer(Open());
        _events.RegisterAsync(_slot, _actor, BookingPayTiming.PayAfter, null, Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("signed out"));
        Exception? seen = null;
        var cut = Draw(e => { seen = e; return true; });

        await Press(cut);

        Assert.Equal("signed out", seen?.Message);
        Assert.DoesNotContain("Couldn", cut.Markup);
    }
}
