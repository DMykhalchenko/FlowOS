// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared.Settings;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace FlowOS.Tests.Component;

// D52-X102 (boards MyDisciplines, DeskMyDisciplines): the directions as rows with «N обрано», a direction opens its chips in a panel, a chip saves at once.
public sealed class StudentDisciplinesBoardTests : FlowOSTestContext
{
    private readonly IMyDisciplinesClient _client = Substitute.For<IMyDisciplinesClient>();

    public StudentDisciplinesBoardTests()
    {
        ViewAs(AppFacet.Student);
        Services.AddSingleton(_client);
        _client.ReadAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()).Returns(Page());
    }

    private static MyDisciplinesDto Page(params string[] chosen) => new(chosen,
        [
            new CatalogueGroup("movement", CatalogueKind.Discipline, "Рух і тіло", "Movement"),
            new CatalogueGroup("music", CatalogueKind.Discipline, "Музика", "Music"),
        ],
        [
            new CatalogueEntry("Yoga", CatalogueKind.Discipline, "Йога", "Yoga", "movement", Presentation: "Water"),
            new CatalogueEntry("Pilates", CatalogueKind.Discipline, "Пілатес", "Pilates", "movement", Presentation: "Water"),
            new CatalogueEntry("Guitar", CatalogueKind.Discipline, "Гітара", "Guitar", "music", Presentation: "Fire"),
        ]);

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> Open()
    {
        var state = Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity([new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString())], "test"))));
        return Render<CascadingValue<Task<AuthenticationState>>>(p => p
            .Add(x => x.Value, state)
            .AddChildContent<StudentDisciplinesBoard>());
    }

    [Fact]
    public void TheDirections_AreRows_AndNoChipIsShownUntilOneIsOpened()
    {
        var cut = Open();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(2, cut.FindAll(".sdb-row").Count);
            Assert.Empty(cut.FindAll("[data-sheet='direction']"));
            Assert.Empty(cut.FindAll(".sdb-chip"));
        });
    }

    [Fact]
    public void ADirection_OpensItsChips_AndTappingOneSavesAtOnce()
    {
        var cut = Open();
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".sdb-row").Count));

        cut.Find(".sdb-row[data-direction='movement']").Click();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("[data-sheet='direction'] .sdb-chip").Count));
        cut.Find("[data-sheet='direction'] .sdb-chip[data-discipline='Yoga']").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("true", cut.Find("[data-sheet='direction'] .sdb-chip[data-discipline='Yoga']").GetAttribute("aria-checked"));
            Assert.Contains("1", cut.Find(".sdb-row[data-direction='movement'] .sdb-row-count").TextContent);
            _client.Received().SaveAsync(Arg.Any<PlatformActorId>(), Arg.Is<IReadOnlyList<string>>(n => n.Contains("Yoga")), Arg.Any<CancellationToken>());
        });
    }

    [Fact]
    public void Searching_ListsTheMatchesAsChips_InPlaceOfTheDirections()
    {
        var cut = Open();
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".sdb-row").Count));

        cut.Find(".sdb-search-input").Input("гіта");

        cut.WaitForAssertion(() =>
        {
            Assert.Empty(cut.FindAll(".sdb-row"));
            Assert.Single(cut.FindAll("[data-block='found'] .sdb-chip"));
        });
    }

    [Fact]
    public void TheLastChosenDiscipline_StaysOn_AndThePersonIsToldWhy()
    {
        var cut = Open();
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".sdb-row").Count));
        cut.Find(".sdb-row[data-direction='music']").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-sheet='direction'] .sdb-chip")));
        cut.Find("[data-sheet='direction'] .sdb-chip[data-discipline='Guitar']").Click();
        cut.WaitForAssertion(() => Assert.Equal("true", cut.Find("[data-sheet='direction'] .sdb-chip[data-discipline='Guitar']").GetAttribute("aria-checked")));

        cut.Find("[data-sheet='direction'] .sdb-chip[data-discipline='Guitar']").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("true", cut.Find("[data-sheet='direction'] .sdb-chip[data-discipline='Guitar']").GetAttribute("aria-checked"));
            Assert.NotNull(cut.Find("[role='alert']"));
        });
    }

    private const string Yoga = "[data-sheet='direction'] .sdb-chip[data-discipline='Yoga']";
    private const string Pilates = "[data-sheet='direction'] .sdb-chip[data-discipline='Pilates']";

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> OpenMovement()
    {
        var cut = Open();
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".sdb-row").Count));
        cut.Find(".sdb-row[data-direction='movement']").Click();
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find(Yoga)));
        return cut;
    }

    // #13938 — in the app a read and a write cross the network.
    [Fact]
    public void APageThatWasNotRead_SaysSo_AndIsReadAgain()
    {
        _client.ReadAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>())
            .Returns<Task<MyDisciplinesDto>>(_ => throw new HttpRequestException("no connection"), _ => Task.FromResult(Page("Yoga")));
        var cut = Open();
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find(".fer")));
        Assert.Empty(cut.FindAll(".sdb-row"));

        cut.Find(".fer-retry").Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-block='chosen']")));
        Assert.Empty(cut.FindAll(".fer"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AChoiceThatWasNotSaved_GoesBack_AndTheOpenSheetSaysSo(bool refused)
    {
        _client.SaveAsync(Arg.Any<PlatformActorId>(), Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns<Task>(_ => throw (refused ? new InvalidOperationException("student.too_many_disciplines") : new HttpRequestException("no connection")));
        var cut = OpenMovement();

        cut.Find(Yoga).Click();

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-sheet='direction'] [role='alert']")));
        Assert.Equal("false", cut.Find(Yoga).GetAttribute("aria-checked"));
        Assert.DoesNotContain("student.", cut.Find("[role='alert']").TextContent);
    }

    [Fact]
    public void ATapDuringAWrite_GoesWithTheNextOne_SoTheLastChoiceIsTheLastWritten()
    {
        var first = new TaskCompletionSource();
        var written = new List<string>();
        _client.SaveAsync(Arg.Any<PlatformActorId>(), Arg.Do<IReadOnlyList<string>>(c => written.Add(string.Join(",", c.Order()))), Arg.Any<CancellationToken>())
            .Returns(_ => first.Task, _ => Task.CompletedTask);
        var cut = OpenMovement();

        cut.Find(Yoga).Click();
        cut.Find(Pilates).Click();
        Assert.Equal(["Yoga"], written);
        first.SetResult();

        cut.WaitForAssertion(() => Assert.Equal(["Yoga", "Pilates,Yoga"], written));
        Assert.Equal("true", cut.Find(Pilates).GetAttribute("aria-checked"));
    }

    [Fact]
    public void ClosingADirection_TakesBackTheStepThatOpenedIt()
    {
        JSInterop.SetupVoid("history.back").SetVoidResult();
        var cut = OpenMovement();

        cut.Find(".fsh-sheet").KeyDown("Escape");

        cut.WaitForAssertion(() => JSInterop.VerifyInvoke("history.back"));
    }

    [Fact]
    public void ClosingTwiceBeforeTheBrowserSteppedBack_TakesBackOneStepOnly_AndStaysOnTheList()
    {
        JSInterop.SetupVoid("history.back").SetVoidResult();
        var cut = OpenMovement();

        cut.Find(".fsh-sheet").KeyDown("Escape");
        cut.WaitForAssertion(() => JSInterop.VerifyInvoke("history.back"));
        cut.Find(".fsh-sheet").KeyDown("Escape");

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".fsh-sheet")));
        JSInterop.VerifyInvoke("history.back", 1);
    }
}
