using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #3840 — install prompt (component-canon §13). These assert the canon INVARIANTS at the markup
// level and the engagement-signal contract with install-prompt.js: default-hidden markup, the
// data-install-* hooks the JS needs, and that the JS is notified only after the SECOND in-app
// navigation, never the first (spec: "never on first paint"). The beforeinstallprompt capture,
// dismissal/installed persistence and consent-decided gate all live in install-prompt.js and are
// verified live (cdpshot/claims), not here.
public sealed class InstallPromptTests : FlowOSTestContext
{
    [Fact]
    public void Section_IsHiddenByDefault_ShownOnlyByInstallPromptJs()
    {
        var cut = Render<InstallPrompt>();

        var section = cut.Find("section[data-install-prompt]");
        Assert.True(section.HasAttribute("hidden"));
        Assert.Equal("region", section.GetAttribute("role"));
    }

    [Fact]
    public void AcceptAndDismiss_HooksArePresent()
    {
        var cut = Render<InstallPrompt>();

        Assert.NotNull(cut.Find("[data-install-accept]"));
        Assert.NotNull(cut.Find("[data-install-dismiss]"));
    }

    [Fact]
    public void Accept_IsPrimary_Dismiss_IsGhost()
    {
        var cut = Render<InstallPrompt>();

        var accept = cut.Find("[data-install-accept]");
        var dismiss = cut.Find("[data-install-dismiss]");

        Assert.Contains("ip-key-primary", accept.ClassList);
        Assert.DoesNotContain("ip-key-ghost", accept.ClassList);
        Assert.Contains("ip-key-ghost", dismiss.ClassList);
        Assert.DoesNotContain("ip-key-primary", dismiss.ClassList);
    }

    [Fact]
    // #3936 review fix (P2) — "did not throw" was NOT an assertion here. `InstallPrompt.razor`'s
    // `OnLocationChanged` calls `_ = JS.InvokeVoidAsync(...)`: the discard drops the ValueTask bUnit's
    // strict mode faults on an unconfigured call, so the fault never propagated to this test. Proven
    // by mutation: changing the component's `_navigationCount < 2` threshold to `< 1` (notify on the
    // FIRST navigation) left this test green. The positive assertion below — zero recorded
    // invocations — reads bUnit's own invocation log directly and does not depend on the discarded
    // task being observed, so it actually fails on that mutation.
    public void FirstNavigation_DoesNotNotifyEngagement()
    {
        JSInterop.Mode = Bunit.JSRuntimeMode.Strict;
        // No Setup for flowosInstallPrompt.notifyEngagement — belt-and-braces with the assertion below;
        // either would now catch an early call, but the invocation-log read is the one that actually does.
        var cut = Render<InstallPrompt>();

        var navigation = Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo("calendar");

        Assert.NotNull(cut.Find("section[data-install-prompt]"));
        Assert.Empty(JSInterop.Invocations);
    }

    [Fact]
    public void SecondNavigation_NotifiesEngagement_ExactlyOnce()
    {
        var invocation = JSInterop.SetupVoid("flowosInstallPrompt.notifyEngagement");
        Render<InstallPrompt>();

        var navigation = Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo("calendar");
        navigation.NavigateTo("me/feed");

        Assert.Single(JSInterop.Invocations, i => i.Identifier == "flowosInstallPrompt.notifyEngagement");

        // A THIRD navigation must not notify again — the signal fires once per circuit, not once per
        // navigation past the threshold (install-prompt.js's own show/hide state, not a repeat trigger).
        navigation.NavigateTo("me/profile");
        Assert.Single(JSInterop.Invocations, i => i.Identifier == "flowosInstallPrompt.notifyEngagement");
    }
}
