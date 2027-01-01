// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.Modules.Platform.Infrastructure.Catalogue;
using FlowOS.Web.ClassCatalogue;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Public;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace FlowOS.Tests.Component;

// #13990 — the class catalogue as the app draws it: over a reader that is a trip to the server. What the site shows is ClassCataloguePageTests.
public sealed class ClassesViewTests : FlowOSTestContext
{
    private const string Host = "https://flowos.in.ua";
    private static readonly DateTimeOffset Day = new(2090, 1, 4, 10, 0, 0, TimeSpan.Zero);
    private static readonly ClassCatalogueTarget Yoga = new("kyiv", "yoga");
    private static readonly ClassCatalogueRow Row = new(
        Guid.NewGuid(), Day, Day.AddHours(1), "Вечірня віньяса", "yoga", "Марія Бондар", "prostir", "Простір Дихання", "вул. Сагайдачного, 12", 35_000, false, "Vinyasa", 3, TeacherSlug: "maria");

    private readonly CultureInfo _before = CultureInfo.CurrentUICulture;
    private readonly IClassCatalogueReader _reader = Substitute.For<IClassCatalogueReader>();
    private readonly List<Exception> _failures = [];
    private readonly List<Guid> _opened = [];

    private NavigationManager Navigation => Services.GetRequiredService<NavigationManager>();

    public ClassesViewTests()
    {
        CultureInfo.CurrentUICulture = new CultureInfo("uk");
        Services.AddSingleton<ICityReference>(JsonCityReference.FromJson("""
            { "version": "v1", "cities": [ { "slug": "kyiv", "nameUk": "Київ", "locativeUk": "у Києві", "aliases": [], "districts": [ { "slug": "podil", "nameUk": "Поділ", "locativeUk": "на Подолі" } ] } ] }
            """));
        Services.AddSingleton(_reader);
        Answer(Yoga, [Row]);
        Navigation.NavigateTo("/classes/kyiv/yoga");
    }

    protected override void Dispose(bool disposing)
    {
        CultureInfo.CurrentUICulture = _before;
        base.Dispose(disposing);
    }

    private static ClassCataloguePageData Data(ClassCatalogueTarget target, IReadOnlyList<ClassCatalogueRow> rows)
    {
        var resolution = new ClassCatalogueResolution(target, ClassCataloguePageState.Indexable, 12, 4);
        return new(resolution, new ClassCataloguePageContent(target, rows, 4, 2, 35_000), [resolution], new Dictionary<string, int>(), new Dictionary<string, string>(), false);
    }

    private void Answer(ClassCatalogueTarget target, IReadOnlyList<ClassCatalogueRow> rows) => _reader.ReadPageAsync(target, Arg.Any<CancellationToken>()).Returns(Data(target, rows));

    private IRenderedComponent<ClassesView> RenderInTheApp(string? city = "kyiv", string? group = "yoga") => Render<ClassesView>(p =>
    {
        p.AddCascadingValue<ScreenFailure>(e =>
        {
            _failures.Add(e);
            return false;
        });
        p.Add(v => v.City, city).Add(v => v.Group, group).Add(v => v.MediaHost, Host).Add(v => v.OnBook, slot => _opened.Add(slot));
    });

    [Fact]
    public void ARow_OpensTheClassOverThePage_AndKeepsTheAddressOfItsBookingPage()
    {
        var cut = RenderInTheApp();

        var row = cut.Find(".cc-row a.cc-class");
        Assert.Equal($"/s/prostir/book/{Row.SlotId}", row.GetAttribute("href"));
        row.Click();

        Assert.Equal([Row.SlotId], _opened);
        Assert.EndsWith("/classes/kyiv/yoga", Navigation.Uri, StringComparison.Ordinal);
    }

    [Fact]
    public void AClassOfThePreview_OpensInItsPlace_AndThePictureIsReadFromTheSite()
    {
        _reader.ReadPeekAsync(new(ClassCataloguePeekKind.Teacher, "maria"), Arg.Any<CancellationToken>())
            .Returns(new ClassCataloguePeek(new ClassCataloguePeekTeacher("Марія Бондар", "Київ", 9, ["Vinyasa"], false, [], "m.webp"), null, [Row]));
        var cut = RenderInTheApp();

        cut.Find("a.cc-teacher").Click();
        Assert.StartsWith(Host + "/media/", cut.Find(".cc-peek img").GetAttribute("src"), StringComparison.Ordinal);
        cut.Find($".cc-peek a[href='/s/prostir/book/{Row.SlotId}']").Click();

        Assert.Equal([Row.SlotId], _opened);
        Assert.Empty(cut.FindAll(".cc-peek"));
    }

