// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Scheduling;
using FlowOS.Web.Components;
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

    // Board EventOrg: the row reads «<mark> Простір Дихання · my space ›» — the studio's own space is the current choice, its role on the right.
    [Fact]
    public void ATenantHolderWhoIsAlsoATeacher_SeesTheRow_WithTheStudiosOwnSpaceAndItsRole()
    {
        var cut = RenderRow(FlowOSRoles.Teacher, tenant: true, studioName: "Простір Дихання", ownName: "Марія Коваленко");

        var row = cut.Find(".wzr-row");
        Assert.Contains("Простір Дихання", row.TextContent);
        Assert.Contains("my space", row.TextContent);
        Assert.Single(row.QuerySelectorAll(".wza--space"));
        Assert.Contains("Organiser", cut.Find(".wzr-label").TextContent);
    }

    [Theory]
    [InlineData(FlowOSRoles.Host, true)]     // Host only: the venue-less page is closed to them by policy
    [InlineData(FlowOSRoles.Teacher, false)] // no studio: lands on the venue-less form and has no choice
    public void SomeoneWithNoChoice_SeesNoRow(string role, bool tenant)
    {
        var cut = RenderRow(role, tenant, studioName: "Студія", ownName: "Особа");

        Assert.Empty(cut.FindAll(".wzr-row"));
    }

    [Fact]
    public void EditMode_HidesTheRow_EvenForSomeoneWithTheChoice()
    {
        var cut = RenderRow(FlowOSRoles.Teacher, tenant: true, studioName: "Студія", ownName: "Особа", hidden: true);

        Assert.Empty(cut.FindAll(".wzr-row"));
    }

    // Board EventOrg: the sheet lists the person first, then the studio's own space; the current one is ticked and the dock is «Назад · Обрати».
    [Fact]
    public void TheSheet_ListsThePersonFirst_ThenTheOwnSpace_WithTheirRoles_AndTicksTheCurrentOne()
    {
        var cut = RenderRow(FlowOSRoles.Teacher, tenant: true, studioName: "Простір Дихання", ownName: "Марія Коваленко");

        cut.Find(".wzr-row").Click();
        var items = cut.FindAll(".wzc-item");

        Assert.Equal(2, items.Count);
        Assert.Contains("Марія Коваленко", items[0].TextContent);
        Assert.Contains("in person", items[0].TextContent);
        Assert.Single(items[0].QuerySelectorAll(".wza--person"));
        Assert.Contains("Простір Дихання", items[1].TextContent);
        Assert.Contains("my space", items[1].TextContent);
        Assert.Single(items[1].QuerySelectorAll(".wza--space"));
        Assert.Contains("✓", items[1].TextContent);
        Assert.DoesNotContain("✓", items[0].TextContent);
        Assert.Equal(["Back", "Choose"], Services.GetRequiredService<ShellDockState>().Current!.Keys!.Select(k => k.Label).ToArray());
    }

    // #9110 — the marks carry the images the studio and the person keep: the studio's logo on the space, the person's own face on «особисто» (media refs are keys, never URLs).
    [Fact]
    public void TheMarks_CarryTheStudiosLogo_AndThePersonsFace()
    {
        var avatars = Substitute.For<FlowOS.Web.Profile.IPersonAvatarClient>();
        avatars.GetAsync(Arg.Any<FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<string?>("face-ref"));
        Services.RemoveAll<FlowOS.Web.Profile.IPersonAvatarClient>();
        Services.AddSingleton(avatars);
        Services.GetRequiredService<FlowOS.Web.Admin.IStudioSettingsClient>()
            .GetAsync(Arg.Any<FlowOS.BuildingBlocks.Domain.Tenancy.TenantId>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<FlowOS.Web.Admin.StudioSettingsDto?>(
                new FlowOS.Web.Admin.StudioSettingsDto("Простір Дихання", null, null, null, null, "Europe/Kyiv", false, false, LogoRef: "logo-ref")));

        var cut = RenderRow(FlowOSRoles.Teacher, tenant: true, studioName: "Простір Дихання", ownName: "Марія Коваленко");

        Assert.Equal("/media/logo-ref", cut.Find(".wzr-row .wza--space img").GetAttribute("src"));
        cut.Find(".wzr-row").Click();
        var items = cut.FindAll(".wzc-item");
        Assert.Equal("/media/face-ref", items[0].QuerySelector(".wza--person img")!.GetAttribute("src"));
        Assert.Equal("/media/logo-ref", items[1].QuerySelector(".wza--space img")!.GetAttribute("src"));
    }

    // #9110 — a studio she may ask carries its logo too; with no logo or face the mark keeps the initials.
    [Fact]
    public void ARequestRow_CarriesTheAskedStudiosLogo_AndAMarkWithoutAnImageKeepsItsInitials()
    {
        Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(ReleaseFlags.SchedulingEventWizardSelf));
        Services.GetRequiredService<FlowOS.Web.Scheduling.IHostingRequestClient>()
            .GetRequestableStudiosAsync(Arg.Any<FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<FlowOS.Web.Scheduling.RequestableStudio>>([new(Guid.NewGuid(), "Йога-лофт «Тиша»", "asked-logo")]));

        var cut = RenderRow(FlowOSRoles.Teacher, tenant: true, studioName: "Простір Дихання", ownName: "Марія Коваленко");

        cut.Find(".wzr-row").Click();
        var items = cut.FindAll(".wzc-item");
        Assert.Equal("/media/asked-logo", items[2].QuerySelector(".wza--space img")!.GetAttribute("src"));
        Assert.Null(items[1].QuerySelector(".wza--space img"));
        Assert.Null(items[0].QuerySelector(".wza--person img"));
        Assert.Contains("ПД", items[1].QuerySelector(".wza--space")!.TextContent);
    }

    // A failed or empty name read must not remove a choice the person has.
    [Fact]
    public void WithoutNames_TheRowStaysUsable_WithTheFallbacks()
    {
        var cut = RenderRow(FlowOSRoles.Teacher, tenant: true, studioName: null, ownName: null);

        Assert.Contains("Space", cut.Find(".wzr-row").TextContent);
        cut.Find(".wzr-row").Click();
        Assert.Contains("Me", cut.FindAll(".wzc-item")[0].TextContent);
    }

    // A tap marks, «Обрати» decides: «Назад» and a tap alone leave the page where it is; «особисто» + «Обрати» goes to the venue-less form, carrying only the date.
    [Fact]
    public void OnlyTheChooseKeyMoves_AndInPersonGoesToTheVenuelessForm_CarryingOnlyTheDate()
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/admin/schedule/new?date=2026-10-12&type=class");
        var cut = RenderRow(FlowOSRoles.Teacher, tenant: true, studioName: "Простір Дихання", ownName: "Марія Коваленко");
        var dock = Services.GetRequiredService<ShellDockState>();

        cut.Find(".wzr-row").Click();
        cut.FindAll(".wzc-item")[0].Click();                      // marks «особисто»
        Assert.DoesNotContain("/practitioner/events/new", nav.Uri);

        cut.InvokeAsync(() => dock.Current!.Keys!.Last().OnClick.InvokeAsync());   // «Обрати»
        Assert.EndsWith("/practitioner/events/new?date=2026-10-12", nav.Uri);
    }

    [Fact]
    public void Back_ClosesTheSheet_AndChangesNothing()
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/admin/schedule/new?date=2026-10-12");
        var cut = RenderRow(FlowOSRoles.Teacher, tenant: true, studioName: "Простір Дихання", ownName: "Марія Коваленко");
        var dock = Services.GetRequiredService<ShellDockState>();

        cut.Find(".wzr-row").Click();
        cut.FindAll(".wzc-item")[0].Click();
        cut.InvokeAsync(() => dock.Current!.Keys!.First().OnClick.InvokeAsync());   // «Назад»

        Assert.Empty(cut.FindAll(".wzc-item"));
        Assert.DoesNotContain("/practitioner/events/new", nav.Uri);
    }

    // Release.Scheduling.EventWizardSelf ON (#7431): «особисто» stays in the wizard and the page learns of it; nothing navigates. With the flag OFF the choice is the
    // venue-less form, byte for byte as before (the test above).
    [Fact]
    public void WithTheFlagOn_ChoosingInPerson_StaysInTheWizard_AndReportsTheOrganiser()
    {
        Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(ReleaseFlags.SchedulingEventWizardSelf));
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/admin/schedule/new?date=2026-10-12");
        var reported = new List<EventOrganiser>();
        var cut = RenderRow(FlowOSRoles.Teacher, tenant: true, studioName: "Простір Дихання", ownName: "Марія Коваленко", onChanged: reported.Add);
        var dock = Services.GetRequiredService<ShellDockState>();

        cut.Find(".wzr-row").Click();
        cut.FindAll(".wzc-item")[0].Click();
        cut.InvokeAsync(() => dock.Current!.Keys!.Last().OnClick.InvokeAsync());   // «Обрати»

        Assert.Equal([EventOrganiser.Self], reported);
        Assert.EndsWith("/admin/schedule/new?date=2026-10-12", nav.Uri);
    }

    [Fact]
    public void WithTheFlagOn_TheRowShowsThePersonWhileSheIsTheOrganiser_AndOwnSpaceReportsBack()
    {
        Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(ReleaseFlags.SchedulingEventWizardSelf));
        var reported = new List<EventOrganiser>();
        var cut = RenderRow(FlowOSRoles.Teacher, tenant: true, studioName: "Простір Дихання", ownName: "Марія Коваленко", organiser: EventOrganiser.Self, onChanged: reported.Add);
        var dock = Services.GetRequiredService<ShellDockState>();

        var row = cut.Find(".wzr-row");
        Assert.Contains("Марія Коваленко", row.TextContent);
        Assert.Contains("in person", row.TextContent);
        Assert.Single(row.QuerySelectorAll(".wza--person"));

        row.Click();
        var items = cut.FindAll(".wzc-item");
        Assert.Contains("✓", items[0].TextContent);                 // the person is the ticked one
        items[1].Click();
        cut.InvokeAsync(() => dock.Current!.Keys!.Last().OnClick.InvokeAsync());
        Assert.Equal([EventOrganiser.OwnSpace], reported);
    }

    [Fact]
    public void ChoosingTheCurrentOrganiserAgain_ReportsNothing()
    {
        Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(ReleaseFlags.SchedulingEventWizardSelf));
        var reported = new List<EventOrganiser>();
        var cut = RenderRow(FlowOSRoles.Teacher, tenant: true, studioName: "Простір Дихання", ownName: "Марія Коваленко", onChanged: reported.Add);
        var dock = Services.GetRequiredService<ShellDockState>();

        cut.Find(".wzr-row").Click();
        cut.FindAll(".wzc-item")[1].Click();                          // the studio's own space, already current
        cut.InvokeAsync(() => dock.Current!.Keys!.Last().OnClick.InvokeAsync());

        Assert.Empty(reported);
    }

    // #7431 S6b (board EventOrg): below the person and the own space, the studios she may ASK — role «by request», the studio's rounded square.
    private static readonly FlowOS.Web.Scheduling.RequestableStudio Asked = new(Guid.NewGuid(), "Йога-лофт «Тиша»", null);

    private void TheseStudiosMayBeAsked() =>
        Services.GetRequiredService<FlowOS.Web.Scheduling.IHostingRequestClient>()
            .GetRequestableStudiosAsync(Arg.Any<FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<FlowOS.Web.Scheduling.RequestableStudio>>([Asked]));

    [Fact]
    public void WithTheFlagOn_TheSheetListsTheStudiosSheMayAsk_AfterTheOwnSpace_AsByRequest()
    {
        Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(ReleaseFlags.SchedulingEventWizardSelf));
        TheseStudiosMayBeAsked();
        var cut = RenderRow(FlowOSRoles.Teacher, tenant: true, studioName: "Простір Дихання", ownName: "Марія Коваленко");

        cut.Find(".wzr-row").Click();
        var items = cut.FindAll(".wzc-item");

        Assert.Equal(3, items.Count);
        Assert.Contains("Йога-лофт «Тиша»", items[2].TextContent);
        Assert.Contains("by request", items[2].TextContent);
        Assert.Single(items[2].QuerySelectorAll(".wza--space"));
    }

    [Fact]
    public void WithTheFlagOff_NoStudioIsOfferedForARequest()
    {
        TheseStudiosMayBeAsked();
        var cut = RenderRow(FlowOSRoles.Teacher, tenant: true, studioName: "Простір Дихання", ownName: "Марія Коваленко");

        cut.Find(".wzr-row").Click();

        Assert.Equal(2, cut.FindAll(".wzc-item").Count);
    }

    [Fact]
    public void ChoosingAStudioToAsk_ReportsThatStudio_AndTheRowThenNamesIt()
    {
        Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(ReleaseFlags.SchedulingEventWizardSelf));
        TheseStudiosMayBeAsked();
        var reported = new List<FlowOS.Web.Scheduling.RequestableStudio>();
        var cut = RenderRow(FlowOSRoles.Teacher, tenant: true, studioName: "Простір Дихання", ownName: "Марія Коваленко", onRequested: reported.Add);
        var dock = Services.GetRequiredService<ShellDockState>();

        cut.Find(".wzr-row").Click();
        cut.FindAll(".wzc-item")[2].Click();
        cut.InvokeAsync(() => dock.Current!.Keys!.Last().OnClick.InvokeAsync());
        Assert.Equal([Asked], reported);

        var asking = RenderRow(FlowOSRoles.Teacher, tenant: true, studioName: "Простір Дихання", ownName: "Марія Коваленко",
            organiser: EventOrganiser.RequestStudio, requestedStudio: Asked.TenantId);
        Assert.Contains("Йога-лофт «Тиша»", asking.Find(".wzr-row").TextContent);
        Assert.Contains("by request", asking.Find(".wzr-row").TextContent);
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderRow(
        string role, bool tenant, bool hidden = false, string? studioName = null, string? ownName = null,
        EventOrganiser organiser = EventOrganiser.OwnSpace, Action<EventOrganiser>? onChanged = null,
        Guid? requestedStudio = null, Action<FlowOS.Web.Scheduling.RequestableStudio>? onRequested = null)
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
            .AddChildContent<EventWizardOrganiserRow>(child => child
                .Add(c => c.Hidden, hidden)
                .Add(c => c.Organiser, organiser)
                .Add(c => c.RequestedStudioId, requestedStudio)
                .Add(c => c.OnRequested, EventCallback.Factory.Create<FlowOS.Web.Scheduling.RequestableStudio>(this, st => onRequested?.Invoke(st)))
                .Add(c => c.OrganiserChanged, EventCallback.Factory.Create<EventOrganiser>(this, o => onChanged?.Invoke(o)))));
    }
}
