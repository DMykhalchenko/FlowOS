using System.Security.Claims;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Components.Pages.Student;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;

namespace FlowOS.Tests.Component;

public sealed class SettingsPageTests : FlowOSTestContext
{
    [Fact]
    public void SettingsPage_StudentOnly_ShowsBothActivationCards()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.Name, "student@example.com"),
             new Claim(ClaimTypes.Role, FlowOSRoles.Student)], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(p => p
            .Add(cp => cp.Value, authState)
            .AddChildContent<SettingsPage>());

        // Both role cards present.
        var cards = cut.FindAll(".st-card");
        Assert.Equal(2, cards.Count);

        // Neither card is in the active/already-enrolled state.
        Assert.DoesNotContain("st-card--active", cut.Markup, StringComparison.Ordinal);

        // Settings tab is rendered and active.
        Assert.Contains("me-tab--active", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void SettingsPage_StudentOnly_TeacherSpaceLinkHrefsActivate()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.Name, "student@example.com"),
             new Claim(ClaimTypes.Role, FlowOSRoles.Student)], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(p => p
            .Add(cp => cp.Value, authState)
            .AddChildContent<SettingsPage>());

        // Teacher space link is always rendered; href = /activate when no Teacher role.
        Assert.NotNull(cut.Find("a[href='/activate'].st-space-link"));
    }

    [Fact]
    public void SettingsPage_ActiveTeacher_TeacherSpaceLinkHrefsPractitionerProfile()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.Name, "teacher@example.com"),
             new Claim(ClaimTypes.Role, FlowOSRoles.Student),
             new Claim(ClaimTypes.Role, FlowOSRoles.Teacher)], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(p => p
            .Add(cp => cp.Value, authState)
            .AddChildContent<SettingsPage>());

        // Teacher space link href = /practitioner/profile when Teacher role present.
        Assert.NotNull(cut.Find("a[href='/practitioner/profile'].st-space-link"));
        // Link does NOT carry the locked modifier.
        Assert.DoesNotContain("st-space-link--locked", cut.Find("a[href='/practitioner/profile'].st-space-link").ClassName ?? "");
    }

    [Fact]
    public void SettingsPage_TeacherUser_ShowsTeacherCardAsActive()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.Name, "teacher@example.com"),
             new Claim(ClaimTypes.Role, FlowOSRoles.Student),
             new Claim(ClaimTypes.Role, FlowOSRoles.Teacher)], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(p => p
            .Add(cp => cp.Value, authState)
            .AddChildContent<SettingsPage>());

        // One active card (teacher).
        var activeCards = cut.FindAll(".st-card--active");
        Assert.Single(activeCards);

        // Link to practitioner profile present.
        Assert.NotNull(cut.Find("a[href='/practitioner/profile']"));
    }

    [Fact]
    public void SettingsPage_HostUser_ShowsStudioCardAsActive()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.Name, "host@example.com"),
             new Claim(ClaimTypes.Role, FlowOSRoles.Student),
             new Claim(ClaimTypes.Role, FlowOSRoles.Host)], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(p => p
            .Add(cp => cp.Value, authState)
            .AddChildContent<SettingsPage>());

        // One active card (host/studio).
        var activeCards = cut.FindAll(".st-card--active");
        Assert.Single(activeCards);

        // Link to studio admin present.
        Assert.NotNull(cut.Find("a[href='/admin/crm']"));
    }

    [Fact]
    public void SettingsPage_AllRoles_ShowsBothCardsAsActive()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.Name, "all@example.com"),
             new Claim(ClaimTypes.Role, FlowOSRoles.Student),
             new Claim(ClaimTypes.Role, FlowOSRoles.Teacher),
             new Claim(ClaimTypes.Role, FlowOSRoles.Host)], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(p => p
            .Add(cp => cp.Value, authState)
            .AddChildContent<SettingsPage>());

        var activeCards = cut.FindAll(".st-card--active");
        Assert.Equal(2, activeCards.Count);
    }

    [Fact]
    public void SettingsPage_SecuritySectionLinkPresent()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.Name, "user@example.com")], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(p => p
            .Add(cp => cp.Value, authState)
            .AddChildContent<SettingsPage>());

        Assert.NotNull(cut.Find("a[href='/account/settings/security']"));
    }
}
