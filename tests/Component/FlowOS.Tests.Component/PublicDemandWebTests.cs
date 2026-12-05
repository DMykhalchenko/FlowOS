// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Platform.Infrastructure.Catalogue;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.Components.Pages.Public;
using FlowOS.Web.Relationships;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #12147 layer 14 — the public «Попит»: its addresses, the rule that hides a served group, and the page's states.
public sealed class PublicDemandWebTests : FlowOSTestContext
{
    private static readonly ICityReference Cities = JsonCityReference.FromJson(
        """{ "version": "v1", "cities": [ { "slug": "kyiv", "nameUk": "Київ", "locativeUk": "у Києві", "aliases": [] }, { "slug": "lviv", "nameUk": "Львів", "locativeUk": "у Львові", "aliases": [] } ] }""");

    private static readonly PublicDemandGroup Yin = new(
        "Yin Yoga", SessionFormat.Group, "kyiv", null, SeekDays.Tuesday | SeekDays.Thursday, PartsOfDay.Evening, true, new HashSet<int> { 0, 1, 2 });

    private readonly FakeDemand _demand = new();

    private readonly Bunit.TestDoubles.BunitAuthorizationContext _auth;

    public PublicDemandWebTests()
    {
        _auth = this.AddAuthorization();
        var taxonomy = Substitute.For<IDisciplineTaxonomyReader>();
        taxonomy.GetAll().Returns([]);
        Services.AddSingleton(taxonomy);
        Services.AddSingleton(Cities);
        Services.AddSingleton<IPublicDemandClient>(_demand);
        Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(ReleaseFlags.RelationshipsSeek));
    }

    private static DemandClass Class(
        string discipline = "yin yoga", SessionFormat format = SessionFormat.Group, string? city = "kyiv", DayOfWeek day = DayOfWeek.Tuesday,
        PartsOfDay part = PartsOfDay.Evening) => new(discipline, format, city, day, part);

    [Fact]
    public void AGroupIsServed_OnlyByAClassThatMatchesEverything()
    {
        Assert.True(PublicDemandRules.IsServed(Yin, [Class()]));
        Assert.False(PublicDemandRules.IsServed(Yin, [Class(discipline: "Hatha")]));
        Assert.False(PublicDemandRules.IsServed(Yin, [Class(format: SessionFormat.Individual)]));
        Assert.False(PublicDemandRules.IsServed(Yin, [Class(city: "lviv")]));
        Assert.False(PublicDemandRules.IsServed(Yin, [Class(day: DayOfWeek.Wednesday)]));
        Assert.False(PublicDemandRules.IsServed(Yin, [Class(part: PartsOfDay.Morning)]));
    }

    [Theory]
    [InlineData(DayOfWeek.Monday, SeekDays.Monday)]
    [InlineData(DayOfWeek.Saturday, SeekDays.Saturday)]
    [InlineData(DayOfWeek.Sunday, SeekDays.Sunday)]
    public void ADayOfTheCalendar_IsItsBit(DayOfWeek day, SeekDays bit) => Assert.Equal(bit, PublicDemandRules.DayBit(day));

    [Theory]
    [InlineData("київ", "kyiv")]
    [InlineData("Київ", "kyiv")]
    [InlineData("онлайн", "online")]
    [InlineData("kyiv", null)]
    public void ACitysPage_IsUnderItsUkrainianName(string segment, string? place) => Assert.Equal(place, PublicDemandRules.PlaceOfSegment(segment, Cities));

    [Fact]
    public void ACity_ShowsItsGroups_AndAGuestsKeyLeadsToActivation()
    {
        _demand.Groups = [Yin];
        var cut = Render<DemandPublicPage>(p => p.Add(c => c.City, "київ"));

        Assert.Single(cut.FindAll(".dmd-group"));
        Assert.Equal("Yin Yoga", cut.Find(".dmd-what").TextContent);
        Assert.Equal("/activate", cut.Find(".dmd-run").GetAttribute("href"));
        Assert.Single(cut.FindAll(".dmd-badge"));
    }

    [Fact]
    public void ACityWithoutAGroup_KeepsTheChipsAndSaysSo()
    {
        _demand.Groups = [Yin];
        var cut = Render<DemandPublicPage>(p => p.Add(c => c.City, "львів"));

        Assert.NotEmpty(cut.FindAll(".dmd-chip"));
        Assert.Single(cut.FindAll(".dmd-empty"));
        Assert.Equal(SeekRoutes.GeneralPath, cut.Find(".dmd-seek a").GetAttribute("href"));
        Assert.Equal("/activate", cut.Find(".dmd-key").GetAttribute("href"));
        Assert.Empty(cut.FindAll(".dmd-group"));
    }

    [Fact]
    public void TheList_CountsEachPersonOfACityOnce()
    {
        _demand.Groups = [Yin, Yin with { Discipline = "Hatha", Members = new HashSet<int> { 0, 1, 2, 3 } }];
        var cut = Render<DemandPublicPage>();

        Assert.Single(cut.FindAll(".dmd-city"));
        Assert.StartsWith("4 ", cut.Find(".dmd-city .dmd-count").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void ASignedInPersonWithACity_IsSentToIt()
    {
        _auth.SetAuthorized("s@example.com")
            .SetClaims(new System.Security.Claims.Claim(FlowOS.Web.Components.FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()));
        _demand.OwnCity = "kyiv";
        Render<DemandPublicPage>();

        Assert.EndsWith(SeekRoutes.DemandCityPath("київ"), Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
    }

    [Fact]
    public void ATeachersKey_OpensTheWizardWithWhatTheGroupHolds()
    {
        _auth.SetAuthorized("t@example.com").SetPolicies(FlowOS.Web.Security.AuthorizationPolicies.PractitionerOrHost);
        _demand.Groups = [Yin];
        var cut = Render<DemandPublicPage>(p => p.Add(c => c.City, "київ"));

        Assert.Equal("/admin/schedule/new?discipline=Yin%20Yoga&days=tue,thu&from=19:00&format=group", cut.Find(".dmd-run").GetAttribute("href"));
    }

    private sealed class FakeDemand : IPublicDemandClient
    {
        public IReadOnlyList<PublicDemandGroup> Groups { get; set; } = [];
        public string? OwnCity { get; set; }

        public Task<IReadOnlyList<PublicDemandGroup>> GetAsync(CancellationToken cancellationToken) => Task.FromResult(Groups);

        public Task<string?> FindCityOfAsync(PlatformActorId person, CancellationToken cancellationToken) => Task.FromResult(OwnCity);
    }
}
