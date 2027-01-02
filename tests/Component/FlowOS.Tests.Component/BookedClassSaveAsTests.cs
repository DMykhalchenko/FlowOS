// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Booking;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Presentation;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #14103 (boards EventStudentBooked, EventStudentUnpaid, EventStudentBookedOnSite, BookedSheetSaveAs) — «Зберегти як» of the app's sheet hands the class to the phone's own calendar.
public sealed class BookedClassSaveAsTests : FlowOSTestContext
{
    private static readonly DateTimeOffset Now = new(2027, 1, 12, 10, 0, 0, TimeSpan.Zero);

    private sealed class StoppedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private readonly IBookedClassClient _client = Substitute.For<IBookedClassClient>();
    private readonly IDeviceCalendar _calendar = Substitute.For<IDeviceCalendar>();
    private readonly Guid _slot = Guid.NewGuid();

    public BookedClassSaveAsTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        var clock = new StoppedClock();
        var site = Substitute.For<IPublicOrigin>();
        site.Origin(Arg.Any<string>()).Returns("https://flowos.in.ua");
        Services.AddSingleton<TimeProvider>(clock);
        Services.AddSingleton(new StudioTime(new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build(), clock));
        Services.AddSingleton(_client);
        Services.AddSingleton(_calendar);
        Services.AddSingleton(site);
        Services.AddSingleton(Substitute.For<IEventDetailClient>());
    }

    private BookedClassDto Booked(BookingPaymentFacts? payment = null) => new(
        Guid.NewGuid(), _slot, "Vinyasa flow", Now.AddHours(30), Now.AddHours(31), Now.AddHours(18), SpaceName: "Простір Дихання", Address: "вул. Сагайдачного, 12 · 2 поверх", Payment: payment);

    private IRenderedComponent<BookedClass> Draw(BookedClassDto booked)
    {
        _client.GetAsync(Arg.Any<PlatformActorId>(), _slot, Arg.Any<CancellationToken>()).Returns(booked);
        return Render<BookedClass>(p => p.Add(x => x.ActorId, Guid.NewGuid()).Add(x => x.SlotId, _slot).Add(x => x.OnPay, (string _) => { }));
    }

    private IReadOnlyList<DockKey> Keys() => Services.GetRequiredService<ShellDockState>().Current?.Keys ?? [];

    private async Task<IRenderedComponent<BookedClass>> OpenAsync(BookedClassDto booked)
    {
        var cut = Draw(booked);
        await cut.InvokeAsync(() => Keys().Single(k => k.Label == "Save as").OnClick.InvokeAsync());
        return cut;
    }

    [Theory]
    [InlineData(null, false, true)]
    [InlineData(35000L, false, false)]   // payment is the action that matters
    [InlineData(35000L, true, false)]    // paid on site
    public void TheKey_StandsFirst_UnlessMoneyIsOwed(long? due, bool onSite, bool offered)
    {
        Draw(Booked(due is null ? new BookingPaymentFacts(BookingPaymentMark.Paid) : new BookingPaymentFacts(BookingPaymentMark.AwaitingPayment, due, OnSiteOnly: onSite)));

        Assert.Equal(offered, Keys()[0].Label == "Save as");
        Assert.Equal(offered ? 1 : 0, Keys().Count(k => k.Label == "Save as"));
    }

    [Fact]
    public async Task TheCalendarOption_OpensThePhonesCalendarAtOnce_AndClosesTheSheet()
    {
        var booked = Booked();
        var cut = await OpenAsync(booked);
        cut.Find("[data-testid=ev-saveas-calendar]").Click();

        var link = $"https://flowos.in.ua/me/event/{_slot}";
        await _calendar.Received(1).OpenAsync(new CalendarEntry(_slot, "Vinyasa flow", booked.StartUtc, booked.EndUtc, "вул. Сагайдачного, 12 · 2 поверх", $"FlowOS\n{link}", link));
        Assert.Empty(cut.FindAll("[data-testid=ev-saveas]"));
        Assert.Contains(Keys(), k => k.Label == "Cancel booking");
    }

    [Fact]
    public async Task AnOnlineClass_HasNoPlace_AndSaysItIsOnline()
    {
        var cut = await OpenAsync(Booked() with { IsOnline = true, Address = null });
        cut.Find("[data-testid=ev-saveas-calendar]").Click();

        await _calendar.Received(1).OpenAsync(Arg.Is<CalendarEntry>(e => e.Place == null && e.Description.StartsWith("Online · FlowOS")));
    }

    [Fact]
    public async Task AHostWithNoCalendarOfItsOwn_ShowsTheListOfCalendars()
    {
        Services.AddSingleton<IDeviceCalendar>(_ => null!);
        var cut = await OpenAsync(Booked());
        cut.Find("[data-testid=ev-saveas-calendar]").Click();

        Assert.Equal(3, cut.FindAll("a.ev-bcal-row").Count);
    }

    // Board BookedSheetSaveAs: the sheet stands with no key under it, and the keys of the booking are back when it goes.
    [Fact]
    public async Task UnderTheSheet_TheKeysOfTheBookingDoNotStand()
    {
        var cut = await OpenAsync(Booked());
        Assert.Empty(Keys());

        await cut.InvokeAsync(() => cut.FindComponent<FlowSheet>().Instance.OnClose.InvokeAsync());
        Assert.Equal("Save as", Keys()[0].Label);
    }

    [Fact]
    public async Task TheWallet_SaysItIsNotThereYet()
    {
        var cut = await OpenAsync(Booked());
        cut.Find("[data-testid=ev-saveas-wallet]").Click();

        Assert.Contains("not available yet", cut.Find("[role=status]").TextContent);
        await _calendar.DidNotReceiveWithAnyArgs().OpenAsync(default!);
    }
}
