// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Platform.Infrastructure.Catalogue;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.Components.Pages.Practitioner;
using FlowOS.Web.Localization;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Relationships;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #12375 — the teacher's «Попит поруч» (D52-X63e): which groups are theirs, the states of the boards, and the form to share.
public sealed class TeacherDemandPageTests : FlowOSTestContext
{
    private static readonly ICityReference Cities = JsonCityReference.FromJson(
        """{ "version": "v1", "cities": [ { "slug": "kyiv", "nameUk": "Київ", "locativeUk": "у Києві", "aliases": [] }, { "slug": "lviv", "nameUk": "Львів", "locativeUk": "у Львові", "aliases": [] } ] }""");

    private static readonly PublicDemandGroup Yin = new(
        "Yin Yoga", SessionFormat.Group, "kyiv", null, SeekDays.Tuesday | SeekDays.Thursday, PartsOfDay.Evening, false, new HashSet<int> { 0, 1, 2 });

    private readonly FakeDemand _demand = new();
    private readonly IPractitionerClient _practitioners = Substitute.For<IPractitionerClient>();
    private readonly FakeForms _forms = new();

    public TeacherDemandPageTests()
    {
        this.AddAuthorization().SetAuthorized("t@example.com")
            .SetClaims(new System.Security.Claims.Claim(FlowOS.Web.Components.FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()));
        var taxonomy = Substitute.For<IDisciplineTaxonomyReader>();
        taxonomy.GetAll().Returns([]);
        Services.AddSingleton(taxonomy);
        Services.AddSingleton(Cities);
        Services.AddSingleton<IPublicDemandClient>(_demand);
        Services.AddSingleton(_practitioners);
        Services.AddSingleton<ISeekFormClient>(_forms);
        Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(ReleaseFlags.RelationshipsSeek));
        GivenGroups(Yin);
        GivenProfile("Київ", "yin yoga");
    }

    private void GivenGroups(params PublicDemandGroup[] groups) => _demand.Groups = groups;

    private void GivenProfile(string? city, params string[] disciplines) =>
        _practitioners.GetOwnProfileAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()).Returns(
            new PractitionerProfileDto(
                Guid.NewGuid(), Guid.NewGuid(), "Марія", "maria", "Published",
                [.. disciplines.Select(d => new DisciplineDto(d, "Yoga", "Earth"))], [], city, null, new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero)));

    private IStringLocalizer<AdminResource> Text => Services.GetRequiredService<IStringLocalizer<AdminResource>>();

    private IRenderedComponent<TeacherDemandPage> Open(string query = "")
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo(SeekRoutes.TeacherDemandPath + query);
        return Render<TeacherDemandPage>();
    }

    private static List<string> Names(IRenderedComponent<TeacherDemandPage> cut) => [.. cut.FindAll(".tdn-name").Select(n => n.TextContent)];

    [Fact]
    public void MyDisciplines_ShowsTheGroupsOfMyCityAndOnline_AndNothingElse()
    {
        GivenGroups(
            Yin,
            Yin with { City = null, Format = SessionFormat.Online, Members = new HashSet<int> { 0, 1, 2, 3 } },
            Yin with { City = "lviv" },
            Yin with { Discipline = "Hatha" });

        var cut = Open();

        Assert.Equal(2, Names(cut).Count);
        Assert.All(Names(cut), n => Assert.StartsWith("Yin Yoga · ", n, StringComparison.Ordinal));
        // The larger group first: the online one.
        Assert.Equal(Services.GetRequiredService<IStringLocalizer<PublicResource>>()["Demand.Format.Online"].Value, cut.Find(".tdn-caption").TextContent);
        Assert.Equal("/admin/schedule/new?discipline=Yin%20Yoga&days=tue,thu&from=19:00&format=online", cut.Find(".tdn-pill").GetAttribute("href"));
    }

    [Fact]
    public void AllDisciplines_AddsTheOtherDisciplinesOfTheSamePlace()
    {
        GivenGroups(Yin, Yin with { Discipline = "Hatha" }, Yin with { Discipline = "Pilates", City = "lviv" });

        var cut = Open("?all=true");

        Assert.Equal(2, Names(cut).Count);
        Assert.Equal("page", cut.FindAll(".tdn-chip")[1].GetAttribute("aria-current"));
    }

    [Fact]
    public void NoGroupOfMine_SaysSo_AndLeadsToAllTheDemand()
    {
        GivenGroups(Yin with { Discipline = "Hatha" });

        var cut = Open();

        Assert.Empty(cut.FindAll(".tdn-row"));
        Assert.Contains(Text["TeachDemand.Empty"].Value, cut.Find(".tdn-note").TextContent, StringComparison.Ordinal);
        Assert.Equal("/practitioner/demand?all=true", cut.Find(".tdn-note-link").GetAttribute("href"));
    }

    [Fact]
    public void AnEmptyCity_HasNoKeyUnderItsSentence()
    {
        GivenGroups();

        var cut = Open("?all=true");

        Assert.Single(cut.FindAll(".tdn-note"));
        Assert.Empty(cut.FindAll(".tdn-note-link"));
    }

    [Theory]
    [InlineData(null, "yin yoga")]
    [InlineData("Київ", null)]
    public void AProfileWithoutACityOrDisciplines_AsksForThem_AndKeepsTheForm(string? city, string? discipline)
    {
        GivenProfile(city, discipline is null ? [] : [discipline]);

        var cut = Open();

        Assert.Empty(cut.FindAll(".tdn-chip"));
        Assert.Empty(cut.FindAll(".tdn-row"));
        Assert.Equal("/practitioner/profile/edit", cut.Find(".tdn-note-link").GetAttribute("href"));
        Assert.Single(cut.FindAll(".tdn-form"));
    }

    [Fact]
    public void ACityOutsideTheReference_SaysSo_AndListsEveryCityWithItsName()
    {
        GivenProfile("Бровари", "yin yoga");
        GivenGroups(Yin, Yin with { City = "lviv", Members = new HashSet<int> { 0, 1, 2, 3 } });

        var cut = Open();

        var note = cut.Find("[data-testid=teacher-demand-city-unknown]");
        Assert.Contains("Бровари", note.TextContent, StringComparison.Ordinal);
        Assert.Equal("/practitioner/profile/edit", note.QuerySelector(".tdn-note-link")!.GetAttribute("href"));
        Assert.Equal(2, Names(cut).Count);
        Assert.Contains("Львів", cut.FindAll(".tdn-caption")[0].TextContent, StringComparison.Ordinal);
        Assert.Contains("Київ", cut.FindAll(".tdn-caption")[1].TextContent, StringComparison.Ordinal);
        Assert.Equal(Text["TeachDemand.MineNoCity"].Value, cut.FindAll(".tdn-chip")[0].TextContent);
    }

    [Fact]
    public void ACityOutsideTheReference_StillKeepsToMyDisciplines_UntilAllIsChosen()
    {
        GivenProfile("Бровари", "yin yoga");
        GivenGroups(Yin, Yin with { Discipline = "Hatha" });

        Assert.Single(Names(Open()));
        Assert.Equal(2, Names(Open("?all=true")).Count);
    }

    [Fact]
    public void AKnownCity_HasNoCityUnknownNote_AndNoCityInTheCaption()
    {
        var cut = Open();

        Assert.Empty(cut.FindAll("[data-testid=teacher-demand-city-unknown]"));
        Assert.DoesNotContain("Київ", cut.Find(".tdn-caption").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void AFormThatIsNotPublic_IsNotOffered()
    {
        _forms.Public = false;

        var cut = Open("?qr=true");

        Assert.Empty(cut.FindAll(".tdn-form"));
        Assert.Empty(cut.FindAll(".tdq"));
        Assert.Single(cut.FindAll(".tdn-row"));
    }

    [Fact]
    public void TheForm_ShowsItsAddress_AndSharesTheFullLink()
    {
        var module = JSInterop.SetupModule(i => i.Identifier == "import" && i.Arguments[0]!.ToString()!.Contains("share", StringComparison.Ordinal));
        module.Setup<string>("shareOrCopy", _ => true).SetResult("shared");

        var cut = Open();
        Assert.EndsWith("/p/maria/шукаю", cut.Find(".tdn-form-url").TextContent, StringComparison.Ordinal);
        Assert.Equal("/practitioner/demand?qr=true", cut.Find("[data-testid=teacher-demand-qr]").GetAttribute("href"));

        cut.Find("[data-testid=teacher-demand-share]").Click();

        var link = Assert.Single(module.Invocations["shareOrCopy"]).Arguments[0]!.ToString()!;
        Assert.StartsWith("http", link, StringComparison.Ordinal);
        Assert.EndsWith(SeekRoutes.TeacherPath("maria"), link, StringComparison.Ordinal);
    }

    [Fact]
    public void TheCode_OpensOverTheList()
    {
        var cut = Open("?qr=true");

        Assert.Single(cut.FindAll("[data-testid=teacher-demand-code] svg"));
        Assert.Single(cut.FindAll(".tdn-row"));
        Assert.Equal(2, cut.FindAll(".tdq-key").Count);
    }

    [Fact]
    public void WithTheFlagOff_TheAddressGoesToTheFeed()
    {
        Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate());

        var cut = Open();

        Assert.EndsWith("/me/feed", Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
        Assert.Empty(cut.FindAll(".tdn-shell"));
    }

    private sealed class FakeDemand : IPublicDemandClient
    {
        public IReadOnlyList<PublicDemandGroup> Groups { get; set; } = [];

        public Task<IReadOnlyList<PublicDemandGroup>> GetAsync(CancellationToken cancellationToken) => Task.FromResult(Groups);

        public Task<string?> FindCityOfAsync(PlatformActorId person, CancellationToken cancellationToken) => Task.FromResult<string?>(null);
    }

    private sealed class FakeForms : ISeekFormClient
    {
        public bool Public { get; set; } = true;

        public Task<SeekFormTarget?> FindTeacherAsync(string slug, CancellationToken cancellationToken) => Task.FromResult(Public
            ? new SeekFormTarget(SeekTargetKind.Teacher, slug, "Марія", null, null, null, new PlatformActorId(Guid.NewGuid()), null, [])
            : null);

        public Task<SeekFormTarget?> FindSpaceAsync(string slug, CancellationToken cancellationToken) => throw new NotSupportedException();

        public SeekFormTarget General() => throw new NotSupportedException();

        public Task<Guid> SendAsync(PlatformActorId student, SeekFormTarget target, SeekFormState state, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<SeekRequestSent?> GetSentAsync(PlatformActorId student, Guid requestId, SeekFormTarget target, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
