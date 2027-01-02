// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Booking;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Presentation;
using FlowOS.Web.Relationships;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #14117 (boards DetailSeries, DetailSeriesDates, EventStudentBooked) — «Усі дати ›» in the class sheet of the app, booked and not booked.
public sealed class AppSeriesDatesTests : FlowOSTestContext
{
    private static readonly DateTimeOffset Now = new(2027, 1, 12, 10, 0, 0, TimeSpan.Zero);

    private sealed class StoppedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private readonly IBookedClassClient _booked = Substitute.For<IBookedClassClient>();
    private readonly IOpenClassClient _open = Substitute.For<IOpenClassClient>();
    private readonly Guid _slot = Guid.NewGuid();
    private readonly List<Guid> _shown = [];

    public AppSeriesDatesTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        var clock = new StoppedClock();
        Services.AddSingleton<TimeProvider>(clock);
        Services.AddSingleton(new StudioTime(new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build(), clock));
        Services.AddSingleton(_booked);
        Services.AddSingleton(_open);
        Services.AddSingleton(Substitute.For<IPublicOrigin>());
        Services.AddSingleton(Substitute.For<IEventDetailClient>());
    }

    private static IReadOnlyList<SeriesDateRow> Dates(int count, Guid? own = null) =>
        [.. Enumerable.Range(0, count).Select(n => new SeriesDateRow(n == 0 && own is { } id ? id : Guid.NewGuid(), Now.AddDays(7 * n + 1), Now.AddDays(7 * n + 1).AddHours(1), 12 - n))];

    private IRenderedComponent<BookedClass> Booked(IReadOnlyList<SeriesDateRow>? dates)
    {
        _booked.GetAsync(Arg.Any<PlatformActorId>(), _slot, Arg.Any<CancellationToken>()).Returns(new BookedClassDto(
            Guid.NewGuid(), _slot, "Vinyasa flow", Now.AddHours(30), Now.AddHours(31), Now.AddHours(18), SpaceName: "Простір Дихання", SeriesDates: dates));
        return Render<BookedClass>(p => p.Add(x => x.ActorId, Guid.NewGuid()).Add(x => x.SlotId, _slot).Add(x => x.OnDate, EventCallback.Factory.Create<Guid>(this, _shown.Add)));
    }

    private IRenderedComponent<OpenClass> Open(IReadOnlyList<SeriesDateRow>? dates, bool hosted = true)
    {
        _open.GetAsync(Arg.Any<PlatformActorId>(), _slot, Arg.Any<CancellationToken>()).Returns(new OpenClassDto(
            _slot, "Vinyasa flow", Now.AddHours(30), Now.AddHours(31), OpenClassAction.Book, SpaceName: "Простір Дихання", Capacity: 10, SeriesDates: dates));
        return Render<OpenClass>(p =>
        {
            p.Add(x => x.ActorId, Guid.NewGuid()).Add(x => x.SlotId, _slot);
            if (hosted)
                p.Add(x => x.OnDate, EventCallback.Factory.Create<Guid>(this, _shown.Add));
        });
    }

    private bool KeysStand => Services.GetRequiredService<ShellDockState>().Current is { Keys.Count: > 0 };

    private const string Link = "[data-testid=esv-series-link]";
    private const string Row = "[data-testid=ev-series-date]";

    [Fact]
    public void ABookedClass_OpensItsOtherDates_WithNoKeyUnderThem_AndARowIsGivenToTheHost()
    {
        var dates = Dates(8);
        var cut = Booked(dates);
        Assert.True(KeysStand);

        cut.Find(Link).Click();
        Assert.False(KeysStand);
        Assert.Equal(5, cut.FindAll(Row).Count);
        Assert.Contains("12 free", cut.FindAll(Row)[0].TextContent);

        cut.Find(".ev-sdate--more").Click();
        Assert.Equal(8, cut.FindAll(Row).Count);

        cut.FindAll(Row)[6].Click();
        Assert.Equal(dates[6].SlotId, Assert.Single(_shown));
    }

    [Fact]
    public void AClassNotBooked_OpensTheDates_AndItsOwnDateLeadsBackToIt()
    {
        var cut = Open(Dates(3, own: _slot));
        cut.Find(Link).Click();
        Assert.False(KeysStand);

        cut.FindAll(Row)[0].Click();

        Assert.Empty(_shown);
        Assert.True(KeysStand);
        Assert.NotEmpty(cut.FindAll(Link));
    }

    [Fact]
    public void WithNoOtherDate_OrWithAHostThatCannotShowOne_ThereIsNoLink()
    {
        Assert.Empty(Booked(null).FindAll(Link));
        Assert.Empty(Open(null).FindAll(Link));
        Assert.Empty(Open(Dates(3), hosted: false).FindAll(Link));
    }
}
