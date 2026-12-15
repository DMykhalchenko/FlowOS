// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Student;
using Microsoft.AspNetCore.Components;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace FlowOS.Tests.Component;

// D52-X102 (boards MyDisciplines, DeskMyDisciplines): «Дисципліни» of a student is a page of the menu «Навчання» — its own head, no «Налаштування» level above it.
public sealed class StudentDisciplinesPageTests : FlowOSTestContext
{
    public StudentDisciplinesPageTests()
    {
        ViewAs(AppFacet.Student);
        Services.AddSingleton(Substitute.For<IStudentClient>());
        var taxonomy = Substitute.For<IDisciplineTaxonomyReader>();
        taxonomy.GetAll().Returns([]);
        Services.AddSingleton(taxonomy);
        Services.AddSingleton(Substitute.For<FlowOS.Web.Account.IAccountIdentityReader>());
    }

    [Fact]
    public void ThePage_HasItsOwnHead_AndNoSettingsBackLink()
    {
        var state = Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity("test"))));
        var cut = Render<CascadingValue<Task<AuthenticationState>>>(p => p
            .Add(x => x.Value, state)
            .AddChildContent<DisciplinesSettingsPage>());

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("Mine", cut.Find(".dsp-eyebrow").TextContent);
            Assert.Equal("Disciplines", cut.Find(".dsp-title").TextContent);
            Assert.NotEmpty(cut.Find(".dsp-hint").TextContent);
            Assert.NotNull(cut.Find(".dsp .dms"));
            Assert.Empty(cut.FindAll("a[href^='/settings']"));
        });
    }
}
