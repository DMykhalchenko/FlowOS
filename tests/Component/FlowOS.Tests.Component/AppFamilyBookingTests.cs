// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Web.Booking;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Memberships;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace FlowOS.Tests.Component;

// #14075, DEC-451 (boards MembershipBookWho, EventStudentBookedFamily, EventStudentChildBooked) — the owner of a shared membership in the app: who is booked, who is on the class, a child's cancellation.
public sealed class AppFamilyBookingTests : FlowOSTestContext
{
    // 12:00 in Kyiv.
    private static readonly DateTimeOffset Now = new(2027, 1, 12, 10, 0, 0, TimeSpan.Zero);

    private sealed class StoppedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private readonly IBookedClassClient _booked = Substitute.For<IBookedClassClient>();
    private readonly IOpenClassClient _classes = Substitute.For<IOpenClassClient>();
    private readonly IEventDetailClient _events = Substitute.For<IEventDetailClient>();
    private readonly IFamilyBookingClient _families = Substitute.For<IFamilyBookingClient>();
    private readonly PlatformActorId _actor = new(Guid.NewGuid());
    private readonly Guid _slot = Guid.NewGuid();
    private readonly Guid _child = Guid.NewGuid();
    private readonly Guid _childBooking = Guid.NewGuid();
    private readonly List<bool> _owed = [];

