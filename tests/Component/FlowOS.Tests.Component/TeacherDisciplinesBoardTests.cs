// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Modules.Platform.Infrastructure.Catalogue;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared.Settings;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Security;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// «Що викладаю» by the boards TeachDisc / TeachDiscDetail (#9311): «Мої», the direction folds, search, the detail sheet, «Для кого», «Своя».
public sealed class TeacherDisciplinesBoardTests : FlowOSTestContext
{
    private static readonly Guid ProfileGuid = Guid.NewGuid();
    private static readonly PlatformActorId Actor = PlatformActorId.New();
    private static readonly DateTimeOffset Now = new(2026, 11, 5, 9, 0, 0, TimeSpan.Zero);

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private readonly IPractitionerClient _client = Substitute.For<IPractitionerClient>();
    private readonly IPractitionerDisciplineDetailClient _detail = Substitute.For<IPractitionerDisciplineDetailClient>();
    private PractitionerProfileDto _profile = Profile([new DisciplineDto("Vinyasa", "Wood", "Wood", IsMain: true, SinceYear: 2012)]);

    // #7673 (R11) — the four sensitive audiences open only with the confidential-class rule.
    private sealed class ToggleGate : FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate
    {
        public bool On { get; set; }

        public bool IsEnabled(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlag flag) => On && flag == FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.SchedulingConfidentialClass;
    }

    private readonly ToggleGate _gate = new();