    // The sheet adds its own value to the address: the list under it is not read again and keeps every row it had opened.
    [Fact]
    public async Task ASheetOverThePage_LeavesTheListAsItWas()
    {
        Answer(Yoga, [.. Enumerable.Range(0, 75).Select(i => Row with { SlotId = Guid.NewGuid(), StartUtc = Day.AddMinutes(i) })]);
        var cut = RenderInTheApp();
        cut.Find("button.cc-more").Click();
        Assert.Equal(75, cut.FindAll(".cc-row").Count);

        await cut.InvokeAsync(() => Navigation.NavigateTo($"/classes/kyiv/yoga?event={Guid.NewGuid()}"));
        cut.Render(p => p.Add(v => v.City, "kyiv"));

        Assert.Equal(75, cut.FindAll(".cc-row").Count);
        await _reader.Received(1).ReadPageAsync(Yoga, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void AFailedRead_SaysSo_AndTheRetryReadsThePage()
    {
        _reader.ReadPageAsync(Yoga, Arg.Any<CancellationToken>()).ThrowsAsync(new HttpRequestException("down"));
        var cut = RenderInTheApp();

        Assert.IsType<HttpRequestException>(Assert.Single(_failures));
        Assert.Empty(cut.FindAll(".cc-row"));
        Assert.Equal("Не вдалося завантажити сторінку", cut.Find("[role=alert] p").TextContent);
        Answer(Yoga, [Row]);
        cut.Find("[role=alert] button.cc-key").Click();

        Assert.Single(cut.FindAll(".cc-row"));
        Assert.Empty(cut.FindAll("[role=alert]"));
    }

    [Fact]
    public void AnAddressWithNoPage_SaysWhatTheSiteSaysThere()
    {
        _reader.ReadPageAsync(Yoga, Arg.Any<CancellationToken>()).Returns((ClassCataloguePageData?)null);
        var cut = RenderInTheApp();

        Assert.Equal("Цієї сторінки не існує або вона зараз недоступна.", cut.Find("[role=status]").TextContent);
        Assert.Empty(_failures);
    }

    // A class was booked over the page and the network went: the list stays, it is only not newer.
    [Fact]
    public async Task ARereadThatFails_LeavesTheListOnScreen()
    {
        var cut = RenderInTheApp();
        _reader.ReadPageAsync(Yoga, Arg.Any<CancellationToken>()).ThrowsAsync(new HttpRequestException("down"));

        await cut.InvokeAsync(() => cut.Instance.ReloadAsync());

        Assert.Single(_failures);
        Assert.Single(cut.FindAll(".cc-row"));
    }

    [Fact]
    public async Task ARereadAfterABooking_CountsThePlacesAnew()
    {
        var cut = RenderInTheApp();
        Assert.Equal("3 місця", cut.Find(".cc-seats").TextContent.Trim());
        Answer(Yoga, [Row with { FreeSeats = 2 }]);

        await cut.InvokeAsync(() => cut.Instance.ReloadAsync());

        Assert.Equal("2 місця", cut.Find(".cc-seats").TextContent.Trim());
    }

    // The slow answer of the page left behind does not come over the page asked for after it.
    [Fact]
    public async Task AnAnswerThatComesLate_DoesNotReplaceTheNewerPage()
    {
        var slow = new TaskCompletionSource<ClassCataloguePageData?>();
        _reader.ReadPageAsync(Yoga, Arg.Any<CancellationToken>()).Returns(slow.Task);
        Answer(new("kyiv", null), [Row]);
        var cut = RenderInTheApp();
        Assert.NotEmpty(cut.FindAll("[aria-busy=true]"));

        cut.Render(p => p.Add(v => v.Group, null));
        await cut.InvokeAsync(() => slow.SetResult(Data(Yoga, [])));

        Assert.Equal("Заняття у Києві", cut.Find("h1").TextContent.Trim());
    }

    [Fact]
    public void AnAddressWithNoPage_SaysSo_AndAsksNothingOfTheServer()
    {
        var cut = RenderInTheApp(group: "no-such-group");

        Assert.Empty(cut.FindAll("h1"));
        Assert.Equal("/", cut.Find("a.cc-key").GetAttribute("href"));
        Assert.Empty(_reader.ReceivedCalls());
    }

    // On the site a failed read is the site's error page, as before.
    [Fact]
    public void WithoutAHostThatAnswersForFailures_TheFailureIsThrown()
    {
        _reader.ReadPageAsync(Yoga, Arg.Any<CancellationToken>()).ThrowsAsync(new HttpRequestException("down"));

        Assert.Throws<HttpRequestException>(() => Render<ClassesView>(p => p.Add(v => v.City, "kyiv").Add(v => v.Group, "yoga")));
    }
}
