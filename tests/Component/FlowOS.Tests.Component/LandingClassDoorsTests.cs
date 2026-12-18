using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.Web.ClassCatalogue;
using FlowOS.Web.Components.Pages;
using FlowOS.Web.Relationships;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #13166 (D51-L10, boards LandingHero / LandingPhoneHero) — behind Release.Landing.ClassDoors the two «Знайти заняття» open the class catalogue of the city, and the hero
// carries the request line while a class can be requested. A catalogue page that does not exist keeps the old door: a key must not lead to a 404.
public sealed class LandingClassDoorsTests : FlowOSTestContext
{
    private const string CityPage = "/classes/kyiv";
    private const string Directory = "/practitioners?intent=learn";

    private sealed class Links(string? cityPage) : IClassCatalogueLinks
    {
        public Task<ClassCatalogueLink?> ForSpaceAsync(string spaceSlug, CancellationToken cancellationToken) => Task.FromResult<ClassCatalogueLink?>(null);

        public Task<ClassCatalogueLink?> GuideForSpaceAsync(string spaceSlug, CancellationToken cancellationToken) => Task.FromResult<ClassCatalogueLink?>(null);

        public Task<ClassCatalogueLink?> ForTeacherAsync(string teacherSlug, CancellationToken cancellationToken) => Task.FromResult<ClassCatalogueLink?>(null);

        public Task<ClassCatalogueLink?> ForDirectionAsync(string directionKey, CancellationToken cancellationToken) => Task.FromResult<ClassCatalogueLink?>(null);

        public Task<string?> CityPathAsync(string city, CancellationToken cancellationToken) => Task.FromResult(cityPage);

        public Task<bool> CatalogueExistsAsync(CancellationToken cancellationToken) => Task.FromResult(cityPage is not null);
    }

    private IRenderedComponent<Home> Landing(string? cityPage, params ReleaseFlag[] on)
    {
        Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(on));
        Services.AddScoped<IClassCatalogueLinks>(_ => new Links(cityPage));
        return Render<Home>();
    }

    private static string[] Doors(IRenderedComponent<Home> cut) =>
        [cut.Find(".lp-hero .lp-btn-glass").GetAttribute("href")!, cut.Find("#lp-role-student .lrs-action a").GetAttribute("href")!];

    [Fact]
    public void FlagOn_BothDoorsOpenTheClassCatalogue_AndTheRequestLineLeadsToTheRequest()
    {
        var cut = Landing(CityPage, ReleaseFlags.LandingClassDoors, ReleaseFlags.RelationshipsSeek);

        Assert.Equal([CityPage, CityPage], Doors(cut));
        Assert.Equal(SeekRoutes.GeneralPath, cut.Find(".lp-hero-request a").GetAttribute("href"));
    }

    [Fact]
    public void FlagOff_TheLandingIsAsBefore()
    {
        var cut = Landing(CityPage, ReleaseFlags.RelationshipsSeek);

        Assert.Equal([Directory, Directory], Doors(cut));
        Assert.Empty(cut.FindAll(".lp-hero-request"));
    }

    [Fact]
    public void NoCataloguePage_KeepsTheDirectory()
    {
        var cut = Landing(null, ReleaseFlags.LandingClassDoors);

        Assert.Equal([Directory, Directory], Doors(cut));
    }

    [Fact]
    public void RequestOff_HasNoRequestLine()
    {
        var cut = Landing(CityPage, ReleaseFlags.LandingClassDoors);

        Assert.Empty(cut.FindAll(".lp-hero-request"));
    }
}
