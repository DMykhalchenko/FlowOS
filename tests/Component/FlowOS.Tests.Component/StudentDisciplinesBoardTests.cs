// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Catalogue;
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
    private readonly IStudentClient _client = Substitute.For<IStudentClient>();

    public StudentDisciplinesBoardTests()
    {
        ViewAs(AppFacet.Student);
        Services.AddSingleton(_client);
        Services.AddSingleton(Substitute.For<FlowOS.Web.Account.IAccountIdentityReader>());
        var catalogue = Substitute.For<ICatalogueReader>();
        catalogue.GetGroups(CatalogueKind.Discipline).Returns([
            new CatalogueGroup("movement", CatalogueKind.Discipline, "Рух і тіло", "Movement"),
            new CatalogueGroup("music", CatalogueKind.Discipline, "Музика", "Music"),
        ]);
        catalogue.GetAll(CatalogueKind.Discipline).Returns([
            new CatalogueEntry("Yoga", CatalogueKind.Discipline, "Йога", "Yoga", "movement", Presentation: "Water"),
            new CatalogueEntry("Pilates", CatalogueKind.Discipline, "Пілатес", "Pilates", "movement", Presentation: "Water"),
            new CatalogueEntry("Guitar", CatalogueKind.Discipline, "Гітара", "Guitar", "music", Presentation: "Fire"),
        ]);
        Services.AddSingleton(catalogue);
    }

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
            _client.Received().SetDisciplinePreferencesAsync(Arg.Any<FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId>(), Arg.Any<string>(),
                Arg.Is<IReadOnlyList<string>>(n => n.Contains("Yoga")), Arg.Any<CancellationToken>());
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
}
