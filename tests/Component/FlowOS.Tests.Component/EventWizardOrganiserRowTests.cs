// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Components.Pages.Scheduling;
using FlowOS.Web.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #7431 — the wizard's step-1 «Організатор» row (D21-O1). The same people see it as saw the flat form's switch (a studio AND the Teacher role), and choosing «особисто»
// goes where the switch went. Everyone else has no choice and must see no row.
public sealed class EventWizardOrganiserRowTests : FlowOSTestContext
{
    private static readonly Guid TenantId = Guid.NewGuid();

    // The shared test context allows every policy, which would make each role case pass vacuously; this gate IS a policy question.
    public EventWizardOrganiserRowTests()
    {
        Services.RemoveAll<IAuthorizationService>();
        Services.AddAuthorizationCore(FlowOSAuthorizationPolicies.Configure);
    }

    [Fact]
    public void ATenantHolderWhoIsAlsoATeacher_SeesTheRow_WithTheStudiosOwnSpaceSelected()
    {
        var cut = RenderRow(FlowOSRoles.Teacher, tenant: true, studioName: "Простір Дихання", ownName: "Марія Коваленко");

        Assert.Contains("Organiser", cut.Markup);                          // the row's label
        Assert.Contains("Простір Дихання · my space", cut.Markup);        // the studio's own space is the current value
    }

    [Theory]
    [InlineData(FlowOSRoles.Host, true)]     // Host only: the venue-less page is closed to them by policy
    [InlineData(FlowOSRoles.Teacher, false)] // no studio: lands on the venue-less form and has no choice
    public void SomeoneWithNoChoice_SeesNoRow(string role, bool tenant)
    {
        var cut = RenderRow(role, tenant, studioName: "Студія", ownName: "Особа");

        Assert.DoesNotContain("my space", cut.Markup);
        Assert.DoesNotContain("in person", cut.Markup);
    }

    [Fact]
    public void EditMode_HidesTheRow_EvenForSomeoneWithTheChoice()
    {
        var cut = RenderRow(FlowOSRoles.Teacher, tenant: true, studioName: "Студія", ownName: "Особа", hidden: true);

        Assert.DoesNotContain("my space", cut.Markup);
    }

    [Fact]
    public void BothVariants_AreOffered_WithTheNamesAndTheirRole()
    {
        var cut = RenderRow(FlowOSRoles.Teacher, tenant: true, studioName: "Простір Дихання", ownName: "Марія Коваленко");

        cut.Find(".op-sheet-trigger").Click();   // a row that opens the sheet «Хто організовує», even with two variants (D21-O1)

        Assert.Contains("Простір Дихання · my space", cut.Markup);
        Assert.Contains("Марія Коваленко · in person", cut.Markup);
    }

    // A failed or empty name read must not remove a choice the person has.
    [Fact]
    public void WithoutNames_TheRowStaysUsable_WithTheFallbacks()
    {
        var cut = RenderRow(FlowOSRoles.Teacher, tenant: true, studioName: null, ownName: null);

        cut.Find(".op-sheet-trigger").Click();

        Assert.Contains("Space · my space", cut.Markup);
        Assert.Contains("Me · in person", cut.Markup);
    }

    [Fact]
    public void ChoosingTheStudiosOwnSpace_IsNothing_AndChoosingInPerson_GoesToTheVenuelessForm_CarryingOnlyTheDate()
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/admin/schedule/new?date=2026-10-12&type=class");
        var cut = RenderRow(FlowOSRoles.Teacher, tenant: true, studioName: "Простір Дихання", ownName: "Марія Коваленко");

        cut.Find(".op-sheet-trigger").Click();
        cut.FindAll("button").Last(e => e.TextContent.Contains("Простір Дихання")).Click();
        Assert.DoesNotContain("/practitioner/events/new", nav.Uri);

        cut.Find(".op-sheet-trigger").Click();
        cut.FindAll("button").Last(e => e.TextContent.Contains("Марія Коваленко")).Click();
        Assert.EndsWith("/practitioner/events/new?date=2026-10-12", nav.Uri);
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderRow(
        string role, bool tenant, bool hidden = false, string? studioName = null, string? ownName = null)
    {
        var claims = new List<Claim> { new(ClaimTypes.Name, "Person"), new(ClaimTypes.Role, role) };
        if (tenant) claims.Add(new Claim("tenant_id", TenantId.ToString()));
        if (studioName is not null) claims.Add(new Claim("studio_name", studioName));
        claims.Add(new Claim("platform_actor_id", Guid.NewGuid().ToString()));
        if (ownName is not null)
            Services.GetRequiredService<FlowOS.Web.Practitioner.IPractitionerClient>()
                .GetOwnProfileAsync(Arg.Any<FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId>(), Arg.Any<CancellationToken>())
                .Returns(Task.FromResult<FlowOS.Modules.Practitioner.Application.Queries.PractitionerProfileDto?>(
                    new(Guid.NewGuid(), Guid.NewGuid(), ownName, "slug", "Active", [], [], null, null, DateTimeOffset.UtcNow)));
        var authState = Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity(claims, "test"))));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<EventWizardOrganiserRow>(child => child.Add(c => c.Hidden, hidden)));
    }
}
