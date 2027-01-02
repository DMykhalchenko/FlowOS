// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Booking;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace FlowOS.Tests.Component;

// #14101 (boards EventStudentBooked, EventStudentUnpaid, BookedSheetNote, BookedSheetNoteEdit, EventMoveOwn, EventMoveOwnLate) — the note, writing and moving in the app's sheet of a booked class.
public sealed class BookedClassMoveAndNoteTests : FlowOSTestContext
{
    private static readonly DateTimeOffset Now = new(2027, 1, 12, 10, 0, 0, TimeSpan.Zero);

    private sealed class StoppedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private readonly IBookedClassClient _client = Substitute.For<IBookedClassClient>();
    private readonly Guid _actor = Guid.NewGuid();
    private readonly Guid _slot = Guid.NewGuid();
    private readonly BookingMoveTarget _near = new(Guid.NewGuid(), "Vinyasa flow", Now.AddDays(2), "Зала 1", Capacity: 12, Booked: 6);
    private readonly BookingMoveTarget _dearer = new(Guid.NewGuid(), "Hatha", Now.AddDays(3), IsOnline: true, Capacity: 12, Booked: 2, PriceDifferenceKopecks: 5000);
    private readonly List<Guid> _shown = [];

    public BookedClassMoveAndNoteTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        var clock = new StoppedClock();
        Services.AddSingleton<TimeProvider>(clock);
        Services.AddSingleton(new StudioTime(new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build(), clock));
        Services.AddSingleton(_client);
        Services.AddSingleton(Substitute.For<IDeviceCalendar>());
        Services.AddSingleton(Substitute.For<IEventDetailClient>());
        _client.GetMoveTargetsAsync(new PlatformActorId(_actor), _slot, Arg.Any<CancellationToken>()).Returns([_near, _dearer]);
    }

    private BookedClassDto Booked(BookingPaymentFacts? payment = null) => new(
        Guid.NewGuid(), _slot, "Vinyasa flow", Now.AddHours(30), Now.AddHours(31), Now.AddHours(18), SpaceName: "Простір Дихання", TeacherName: "Марія Бондар", Capacity: 10, Booked: 4,
        Payment: payment, Note: "", WriteHref: "/me/messages/c/new?space=1", CanMove: true);

    private IRenderedComponent<BookedClass> Draw(BookedClassDto booked, Func<Exception, bool>? onFailure = null)
    {
        _client.GetAsync(new PlatformActorId(_actor), _slot, Arg.Any<CancellationToken>()).Returns(booked);
        return Render<BookedClass>(p => p.Add(x => x.ActorId, _actor).Add(x => x.SlotId, _slot).Add(x => x.OnFailure, onFailure)
            .Add(x => x.OnPay, (string _) => { }).Add(x => x.OnMoved, EventCallback.Factory.Create<Guid>(this, _shown.Add)));
    }

    private IReadOnlyList<DockKey> Keys() => Services.GetRequiredService<ShellDockState>().Current?.Keys ?? [];

    private Task Press(IRenderedComponent<BookedClass> cut, string label) => cut.InvokeAsync(() => Keys().Single(k => k.Label == label).OnClick.InvokeAsync());

    private async Task<IRenderedComponent<BookedClass>> OpenMoveAsync(BookedClassDto? booked = null)
    {
        var cut = Draw(booked ?? Booked(new BookingPaymentFacts(BookingPaymentMark.Paid)));
        await Press(cut, "Reschedule");
        return cut;
    }

    private void Moves(RescheduleOutcome outcome) => _client.MoveAsync(new PlatformActorId(_actor), _slot, _near.SlotId, Arg.Any<CancellationToken>()).Returns(outcome);

    private static void PickFirst(IRenderedComponent<BookedClass> cut) => cut.FindAll(".mbs-row input")[0].Change(true);

    [Fact]
    public void TheKeys_StandAsTheBoardsDrawThem()
    {
        Draw(Booked());
        Assert.Equal(["Save as", "Reschedule", "Cancel booking"], Keys().Select(k => k.Label));
    }

    [Fact]
    public void WhileMoneyIsOwed_PayingIsTheMainKeyOnTheRight()
    {
        Draw(Booked(new BookingPaymentFacts(BookingPaymentMark.AwaitingPayment, 35000, Now.AddHours(4))));
        Assert.Equal(["Cancel booking", "Reschedule", "Pay"], Keys().Select(k => k.Label));
    }

    [Fact]
    public void PaidOnSite_TheCancelKeyStandsFirst_AsOnItsBoard()
    {
        Draw(Booked(new BookingPaymentFacts(BookingPaymentMark.AwaitingPayment, 35000, OnSiteOnly: true)));
        Assert.Equal(["Cancel booking", "Reschedule"], Keys().Select(k => k.Label));
    }

    [Theory]
    [InlineData(false, 30)]   // a booking of a kind that is not moved
    [InlineData(true, -1)]    // a class that has begun
    public void ABookingThatCannotBeMoved_HasNoKeyForIt(bool canMove, int startsInHours)
    {
        Draw(Booked() with { CanMove = canMove, StartUtc = Now.AddHours(startsInHours), EndUtc = Now.AddHours(startsInHours + 2) });
        Assert.DoesNotContain(Keys(), k => k.Label == "Reschedule");
    }

    [Fact]
    public void TheTeacherRow_LeadsToTheConversation() =>
        Assert.Equal("/me/messages/c/new?space=1", Draw(Booked()).Find("[data-testid=esv-write]").GetAttribute("href"));

    [Fact]
    public async Task TheStep_ListsTheClasses_AndMovesOnlyWhenOneIsChosen()
    {
        Moves(RescheduleOutcome.Rescheduled);
        var cut = await OpenMoveAsync();

        var rows = cut.FindAll(".mbs-row");
        Assert.Equal(2, rows.Count);
        Assert.Contains("Зала 1", rows[0].TextContent);
        Assert.Contains("6 of 12", rows[0].TextContent);
        Assert.Contains("50 ₴", rows[1].TextContent);
        Assert.Contains("other price", rows[1].TextContent);
        Assert.Contains("the payment moves with the booking", cut.Markup);
        Assert.Empty(cut.FindAll("[data-testid=move-late]"));
        Assert.False(Assert.Single(Keys()).Enabled);

        PickFirst(cut);
        Assert.True(Assert.Single(Keys()).Enabled);
        await Press(cut, "Reschedule here");

        Assert.Equal([_near.SlotId], _shown);
        Assert.Equal("Booking moved.", Services.GetRequiredService<ShellNotices>().Announcement);
    }

    [Fact]
    public async Task PastTheDeadline_TheStepSaysTheMoneyIsNotReturned_AndAnUnpaidBookingSpeaksOfNoPayment()
    {
        var cut = await OpenMoveAsync(Booked() with { FreeCancelUntilUtc = Now.AddHours(-1) });

        cut.Find("[data-testid=move-late]");
        Assert.DoesNotContain("the payment moves", cut.Markup);
    }

    [Fact]
    public async Task AClassThatFilledMeanwhile_IsSaid_AndTheListIsReadAgain()
    {
        Moves(RescheduleOutcome.NewSlotFull);
        var cut = await OpenMoveAsync();
        PickFirst(cut);
        _client.GetMoveTargetsAsync(default, default, default).ReturnsForAnyArgs([_dearer]);

        await Press(cut, "Reschedule here");

        Assert.Contains("filled up", cut.Find("[role=alert]").TextContent);
        Assert.Single(cut.FindAll(".mbs-row"));
        Assert.False(Assert.Single(Keys()).Enabled);   // the class chosen is no longer among them
        Assert.Empty(_shown);
    }

    [Theory]
    [InlineData(RescheduleOutcome.NewBookingFailed)]
    [InlineData(RescheduleOutcome.AlreadyBooked)]
    public async Task ARefusedMove_IsSaidInTheStep_WhichStays(RescheduleOutcome outcome)
    {
        Moves(outcome);
        var cut = await OpenMoveAsync();
        PickFirst(cut);

        await Press(cut, "Reschedule here");

        Assert.Contains("original is unchanged", cut.Find("[role=alert]").TextContent);
        Assert.True(Assert.Single(Keys()).Enabled);
        Assert.Empty(_shown);
    }

    // Both classes are booked: the sheet of the first one is back with its cancel key, and says so.
    [Fact]
    public async Task AnOriginalThatWasNotReleased_IsSaidOverTheBooking_AndTheListIsReadAgain()
    {
        Moves(RescheduleOutcome.OriginalNotReleased);
        var cut = await OpenMoveAsync();
        PickFirst(cut);

        await Press(cut, "Reschedule here");

        Assert.Contains("cancel it manually", cut.Markup);
        Assert.Contains(Keys(), k => k.Label == "Cancel booking");
        Assert.Equal([_slot], _shown);
    }

    // The move may have been made: what stands is read again instead of saying that nothing changed.
    [Fact]
    public async Task ALostAnswer_DoesNotClaimThatNothingMoved()
    {
        _client.MoveAsync(default, default, default, default).ThrowsAsyncForAnyArgs(new HttpRequestException("no network"));
        var cut = await OpenMoveAsync();
        PickFirst(cut);

        await Press(cut, "Reschedule here");

        Assert.Contains("The answer did not come", cut.Markup);
        Assert.Equal(1, cut.FindComponent<FlowRevealedMessage>().Instance.Sequence);   // below the fold on a phone, so it is brought into view
        Assert.DoesNotContain("unchanged", cut.Markup);
        await _client.Received(3).GetAsync(new PlatformActorId(_actor), _slot, Arg.Any<CancellationToken>());
    }

    // The answer was lost after the move was made: the booking stands at the other class, and that one is shown.
    [Fact]
    public async Task ALostAnswer_OfAMoveThatWasMade_ShowsTheNewClass()
    {
        _client.MoveAsync(default, default, default, default).ThrowsAsyncForAnyArgs(new HttpRequestException("no network"));
        var cut = await OpenMoveAsync();
        PickFirst(cut);
        _client.GetAsync(new PlatformActorId(_actor), _slot, Arg.Any<CancellationToken>()).Returns((BookedClassDto?)null);
        _client.GetAsync(new PlatformActorId(_actor), _near.SlotId, Arg.Any<CancellationToken>()).Returns(Booked() with { SlotId = _near.SlotId });

        await Press(cut, "Reschedule here");

        Assert.Equal([_near.SlotId], _shown);
        Assert.Equal("Booking moved.", Services.GetRequiredService<ShellNotices>().Announcement);
    }

    // Neither class has the booking: what is drawn instead of it does not come without a word.
    [Fact]
    public async Task ALostAnswer_WithNoBookingLeft_IsSaidOverWhatIsDrawnInstead()
    {
        _client.MoveAsync(default, default, default, default).ThrowsAsyncForAnyArgs(new HttpRequestException("no network"));
        _client.GetAsync(new PlatformActorId(_actor), _slot, Arg.Any<CancellationToken>()).Returns(Booked());
        var cut = Render<BookedClass>(p => p.Add(x => x.ActorId, _actor).Add(x => x.SlotId, _slot).Add(x => x.NotBooked, "<p>not booked</p>")
            .Add(x => x.OnMoved, EventCallback.Factory.Create<Guid>(this, _shown.Add)));
        await Press(cut, "Reschedule");
        PickFirst(cut);
        _client.GetAsync(new PlatformActorId(_actor), _slot, Arg.Any<CancellationToken>()).Returns((BookedClassDto?)null);

        await Press(cut, "Reschedule here");

        Assert.Contains("The answer did not come", cut.Find("[data-testid=move-unknown]").TextContent);
        Assert.Contains("not booked", cut.Markup);
    }

    [Fact]
    public async Task AListThatWasNotRead_OffersARetry_AndNoClassesIsSaid()
    {
        _client.GetMoveTargetsAsync(default, default, default).ReturnsForAnyArgs(_ => throw new HttpRequestException("no network"), _ => []);
        var cut = await OpenMoveAsync();
        cut.Find(".fer-retry").Click();

        cut.Find("[data-testid=move-none]");
        Assert.False(Assert.Single(Keys()).Enabled);
    }

    [Fact]
    public async Task Back_BringsTheBookingAndItsKeysBack()
    {
        var cut = await OpenMoveAsync();
        cut.Find(".mbs-back").Click();

        Assert.Empty(cut.FindAll(".mbs"));
        Assert.Equal(3, Keys().Count);
    }

    [Fact]
    public async Task TheNote_IsWritten_AndStandsInTheSheet()
    {
        _client.SetNoteAsync(new PlatformActorId(_actor), _slot, "Буду трохи раніше", Arg.Any<CancellationToken>()).Returns(true);
        var cut = Draw(Booked());
        cut.Find("[data-testid=esv-note] button").Click();
        // The app draws no dock under a sheet, so the keys stand in the sheet itself.
        Assert.Equal(2, cut.FindAll(".sfs--keys .sfs-foot button").Count);
        cut.Find("textarea").Input("Буду трохи раніше");
        Assert.Contains("17 of 500", cut.Find("[data-testid=note-count]").TextContent);

        await Press(cut, "Save");

        Assert.Empty(cut.FindAll("textarea"));
        Assert.Contains("Буду трохи раніше", cut.Find("[data-testid=esv-note]").TextContent);
        Assert.Equal(["Save as", "Reschedule", "Cancel booking"], Keys().Select(k => k.Label));
    }

    [Fact]
    public async Task ClosingTheNoteUnsaved_GivesTheSheetItsKeysBack()
    {
        var cut = Draw(Booked());
        cut.Find("[data-testid=esv-note] button").Click();
        await Press(cut, "Cancel");

        Assert.Empty(cut.FindAll("textarea"));
        Assert.Equal(["Save as", "Reschedule", "Cancel booking"], Keys().Select(k => k.Label));
        await _client.DidNotReceiveWithAnyArgs().SetNoteAsync(default, default, default!, default);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ANoteThatWasNotSaved_KeepsWhatWasWritten(bool broken)
    {
        if (broken)
            _client.SetNoteAsync(default, default, default!, default).ThrowsAsyncForAnyArgs(new HttpRequestException("no network"));
        var cut = Draw(Booked());
        cut.Find("[data-testid=esv-note] button").Click();
        cut.Find("textarea").Input("Болить коліно");

        await Press(cut, "Save");

        cut.Find(".bc-hint[role=alert]");
        Assert.Contains("13 of 500", cut.Find("[data-testid=note-count]").TextContent);
        Assert.True(Keys().Single(k => k.Label == "Save").Enabled);
    }
}
