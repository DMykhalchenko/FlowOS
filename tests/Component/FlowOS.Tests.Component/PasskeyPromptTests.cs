using System.Security.Claims;
using FlowOS.Web.Account;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// #5619 — passkey offer banner (component-canon §15). Asserts the markup-level contract: offered when
// the gate says yes, absent (not merely hidden) when it says no, that the reveal additionally waits for
// CookieConsent's decided state (the collision caught live — both are bottom-anchored banners in the
// identical rectangle), and that dismissing calls through to IPasskeyPromptClient.DismissAsync rather
// than only hiding client-side. The gate logic itself (zero passkeys AND no active dismissal floor) is
// covered at the domain layer (FlowOSUserTests); this suite only proves the component RENDERS what the
// client/JS bridge tell it to and CALLS what a click should call.
public sealed class PasskeyPromptTests : FlowOSTestContext
{
    private static readonly Guid UserId = Guid.NewGuid();

    private void UseClient(FakePasskeyPromptClient client) =>
        Services.AddScoped<IPasskeyPromptClient>(_ => client);

    private static Task<AuthenticationState> AuthenticatedState()
    {
        var identity = new ClaimsIdentity(
        [
            new Claim(ClaimTypes.NameIdentifier, UserId.ToString())
        ], authenticationType: "Test");
        return Task.FromResult(new AuthenticationState(new ClaimsPrincipal(identity)));
    }

    // The common case for every test below that expects the banner visible: consent already decided
    // (a returning visitor, or CookieConsent already resolved earlier this circuit) — matching what
    // shipped broken until caught live (#5619): a NOT-yet-decided consent must withhold the reveal, and
    // that is asserted separately by ConsentNotYetDecided_WithholdsTheBanner below.
    private void SetConsentDecided(bool decided)
    {
        SetDeviceCan(true);
        JSInterop.Setup<bool>("flowosPasskeyPrompt.isConsentDecided").SetResult(decided);
    }

    private void SetDeviceCan(bool can)
    {
        JSInterop.Setup<bool>("flowosPasskeyPrompt.deviceCanHoldPasskey").SetResult(can);
        JSInterop.SetupVoid("flowosPasskeyPrompt.onAdded", _ => true).SetVoidResult();
    }

    [Fact]
    public void GateSaysOffer_ConsentDecided_RendersTheBanner()
    {
        UseClient(new FakePasskeyPromptClient(shouldOffer: true));
        SetConsentDecided(true);

        var cut = Render<PasskeyPrompt>(p => p.AddCascadingValue(AuthenticatedState()));

        var section = cut.Find("section.pp");
        Assert.Equal("dialog", section.GetAttribute("role"));
    }

    [Fact]
    public void GateSaysDoNotOffer_RendersNothing()
    {
        // No JSInterop setup at all — a refused server-side gate must never even ask the JS bridge
        // whether consent is decided. bUnit's JSInterop is Strict by default in this suite, so an
        // unexpected call would fail this test on its own; that is the actual proof, not a comment.
        UseClient(new FakePasskeyPromptClient(shouldOffer: false));

        var cut = Render<PasskeyPrompt>(p => p.AddCascadingValue(AuthenticatedState()));

        Assert.Empty(cut.Nodes);
    }

    // #11152 — the browser already gone (JSDisconnectedException) or a page without the prompt script (JSException) while the first render asks it
    // whether consent is decided: the offer stays withheld and the circuit lives; before, the exception escaped OnAfterRenderAsync.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WhenTheConsentQuestionCannotBeAsked_TheBannerIsWithheldAndNothingThrows(bool circuitGone)
    {
        UseClient(new FakePasskeyPromptClient(shouldOffer: true));
        SetDeviceCan(true);
        Exception failure = circuitGone ? new Microsoft.JSInterop.JSDisconnectedException("circuit already gone") : new Microsoft.JSInterop.JSException("flowosPasskeyPrompt is not defined");
        JSInterop.Setup<bool>("flowosPasskeyPrompt.isConsentDecided").SetException(failure);

        var cut = Render<PasskeyPrompt>(p => p.AddCascadingValue(AuthenticatedState()));

        Assert.Empty(cut.FindAll("section.pp"));
    }

    // No AuthenticationStateTask at all (unauthenticated/anonymous render) must not throw and must
    // render nothing — same posture as every gated system surface in this file.
    [Fact]
    public void NoAuthenticationState_RendersNothing()
    {
        UseClient(new FakePasskeyPromptClient(shouldOffer: true));

        var cut = Render<PasskeyPrompt>();

        Assert.Empty(cut.Nodes);
    }