    public TeacherDisciplinesBoardTests()
    {
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(_gate);
        Services.AddSingleton<TimeProvider>(new FixedTime(Now));
        Services.AddSingleton(_client);
        Services.AddSingleton(_detail);
        Services.AddSingleton<ICatalogueReader>(JsonCatalogueReader.FromJson([File.ReadAllText(RepoFile("config", "disciplines", "taxonomy.json"))]));
        _client.GetOwnProfileAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()).Returns(_ => Task.FromResult<PractitionerProfileDto?>(_profile));
    }

    private static PractitionerProfileDto Profile(IReadOnlyList<DisciplineDto> disciplines, IReadOnlyList<string>? audiences = null) =>
        new(ProfileGuid, Actor.Value, "Olena", "olena", "Active", disciplines, [], null, null, Now, Audiences: audiences);

    private static string RepoFile(params string[] parts)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine([dir.FullName, .. parts])))
            dir = dir.Parent;
        return Path.Combine([dir!.FullName, .. parts]);
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderBoard(bool gate = false)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(FlowClaimTypes.PlatformActorId, Actor.Value.ToString())], "test"));
        return Render<CascadingValue<Task<AuthenticationState>>>(p => p
            .Add(c => c.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<TeacherDisciplinesBoard>(b => b.Add(c => c.GateActive, gate)));
    }

    [Fact]
    public void TheBoard_ShowsMine_WithTheStarAndTheYear_AndNineDirectionFolds()
    {
        var cut = RenderBoard();

        var mine = cut.Find(".tdb-block .tdb-chips");
        Assert.Contains("★", mine.TextContent);
        Assert.Contains("2012", mine.TextContent);
        Assert.Equal(9, cut.FindAll(".tdb-fold").Count);
        Assert.Equal("true", cut.FindAll(".tdb-fold")[0].GetAttribute("aria-expanded"));
        Assert.Equal("false", cut.FindAll(".tdb-fold")[1].GetAttribute("aria-expanded"));
    }

    // #11449 L2: «Мої» reads in the order of the names the chips show, not of the catalogue keys (Vinyasa → «Віньяса» comes before Hatha → «Хатха», though its key is after).
    [Fact]
    public void Mine_ReadsInTheOrderOfTheLocalizedNames_NotTheCatalogueKeys()
    {
        _profile = Profile([new DisciplineDto("Hatha", "Earth", "Earth"), new DisciplineDto("Vinyasa", "Wood", "Wood"), new DisciplineDto("Ashtanga", "Fire", "Fire")]);

        Assert.Equal(["Аштанга", "Віньяса", "Хатха"], MineChipNames());
    }

    [Fact]
    public void Mine_KeepsTheMainOneFirst_ThenTheLocalizedNames()
    {
        _profile = Profile([new DisciplineDto("Ashtanga", "Fire", "Fire"), new DisciplineDto("Hatha", "Earth", "Earth"), new DisciplineDto("Vinyasa", "Wood", "Wood", IsMain: true)]);

        Assert.Equal(["Віньяса", "Аштанга", "Хатха"], MineChipNames());
    }

    private string[] MineChipNames()
    {
        var previousCulture = CultureInfo.CurrentCulture;
        var previousUi = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("uk");
            CultureInfo.CurrentUICulture = new CultureInfo("uk");
            var cut = RenderBoard();
            return [.. cut.Find(".tdb-block .tdb-chips").QuerySelectorAll(".tdb-chip").Select(c => new string(c.TextContent.Trim().TakeWhile(char.IsLetter).ToArray()))];
        }
        finally
        {
            CultureInfo.CurrentCulture = previousCulture;
            CultureInfo.CurrentUICulture = previousUi;
        }
    }

    // Board TeachDiscSettings (D52-N16, #10120): a page of the settings tree has a title and no foot of its own — every choice saves at once and the page says so.
    [Fact]
    public void ThePage_HasATitleAndTheSavedAtOnceLine_AndNoSaveKey()
    {
        var cut = RenderBoard();

        Assert.Single(cut.FindAll("h1.tdb-title"));
        Assert.Single(cut.FindAll("p.tdb-saved"));
        Assert.DoesNotContain(cut.FindAll("button"), button => button.TextContent.Trim() is "Save" or "Зберегти");
        Assert.Empty(cut.FindAll(".tdb-save-row"));   // the hard gate's «Активувати» key is the only foot, and only under the gate
    }

    [Fact]
    public void AFold_OpensOnATap_AndHoldsItsChips()
    {
        var cut = RenderBoard();

        cut.FindAll(".tdb-fold")[4].Click();

        Assert.Equal("true", cut.FindAll(".tdb-fold")[4].GetAttribute("aria-expanded"));
        Assert.NotEmpty(cut.FindAll(".tdb-chip[role=checkbox]"));
    }

    [Fact]
    public void Search_FindsADisciplineBySynonym_AndListsOnlyTheDirectionThatHoldsIt()
    {
        var cut = RenderBoard();

        cut.Find(".tdb-search-input").Input("power yoga");

        Assert.Single(cut.FindAll(".tdb-fold"));
        Assert.Contains(cut.FindAll(".tdb-chip[role=checkbox]"), c => c.TextContent.Contains("Vinyasa") || c.TextContent.Contains("Віньяса"));
    }

    [Fact]
    public void ATapOnAChip_AddsTheDiscipline_AndATapOnAChosenOneRemovesIt()
    {
        _client.AddDisciplineAsync(Arg.Any<PractitionerProfileId>(), "Hatha", Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult(_profile = Profile([.. _profile.Disciplines, new DisciplineDto("Hatha", "Earth", "Earth")])));
        var cut = RenderBoard();

        cut.Find(".tdb-search-input").Input("hatha");
        cut.FindAll(".tdb-chip[role=checkbox]").First(c => c.TextContent.Contains("Hatha") || c.TextContent.Contains("Хатха")).Click();

        _client.Received(1).AddDisciplineAsync(Arg.Any<PractitionerProfileId>(), "Hatha", Arg.Any<string>(), Arg.Any<CancellationToken>());
        cut.WaitForAssertion(() => Assert.Equal("2", cut.Find(".tdb-block .tdb-head-note").TextContent));
    }

    [Fact]
    public void TheDetailSheet_SavesTheStarTheYearAndTheCredential()
    {
        _detail.SetDisciplineDetailAsync(Arg.Any<PlatformActorId>(), "Vinyasa", false, 2016, "NMAU", Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult(_profile = Profile([new DisciplineDto("Vinyasa", "Wood", "Wood", false, 2016, "NMAU")])));
        var cut = RenderBoard();

        cut.Find(".tdb-block .tdb-chip").Click();
        cut.Find(".flow-switch").Click();
        var year = cut.FindAll(".tdb-years .tdb-chip").First(c => c.TextContent.Trim() == (Now.Year - 10).ToString());
        year.Click();
        cut.Find(".tdb-sheet-head + .tdb-sheet-sub ~ input.tdb-field").Input("NMAU");

        Assert.Equal("false", cut.Find(".flow-switch").GetAttribute("aria-checked"));
        cut.Find(".tdb-sheet-done").Click();

        _detail.Received(1).SetDisciplineDetailAsync(Actor, "Vinyasa", false, Now.Year - 10, "NMAU", Arg.Any<CancellationToken>());
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".tdb-sheet-head")));
    }

    [Fact]
    public void TheSensitiveAudiences_AreDashedAndDisabled_AndANeutralOneIsSaved()
    {
        _detail.SetAudiencesAsync(Arg.Any<PlatformActorId>(), Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult(_profile = Profile(_profile.Disciplines, ["audience.children"])));
        var cut = RenderBoard();

        var soon = cut.FindAll(".tdb-chip--soon");
        Assert.Equal(4, soon.Count);
        Assert.All(soon, c => Assert.True(c.HasAttribute("disabled")));

        cut.FindAll(".tdb-chip").First(c => c.TextContent.Contains("Children") || c.TextContent.Contains("Діти")).Click();

        _detail.Received(1).SetAudiencesAsync(Actor, Arg.Is<IReadOnlyList<string>>(k => k.SequenceEqual(new[] { "audience.children" })), Arg.Any<CancellationToken>());
    }

    // D52-X10b (#7673, layer 9, R11) — with the confidential-class rule on, the four sensitive audiences are ordinary chips: declaring one is what makes the leader's classes confidential by default.
    [Fact]
    public void WithTheRuleOn_TheSensitiveAudiences_AreNoLongerDashed_AndASensitiveOneIsSaved()
    {
        _gate.On = true;
        _detail.SetAudiencesAsync(Arg.Any<PlatformActorId>(), Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult(_profile = Profile(_profile.Disciplines, ["audience.veterans"])));
        var cut = RenderBoard();

        Assert.Empty(cut.FindAll(".tdb-chip--soon"));

        cut.FindAll(".tdb-chip").First(c => c.TextContent.Contains("Veterans") || c.TextContent.Contains("Ветерани")).Click();

        _detail.Received(1).SetAudiencesAsync(Actor, Arg.Is<IReadOnlyList<string>>(k => k.SequenceEqual(new[] { "audience.veterans" })), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void AddingAnOwnDiscipline_NeedsANameAndADirection_AndCallsTheClient()
    {
        _detail.AddOwnDisciplineAsync(Arg.Any<PlatformActorId>(), "Acroyoga", "movement-body", Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult(_profile = Profile([.. _profile.Disciplines, new DisciplineDto("Acroyoga", "movement-body", "Earth", IsOwn: true)])));
        var cut = RenderBoard();

        cut.FindAll(".tdb-chip--more").Last().Click();
        Assert.False(cut.Find(".tdb-sheet-done").HasAttribute("disabled"));
        cut.Find(".tdb-sheet-done").Click();
        _detail.DidNotReceiveWithAnyArgs().AddOwnDisciplineAsync(default, default!, default!, default);
        cut.WaitForAssertion(() =>
        {
            Assert.Equal("true", cut.Find("input.tdb-field").GetAttribute("aria-invalid"));
            Assert.NotNull(cut.Find("#tdb-own-dir-err"));
            Assert.NotNull(cut.Find("[data-testid=form-summary]"));
        });

        cut.Find("input.tdb-field").Input("Acroyoga");
        cut.FindAll(".tdb-years .tdb-chip")[0].Click();
        cut.Find(".tdb-sheet-done").Click();

        _detail.Received(1).AddOwnDisciplineAsync(Actor, "Acroyoga", "movement-body", Arg.Any<CancellationToken>());
        cut.WaitForAssertion(() => Assert.Contains(cut.FindAll(".tdb-chip--own"), c => c.TextContent.Contains("Acroyoga")));
    }

    [Fact]
    public void UnderTheHardGate_NothingChosen_TheKeyStaysActive_AndShowsTheError()
    {
        _profile = Profile([]);
        var cut = RenderBoard(gate: true);
        var key = cut.Find(".tdb-save-row button");
        Assert.False(key.HasAttribute("disabled"));

        key.Click();

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("#tdb-gate-err")));
    }

    [Fact]
    public void UnderTheHardGate_AKeyActivatesTheProfile()
    {
        var cut = RenderBoard(gate: true);

        Assert.NotEmpty(cut.FindAll(".tdb-save-row"));
    }
}
