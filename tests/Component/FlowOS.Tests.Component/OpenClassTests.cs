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

    public OpenClassTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        var clock = new StoppedClock();
        Services.AddSingleton<TimeProvider>(clock);
        Services.AddSingleton(new StudioTime(new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build(), clock));
        Services.AddSingleton(_client);
        Services.AddSingleton(_events);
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
        _client.GetAsync(_actor, _slot, Arg.Any<CancellationToken>()).Returns(Open(), Open(OpenClassAction.QueueOnWeb) with { Booked = 10 });
        Register(RegisterOutcome.Failed);
        var cut = Draw();

        await Press(cut);

        Assert.Empty(_booked);
        Assert.Contains("Couldn't book.", System.Net.WebUtility.HtmlDecode(cut.Markup));
        Assert.Equal("Join the waitlist", Assert.Single(Dock!.Keys!).Label);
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

    [Theory]
    [InlineData(OpenClassAction.BookOnWeb, "Book")]
    [InlineData(OpenClassAction.QueueOnWeb, "Join the waitlist")]
    public async Task WhatOnlyTheWebDoes_OpensTheClassThere_AndBooksNothing(OpenClassAction action, string label)
    {
        Answer(Open(action));
        var cut = Draw();
        Assert.Equal(label, Assert.Single(Dock!.Keys!).Label);

        await Press(cut);

        Assert.Equal([$"/me/event/{_slot}"], _web);
        await _events.DidNotReceiveWithAnyArgs().RegisterAsync(default, default, default, default, default);
    }

    [Theory]
    [InlineData("cancelled", "Cancelled")]
    [InlineData("waiting", "You are in the queue")]
    [InlineData("past", null)]
    [InlineData("own", null)]
    public void WhereNothingCanBeDone_NoKeyStands(string which, string? said)
    {
        var none = Open(OpenClassAction.None);
        Answer(which switch
        {
            "cancelled" => none with { IsCancelled = true },
            "waiting" => none with { Action = OpenClassAction.Waiting },
            "past" => none with { StartUtc = Now.AddHours(-3), EndUtc = Now.AddHours(-2), OpensAtUtc = Now.AddDays(1) },
            _ => none,
        });

        var cut = Draw();

        Assert.Null(Dock);
        Assert.Contains("Vinyasa flow", cut.Markup);
        if (said is not null)
            Assert.Contains(said, cut.Markup);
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