    // The collision this test exists to prevent (#5619, caught live): the server-side gate passing is
    // NOT enough — CookieConsent occupies the identical rectangle at a higher z-index, so revealing
    // before consent is decided would render the offer correctly and bury it, unreadable.
    [Fact]
    public void ConsentNotYetDecided_WithholdsTheBanner()
    {
        UseClient(new FakePasskeyPromptClient(shouldOffer: true));
        SetConsentDecided(false);
        JSInterop.SetupVoid("flowosPasskeyPrompt.onConsentChanged", _ => true);

        var cut = Render<PasskeyPrompt>(p => p.AddCascadingValue(AuthenticatedState()));

        Assert.Empty(cut.Nodes);
    }

    // Once consent.js fires flowos:consent-changed, passkey-prompt.js calls this JSInvokable back —
    // simulated directly here (bUnit cannot dispatch a real browser event) to prove the component
    // reveals itself in response rather than needing a fresh mount.
    [Fact]
    public void ConsentDecidedLater_RevealsTheBanner()
    {
        UseClient(new FakePasskeyPromptClient(shouldOffer: true));
        SetConsentDecided(false);
        JSInterop.SetupVoid("flowosPasskeyPrompt.onConsentChanged", _ => true);

        var cut = Render<PasskeyPrompt>(p => p.AddCascadingValue(AuthenticatedState()));
        Assert.Empty(cut.Nodes);

        cut.Instance.OnConsentDecided();

        var section = cut.Find("section.pp");
        Assert.Equal("dialog", section.GetAttribute("role"));
    }

    [Fact]
    public void Accept_IsPrimary_Dismiss_IsGhost()
    {
        UseClient(new FakePasskeyPromptClient(shouldOffer: true));
        SetConsentDecided(true);

        var cut = Render<PasskeyPrompt>(p => p.AddCascadingValue(AuthenticatedState()));

        var accept = cut.Find(".pp-key-primary");
        var dismiss = cut.Find(".pp-key-ghost");

        Assert.Contains("pp-key-primary", accept.ClassList);
        Assert.Contains("pp-key-ghost", dismiss.ClassList);
    }

    // The ceremony is passkey.js's: the key carries its trigger, so it starts inside the tap, and stays on the offer.
    [Fact]
    public void Accept_IsThePasskeyScriptsRegisterTrigger_AndSuccessSaysDone()
    {
        UseClient(new FakePasskeyPromptClient(shouldOffer: true));
        SetConsentDecided(true);

        var cut = Render<PasskeyPrompt>(p => p.AddCascadingValue(AuthenticatedState()));
        var add = cut.Find(".pp-key-primary");
        Assert.Equal("register", add.GetAttribute("data-passkey"));
        Assert.True(add.HasAttribute("data-passkey-stay"));

        cut.Instance.OnPasskeyAdded();

        cut.WaitForAssertion(() => Assert.Equal("Done. Passkey added", cut.Find(".pp-title").TextContent));
        Assert.Empty(cut.FindAll(".pp-key-ghost"));
        cut.Find(".pp-key-primary").Click();
        Assert.Empty(cut.FindAll("section.pp"));
    }

    // D52-A1 — a device with no built-in authenticator is offered nothing, and consent is not even asked about.
    [Fact]
    public void ADeviceThatCannotHoldAPasskey_IsOfferedNothing()
    {
        UseClient(new FakePasskeyPromptClient(shouldOffer: true));
        SetDeviceCan(false);

        var cut = Render<PasskeyPrompt>(p => p.AddCascadingValue(AuthenticatedState()));

        Assert.Empty(cut.FindAll("section.pp"));
    }

    // D52-A1 — «Пізніше» holds for 30 days.
    [Fact]
    public void Later_HoldsForThirtyDays() => Assert.Equal(TimeSpan.FromDays(30), PasskeyPromptClient.DismissalFloor);

    // The dismissal floor is server-side, not a client-only hide (component-canon §15's one deliberate
    // divergence from InstallPrompt's localStorage) — this proves the click reaches the client.
    [Fact]
    public void Dismiss_CallsTheClientAndHidesTheBanner()
    {
        var client = new FakePasskeyPromptClient(shouldOffer: true);
        UseClient(client);
        SetConsentDecided(true);

        var cut = Render<PasskeyPrompt>(p => p.AddCascadingValue(AuthenticatedState()));
        cut.Find(".pp-key-ghost").Click();

        Assert.Equal(UserId, Assert.Single(client.DismissedFor));
        Assert.Empty(cut.Nodes);
    }

    private sealed class FakePasskeyPromptClient(bool shouldOffer) : IPasskeyPromptClient
    {
        public List<Guid> DismissedFor { get; } = [];

        public Task<bool> ShouldOfferAsync(Guid userId, CancellationToken cancellationToken) =>
            Task.FromResult(shouldOffer);

        public Task DismissAsync(Guid userId, CancellationToken cancellationToken)
        {
            DismissedFor.Add(userId);
            return Task.CompletedTask;
        }
    }
}
