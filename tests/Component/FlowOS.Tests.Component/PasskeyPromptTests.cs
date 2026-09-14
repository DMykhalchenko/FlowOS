using System.Security.Claims;
using FlowOS.Web.Account;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// #5619 — passkey offer banner (component-canon §15). Asserts the markup-level contract: offered when
// the gate says yes, absent (not merely hidden) when it says no, and that dismissing calls through to
// IPasskeyPromptClient.DismissAsync rather than only hiding client-side. The gate logic itself (zero
// passkeys AND no active dismissal floor) is covered at the domain layer
// (FlowOSUserTests) and the client layer; this suite only proves the component RENDERS what the client
// tells it to and CALLS what a click should call.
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

    [Fact]
    public void GateSaysOffer_RendersTheBanner()
    {
        UseClient(new FakePasskeyPromptClient(shouldOffer: true));

        var cut = Render<PasskeyPrompt>(p => p.AddCascadingValue(AuthenticatedState()));

        var section = cut.Find("section.pp");
        Assert.Equal("region", section.GetAttribute("role"));
    }

    [Fact]
    public void GateSaysDoNotOffer_RendersNothing()
    {
        UseClient(new FakePasskeyPromptClient(shouldOffer: false));

        var cut = Render<PasskeyPrompt>(p => p.AddCascadingValue(AuthenticatedState()));

        Assert.Empty(cut.Nodes);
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

    [Fact]
    public void Accept_IsPrimary_Dismiss_IsGhost()
    {
        UseClient(new FakePasskeyPromptClient(shouldOffer: true));

        var cut = Render<PasskeyPrompt>(p => p.AddCascadingValue(AuthenticatedState()));

        var accept = cut.Find(".pp-key-primary");
        var dismiss = cut.Find(".pp-key-ghost");

        Assert.Contains("pp-key-primary", accept.ClassList);
        Assert.Contains("pp-key-ghost", dismiss.ClassList);
    }

    [Fact]
    public void Accept_NavigatesToSecuritySettings()
    {
        UseClient(new FakePasskeyPromptClient(shouldOffer: true));

        var cut = Render<PasskeyPrompt>(p => p.AddCascadingValue(AuthenticatedState()));
        var nav = Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>();

        cut.Find(".pp-key-primary").Click();

        Assert.EndsWith("/me/settings?active=security", nav.Uri);
    }

    // The dismissal floor is server-side, not a client-only hide (component-canon §15's one deliberate
    // divergence from InstallPrompt's localStorage) — this proves the click reaches the client.
    [Fact]
    public void Dismiss_CallsTheClientAndHidesTheBanner()
    {
        var client = new FakePasskeyPromptClient(shouldOffer: true);
        UseClient(client);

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