    public AppFamilyBookingTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        var clock = new StoppedClock();
        Services.AddSingleton<TimeProvider>(clock);
        Services.AddSingleton(new StudioTime(new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build(), clock));
        Services.AddSingleton(_booked);
        Services.AddSingleton(_classes);
        Services.AddSingleton(_events);
        Services.AddSingleton(_families);
        _classes.GetAsync(_actor, _slot, Arg.Any<CancellationToken>()).Returns(new OpenClassDto(
            _slot, "Vinyasa flow", Now.AddHours(30), Now.AddHours(31), OpenClassAction.Book, SpaceName: "Простір Дихання", HallName: "Зала 1", Capacity: 10, Booked: 4));
        _events.RegisterAsync(default, default, default, default, default).ReturnsForAnyArgs(RegisterOutcome.Booked);
    }

    private FamilyBooking Family(bool childBooked) => new("Сімейний", 5, 8, false, true, [new FamilyChild(_child, "Марко", childBooked ? _childBooking : null)], CanBook: true);

    private void Answer(bool childBooked) => _families.GetAsync(_slot, _actor, Arg.Any<CancellationToken>()).Returns(Family(childBooked));

    // The pages of the app put the not-booked sheet inside the booked one.
    private IRenderedComponent<BookedClass> Draw() => Render<BookedClass>(p => p
        .Add(x => x.ActorId, _actor.Value).Add(x => x.SlotId, _slot)
        .Add(x => x.NotBooked, builder =>
        {
            builder.OpenComponent<OpenClass>(0);
            builder.AddAttribute(1, nameof(OpenClass.ActorId), _actor.Value);
            builder.AddAttribute(2, nameof(OpenClass.SlotId), _slot);
            builder.AddAttribute(3, nameof(OpenClass.OnBooked), EventCallback.Factory.Create<bool>(this, _owed.Add));
            builder.CloseComponent();
        }));

    private DockContext? Dock => Services.GetRequiredService<ShellDockState>().Current;

    private Task Press(IRenderedComponent<BookedClass> cut) => cut.InvokeAsync(() => Assert.Single(Dock!.Keys!).OnClick.InvokeAsync());

    private static void Confirm(IRenderedComponent<BookedClass> cut) => cut.Find("[data-testid=family-book] button").Click();

    [Fact]
    public async Task ThePress_AsksWhoIsBooked_AndBooksTheChildAndTheOwner()
    {
        Answer(childBooked: false);
        _families.BookAsync(default, default, default!, default).ReturnsForAnyArgs(1);
        var cut = Draw();

        await Press(cut);

        Assert.Single(cut.FindAll("[data-testid=family-sheet]"));
        Assert.Null(Dock);   // the sheet's own key books
        await _events.DidNotReceiveWithAnyArgs().RegisterAsync(default, default, default, default, default);
        Confirm(cut);

        await _families.Received(1).BookAsync(_slot, _actor, Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.Single() == _child), Arg.Any<CancellationToken>());
        await _events.Received(1).RegisterAsync(_slot, _actor, BookingPayTiming.PayAfter, Arg.Any<AttendanceMode?>(), Arg.Any<CancellationToken>());
        cut.WaitForAssertion(() => Assert.Equal([false], _owed));
        Assert.Empty(cut.FindAll("[data-testid=family-sheet]"));
    }

    [Fact]
    public async Task TheChildAlone_IsBooked_AndTheOwnerIsNot()
    {
        _families.GetAsync(_slot, _actor, Arg.Any<CancellationToken>()).Returns(Family(false), Family(true));
        _families.BookAsync(default, default, default!, default).ReturnsForAnyArgs(1);
        var cut = Draw();

        await Press(cut);
        cut.Find("[data-testid=family-pick-self] input").Change(false);
        Confirm(cut);

        await _events.DidNotReceiveWithAnyArgs().RegisterAsync(default, default, default, default, default);
        // board EventStudentChildBooked: the head names the child, the owner's «Book» stands in the list, no key in the dock.
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=family-cancel]")));
        Assert.Contains("Марко", cut.Markup);
        Assert.Single(cut.FindAll("[data-testid=family-add]"));
        Assert.Null(Dock);
    }

    // With only the child on a hybrid class, the owner's own booking is still open: it asks the hall or online, and sends what was picked.
    [Fact]
    public async Task WithTheChildOnAHybridClass_TheOwnerStillPicksOnline()
    {
        Answer(childBooked: true);
        _classes.GetAsync(_actor, _slot, Arg.Any<CancellationToken>()).Returns(new OpenClassDto(
            _slot, "Vinyasa flow", Now.AddHours(30), Now.AddHours(31), OpenClassAction.Book, Capacity: 10, Booked: 4, IsHybrid: true, HallName: "Зала 1", MeetingProvider: "Zoom"));
        var cut = Draw();

        cut.FindAll("[data-testid=attendance-choice] button")[1].Click();
        cut.Find("[data-testid=family-add] button").Click();
        cut.Find("[data-testid=family-pick-self] input").Change(true);
        Confirm(cut);

        await _events.Received(1).RegisterAsync(_slot, _actor, BookingPayTiming.PayAfter, AttendanceMode.Online, Arg.Any<CancellationToken>());
        await _families.DidNotReceiveWithAnyArgs().BookAsync(default, default, default!, default);
    }

    [Fact]
    public async Task AChildWhoCouldNotBeBooked_IsSaid()
    {
        Answer(childBooked: false);
        _families.BookAsync(default, default, default!, default).ReturnsForAnyArgs(0);
        var cut = Draw();

        await Press(cut);
        Confirm(cut);

        // The line is after the sheet, so it is the one that brings itself into view.
        cut.WaitForAssertion(() => Assert.Contains(cut.FindComponents<FlowRevealedMessage>(), m => m.Instance.Text == "Not everyone could be booked."));
    }

    [Fact]
    public async Task ABookingWhoseAnswerIsLost_IsNotCalledAFailure()
    {
        _families.GetAsync(_slot, _actor, Arg.Any<CancellationToken>()).Returns(Family(false), Family(true));
        _families.BookAsync(default, default, default!, default).ThrowsAsyncForAnyArgs(new HttpRequestException("no answer"));
        var cut = Draw();

        await Press(cut);
        cut.Find("[data-testid=family-pick-self] input").Change(false);
        Confirm(cut);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=family-cancel]")));
        Assert.Empty(cut.FindAll("[data-testid=family-notice]"));
    }

    [Fact]
    public async Task ACancellationWhoseAnswerIsLost_IsDone_NotFailedForEver()
    {
        _families.GetAsync(_slot, _actor, Arg.Any<CancellationToken>()).Returns(Family(true), Family(false));
        _families.CancelAsync(default, default, default, default).ThrowsAsyncForAnyArgs(new HttpRequestException("no answer"));
        var cut = Draw();

        cut.Find("[data-testid=family-cancel] button").Click();
        await cut.InvokeAsync(() => cut.FindComponent<FlowConfirmStep>().Instance.OnConfirm.Invoke());

        cut.WaitForAssertion(() => Assert.Empty(cut.FindComponents<FlowConfirmStep>()));
        Assert.Empty(cut.FindAll("[data-testid=family-cancel]"));
    }

    [Fact]
    public void ABookedOwner_SeesWhoElseIsOn_AndCanAddTheChild()
    {
        _booked.GetAsync(_actor, _slot, Arg.Any<CancellationToken>()).Returns(new BookedClassDto(
            Guid.NewGuid(), _slot, "Vinyasa flow", Now.AddHours(30), Now.AddHours(31), Now.AddHours(18), Capacity: 10, Booked: 5));
        Answer(childBooked: false);
        var cut = Draw();

        Assert.Single(cut.FindAll("[data-testid=family-row-self]"));
        cut.Find("[data-testid=family-add] button").Click();

        var sheet = cut.Find("[data-testid=family-sheet]");
        Assert.NotNull(sheet.QuerySelector("[data-testid=family-pick-self] input[disabled]"));
        Assert.Null(Dock);
    }

    // #14109 — a child sits in the hall: the online bookings of a hybrid class do not close the list, a full hall does.
    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 0)]
    public void ABookedOwner_AddsTheChildOnlyWhileASeatIsLeftForAnother(bool noSeatLeft, int keys)
    {
        _booked.GetAsync(_actor, _slot, Arg.Any<CancellationToken>()).Returns(new BookedClassDto(
            Guid.NewGuid(), _slot, "Vinyasa flow", Now.AddHours(30), Now.AddHours(31), Now.AddHours(18), Capacity: 10, Booked: 12, NoSeatLeft: noSeatLeft));
        Answer(childBooked: false);

        var cut = Draw();

        Assert.Equal(keys, cut.FindAll("[data-testid=family-add]").Count);
    }

    private OpenClassDto HybridWithFullHall() => new(
        _slot, "Vinyasa flow", Now.AddHours(30), Now.AddHours(31), OpenClassAction.Book, Capacity: 10, Booked: 10, IsHybrid: true, HallName: "Зала 1", MeetingProvider: "Zoom");

    // #14109 — a child comes to the hall. With it full the membership's question is not asked: the press books the person, online.
    [Fact]
    public async Task OnAHybridClassWhoseHallIsFull_ThePressBooksTheOwnerOnline_AndAsksAboutNoChild()
    {
        Answer(childBooked: false);
        _classes.GetAsync(_actor, _slot, Arg.Any<CancellationToken>()).Returns(HybridWithFullHall());
        var cut = Draw();

        await Press(cut);

        Assert.Empty(cut.FindAll("[data-testid=family-sheet]"));
        await _events.Received(1).RegisterAsync(_slot, _actor, BookingPayTiming.PayAfter, AttendanceMode.Online, Arg.Any<CancellationToken>());
    }

    // With only the child on, «Book» in the list is the owner's one way to book: it stays, and books at once; another child has no key.
    [Fact]
    public async Task WithTheChildOnAHybridClassWhoseHallIsFull_OnlyTheOwnerIsOffered()
    {
        _families.GetAsync(_slot, _actor, Arg.Any<CancellationToken>()).Returns(
            new FamilyBooking("Сімейний", 5, 8, false, true, [new FamilyChild(_child, "Марко", _childBooking), new FamilyChild(Guid.NewGuid(), "Соня", null)], CanBook: true));
        _classes.GetAsync(_actor, _slot, Arg.Any<CancellationToken>()).Returns(HybridWithFullHall());
        var cut = Draw();

        Assert.Single(cut.FindAll("[data-testid=family-add]"));
        await cut.InvokeAsync(() => cut.Find("[data-testid=family-add] button").Click());

        Assert.Empty(cut.FindAll("[data-testid=family-sheet]"));
        await _events.Received(1).RegisterAsync(_slot, _actor, BookingPayTiming.PayAfter, AttendanceMode.Online, Arg.Any<CancellationToken>());
    }

    // A pressed notification opens another class in the sheet while «Кого записати?» or a child's cancellation is up: the keys of that class are there.
    [Theory]
    [InlineData("family-add")]
    [InlineData("family-cancel")]
    public void AnotherClass_OpenedOverTheFamilyStep_HasItsKeys(string step)
    {
        var other = Guid.NewGuid();
        foreach (var slot in new[] { _slot, other })
            _booked.GetAsync(_actor, slot, Arg.Any<CancellationToken>()).Returns(new BookedClassDto(
                Guid.NewGuid(), slot, "Vinyasa flow", Now.AddHours(30), Now.AddHours(31), Now.AddHours(18), Capacity: 10, Booked: 5));
        _families.GetAsync(_slot, _actor, Arg.Any<CancellationToken>()).Returns(
            new FamilyBooking("Сімейний", 5, 8, false, true, [new FamilyChild(_child, "Марко", _childBooking), new FamilyChild(Guid.NewGuid(), "Соня", null)], CanBook: true));
        var cut = Draw();
        cut.Find($"[data-testid={step}] button").Click();
        // The step has its own keys or none; the class's «cancel my booking» is not among them.
        Assert.DoesNotContain(Dock?.Keys ?? [], k => k.Role == DockRoles.ConfirmOpener);

        cut.Render(p => p.Add(x => x.SlotId, other));

        cut.WaitForAssertion(() => Assert.Contains(Dock?.Keys ?? [], k => k.Role == DockRoles.ConfirmOpener));
    }

    // The page reads the sheet again after the person's own booking, and what is left on the membership has changed with it.
    [Fact]
    public async Task ReadingTheSheetAgain_ReadsTheFamilyToo()
    {
        Answer(childBooked: false);
        var cut = Draw();

        await cut.InvokeAsync(() => cut.Instance.ReloadAsync());

        await _families.Received(2).GetAsync(_slot, _actor, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(CancelOutcome.Cancelled, false)]
    [InlineData(CancelOutcome.ClassStarted, true)]
    public async Task AChildsBooking_IsCancelledAfterAQuestion(CancelOutcome outcome, bool refused)
    {
        _families.GetAsync(_slot, _actor, Arg.Any<CancellationToken>()).Returns(Family(true), Family(false));
        _families.CancelAsync(_slot, _actor, _childBooking, Arg.Any<CancellationToken>()).Returns(outcome);
        var cut = Draw();

        cut.Find("[data-testid=family-cancel] button").Click();

        Assert.Contains("Марко", cut.Find("[data-confirm-step]").TextContent);
        await _families.DidNotReceiveWithAnyArgs().CancelAsync(default, default, default, default);
        await cut.InvokeAsync(() => cut.FindComponent<FlowConfirmStep>().Instance.OnConfirm.Invoke());

        await _families.Received(1).CancelAsync(_slot, _actor, _childBooking, Arg.Any<CancellationToken>());
        cut.WaitForAssertion(() => Assert.Equal(refused ? 1 : 0, cut.FindComponents<FlowConfirmStep>().Count));
    }

    [Fact]
    public async Task AFamilyThatCannotBeRead_LeavesTheOwnersOwnBooking()
    {
        _families.GetAsync(_slot, _actor, Arg.Any<CancellationToken>()).ThrowsAsync(new HttpRequestException("no network"));
        var cut = Draw();

        await Press(cut);

        Assert.Empty(cut.FindAll("[data-testid=family-sheet]"));
        await _events.Received(1).RegisterAsync(_slot, _actor, BookingPayTiming.PayAfter, null, Arg.Any<CancellationToken>());
    }
}
