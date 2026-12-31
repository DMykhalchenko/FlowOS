// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Public;
using FlowOS.Web.Platform;
using FlowOS.Web.Public;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace FlowOS.Tests.Component;

// #13973 — the catalogue as the app draws it: over a reader that is a trip to the server. What the site shows is PractitionerDirectoryPageTests.
public sealed class CatalogueViewTests : FlowOSTestContext
{
    private const string Host = "https://flowos.in.ua";
    private static readonly Guid Slot = Guid.NewGuid();
    private static readonly Guid Olena = Guid.NewGuid();
    private static readonly Guid Space = Guid.NewGuid();
    private static readonly DateTimeOffset Day = new(2090, 1, 4, 9, 0, 0, TimeSpan.Zero);
    private static readonly DirectoryOptions Offered = new(false, true, ["Київ", "Львів"], null, null, [], []);

    private readonly IDirectoryReader _reader = Substitute.For<IDirectoryReader>();
    private readonly List<Exception> _failures = [];

    private NavigationManager Navigation => Services.GetRequiredService<NavigationManager>();

    public CatalogueViewTests()
    {
        var taxonomy = Substitute.For<IDisciplineTaxonomyReader>();
        taxonomy.GetAll().Returns([]);
        Services.AddSingleton(taxonomy);
        Services.AddSingleton(_reader);
        _reader.ReadOptionsAsync(Arg.Any<PlatformActorId?>(), Arg.Any<CancellationToken>()).Returns(Offered);
        _reader.ReadTeachersAsync(Arg.Any<DirectoryTeachersRequest>(), Arg.Any<CancellationToken>()).Returns(Teachers("Олена"));
        _reader.ReadSpacesAsync(Arg.Any<DirectorySpacesRequest>(), Arg.Any<CancellationToken>())
            .Returns(new DirectorySpaces([new StudioDirectoryListItemDto("Синтез", "syntez", "Київ", "l.webp", Space, "/media/c.webp")], false));
        _reader.ReadTotalsAsync(Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns(new DirectoryTotals(1, 1));
        _reader.ReadScheduleAsync(Arg.Any<DirectoryScheduleRequest>(), Arg.Any<CancellationToken>()).Returns(Schedule(free: 3));
        Navigation.NavigateTo("/practitioners");
    }

    private static DirectoryTeachers Teachers(string name) =>
        new([new(Guid.NewGuid(), name, "olena", [], Olena, MainPhotoRef: "m.webp")], new Dictionary<Guid, string> { [Olena] = "a.webp" }, false);

    private static CatalogSchedule Schedule(int free)
    {
        var next = new CatalogClass(Slot, "syntez", "Синтез", "Ранкова", Day, Day.AddHours(1), "Олена", 8, free, 40000, false, false);
        return new(new Dictionary<Guid, CatalogSubjectSchedule> { [Olena] = new([next], false, false, null) },
            new Dictionary<Guid, CatalogSubjectSchedule> { [Space] = new([next with { SlotId = Guid.NewGuid() }], false, false, null) });
    }

    private IRenderedComponent<CatalogueView> RenderInTheApp(Action<ComponentParameterCollectionBuilder<CatalogueView>>? more = null) => Render<CatalogueView>(p =>
    {
        p.AddCascadingValue<ScreenFailure>(e =>
        {
            _failures.Add(e);
            return false;
        });
        p.Add(v => v.MediaHost, Host);
        more?.Invoke(p);
    });

    [Fact]
    public void Book_OpensTheClassWhereTheCardIs()
    {
        Guid? opened = null;
        var cut = RenderInTheApp(p => p.Add(v => v.OnBook, slot => opened = slot));

        var key = cut.Find(".cc--person .cc-key");
        Assert.True(key.HasAttribute("blazor:onclick:preventDefault"));
        key.Click();

        Assert.Equal(Slot, opened);
    }

    [Fact]
    public void ASpaceWithHallsByTheHour_StillLeadsToItsPage()
    {
        _reader.ReadScheduleAsync(Arg.Any<DirectoryScheduleRequest>(), Arg.Any<CancellationToken>()).Returns(new CatalogSchedule(
            new Dictionary<Guid, CatalogSubjectSchedule>(),
            new Dictionary<Guid, CatalogSubjectSchedule> { [Space] = new([], false, false, new CatalogRental(2, 20, 30000, 4, [])) }));

        var cut = RenderInTheApp(p => p.Add(v => v.OnBook, _ => { }));

        Assert.Equal("/s/syntez", cut.Find(".cc--space .cc-key").GetAttribute("href"));
        Assert.Throws<MissingEventHandlerException>(() => cut.Find(".cc--space .cc-key").Click());
    }

    [Fact]
    public void OnTheSite_TheKeyIsAPlainLinkToTheBooking()
    {
        var key = Render<CatalogueView>().Find(".cc--person .cc-key");

        Assert.False(key.HasAttribute("blazor:onclick:preventDefault"));
        Assert.Throws<MissingEventHandlerException>(() => key.Click());
    }

    [Fact]
    public void EveryPhoto_IsAskedFromTheServer_AsARendition()
    {
        var cut = RenderInTheApp();

        Assert.Equal(4, cut.FindAll("img, image").Count);
        Assert.All(cut.FindAll("img, image"), i =>
        {
            var address = i.GetAttribute("src") ?? i.GetAttribute("href");
            Assert.StartsWith(Host + "/media/", address, StringComparison.Ordinal);
            Assert.Contains("variant=", address, StringComparison.Ordinal);
        });
        Assert.All(cut.FindAll("img[srcset]"), i => Assert.All(i.GetAttribute("srcset")!.Split(", "), s => Assert.StartsWith(Host + "/media/", s, StringComparison.Ordinal)));
    }

    [Fact]
    public void TheInvitationToTeach_IsTheSitesOnly_AndTheRequestLeadsWhereThePageSays()
    {
        var cut = RenderInTheApp(p => p.Add(v => v.SeekHref, "/me/requests?new=1"));

        Assert.Empty(cut.FindAll(".pd-forprac"));
        Assert.Equal("/me/requests?new=1", cut.Find(".pd-seek-link").GetAttribute("href"));
    }

    [Fact]
    public void WhenTheFiltersCannotBeRead_ThePageSaysSo_AndReadsAllOfItAgain()
    {
        _reader.ReadOptionsAsync(Arg.Any<PlatformActorId?>(), Arg.Any<CancellationToken>()).ThrowsAsync(new HttpRequestException("offline"));
        var cut = RenderInTheApp();

        Assert.NotNull(cut.Find("[role=alert]"));
        Assert.Empty(cut.FindAll(".pd-skel"));
        Assert.IsType<HttpRequestException>(Assert.Single(_failures));

        _reader.ReadOptionsAsync(Arg.Any<PlatformActorId?>(), Arg.Any<CancellationToken>()).Returns(Offered);
        cut.Find(".pd-key").Click();

        Assert.Empty(cut.FindAll("[role=alert]"));
        Assert.Equal(2, cut.FindAll(".cc").Count);
        Assert.Equal(2, cut.FindAll(".pd-chip--city").Count);
    }

    [Fact]
    public void WhenTheListsCannotBeRead_ThePageSaysSo_AndTriesAgain()
    {
        _reader.ReadTeachersAsync(Arg.Any<DirectoryTeachersRequest>(), Arg.Any<CancellationToken>()).ThrowsAsync(new HttpRequestException("offline"));
        _reader.ReadSpacesAsync(Arg.Any<DirectorySpacesRequest>(), Arg.Any<CancellationToken>()).ThrowsAsync(new HttpRequestException("offline"));
        var cut = RenderInTheApp();
        Assert.NotNull(cut.Find("[role=alert]"));

        _reader.ReadTeachersAsync(Arg.Any<DirectoryTeachersRequest>(), Arg.Any<CancellationToken>()).Returns(Teachers("Олена"));
        _reader.ReadSpacesAsync(Arg.Any<DirectorySpacesRequest>(), Arg.Any<CancellationToken>()).Returns(DirectorySpaces.None);
        cut.Find(".pd-key").Click();

        Assert.Single(cut.FindAll(".cc"));
    }

    // The site has no host to ask: anything but a refusal of the domain is its error page, as it was.
    [Fact]
    public void OnTheSite_AFailureThatIsNotARefusal_IsNotSwallowed()
    {
        _reader.ReadSpacesAsync(Arg.Any<DirectorySpacesRequest>(), Arg.Any<CancellationToken>()).ThrowsAsync(new TimeoutException());

        Assert.Throws<TimeoutException>(() => Render<CatalogueView>());
    }

    // On a slow line the answer for a city that is no longer chosen may come last.
    [Fact]
    public void AnAnswerForAnotherCity_DoesNotReplaceTheListOnScreen()
    {
        var kyiv = new TaskCompletionSource<DirectoryTeachers>();
        _reader.ReadTeachersAsync(Arg.Is<DirectoryTeachersRequest>(r => r.Locality == "Київ"), Arg.Any<CancellationToken>()).Returns(kyiv.Task);
        _reader.ReadTeachersAsync(Arg.Is<DirectoryTeachersRequest>(r => r.Locality == "Львів"), Arg.Any<CancellationToken>()).Returns(Teachers("Львів’янка"));
        Navigation.NavigateTo("/practitioners?feed=teachers");
        var cut = RenderInTheApp();

        City(cut, "Київ").Click();
        City(cut, "Львів").Click();
        kyiv.SetResult(Teachers("Киянка"));

        cut.WaitForAssertion(() => Assert.Equal("Львів’янка", cut.Find(".cc-name").TextContent));

        static AngleSharp.Dom.IElement City(IRenderedComponent<CatalogueView> cut, string name) => cut.FindAll(".pd-chip--city").Single(c => c.TextContent == name);
    }

    [Fact]
    public void AScheduleForAnotherCity_DoesNotTakeTheClassesOfTheListOnScreen()
    {
        var kyivan = Guid.NewGuid();
        var late = new TaskCompletionSource<CatalogSchedule>();
        _reader.ReadTeachersAsync(Arg.Is<DirectoryTeachersRequest>(r => r.Locality == "Київ"), Arg.Any<CancellationToken>())
            .Returns(new DirectoryTeachers([new(Guid.NewGuid(), "Киянка", "k", [], kyivan)], new Dictionary<Guid, string>(), false));
        _reader.ReadScheduleAsync(Arg.Is<DirectoryScheduleRequest>(r => r.Teachers.Contains(kyivan)), Arg.Any<CancellationToken>()).Returns(late.Task);
        Navigation.NavigateTo("/practitioners?feed=teachers");
        var cut = RenderInTheApp();

        cut.FindAll(".pd-chip--city").Single(c => c.TextContent == "Київ").Click();
        cut.FindAll(".pd-chip--city").Single(c => c.TextContent == "Львів").Click();
        cut.InvokeAsync(() => late.SetResult(new CatalogSchedule(new Dictionary<Guid, CatalogSubjectSchedule>(), new Dictionary<Guid, CatalogSubjectSchedule>())));

        Assert.Equal("Олена", cut.Find(".cc-name").TextContent);
        Assert.NotNull(cut.Find(".cc-key"));
    }

    [Fact]
    public async Task AfterABooking_ThePlacesAreCountedAnew()
    {
        Navigation.NavigateTo("/practitioners?feed=studios");
        var cut = RenderInTheApp();
        var before = cut.Find(".cc-side").TextContent;
        _reader.ReadScheduleAsync(Arg.Any<DirectoryScheduleRequest>(), Arg.Any<CancellationToken>()).Returns(Schedule(free: 2));

        await cut.InvokeAsync(cut.Instance.ReloadScheduleAsync);

        Assert.StartsWith("3", before, StringComparison.Ordinal);
        Assert.StartsWith("2", cut.Find(".cc-side").TextContent, StringComparison.Ordinal);
        await _reader.Received(1).ReadSpacesAsync(Arg.Any<DirectorySpacesRequest>(), Arg.Any<CancellationToken>());
    }
}
