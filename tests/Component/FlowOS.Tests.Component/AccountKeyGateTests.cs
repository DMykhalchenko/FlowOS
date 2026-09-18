using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Layout;
using FlowOS.Web.Telegram;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #5137 — the account-key gate. DEC-116/DEC-117: the phone is the account IDENTIFIER, so an account
// whose phone is unconfirmed is held on the settings surface until a channel has proved it.
//
// Every assertion here is written as a PAIR. A test that only proved "an unconfirmed account is held"
// would pass just as well for a gate that holds EVERYONE, which is the more damaging defect of the two
// and the one no user would be able to work around.
public sealed class AccountKeyGateTests : FlowOSTestContext
{
    private const string SettingsWithSecurity = "/me/settings?active=security";

    [Fact]
    public void PhoneUnconfirmed_IsHeldAndSentToTheSurfaceThatCanReleaseIt()
    {
        UseBot(true);

        RenderShell(phoneConfirmed: false);

        Assert.True(Services.GetRequiredService<ShellGateState>().HardGateActive);
        Assert.EndsWith(SettingsWithSecurity, Nav.Uri, StringComparison.Ordinal);
    }

    // The control for the test above, and the reason it means anything: the gate must let a confirmed
    // account through untouched. Without this, a gate that locked every single person would be green.
    [Fact]
    public void PhoneConfirmed_IsNotHeldAtAll()
    {
        UseBot(true);
        var before = Nav.Uri;

        RenderShell(phoneConfirmed: true);

        Assert.False(Services.GetRequiredService<ShellGateState>().HardGateActive);
        Assert.Equal(before, Nav.Uri);
    }

    // A stand with no platform bot renders no binding control, so gating anyway would lock the dock,
    // lock every category and draw no way out — an unsatisfiable trap. Its control is the first test:
    // the SAME unconfirmed account IS held once a bot exists, so this is the bot deciding, not the gate
    // being broken.
    [Fact]
    public void NoPlatformBot_MeansNoGate_EvenForAnUnconfirmedAccount()
    {
        UseBot(false);
        var before = Nav.Uri;

        RenderShell(phoneConfirmed: false);

        Assert.False(Services.GetRequiredService<ShellGateState>().HardGateActive);
        Assert.Equal(before, Nav.Uri);
    }

    // Holding and redirecting are different things, and conflating them loops this layout against
    // itself: the surface that satisfies the gate is rendered by the very layout that enforces it.
    [Fact]
    public void AlreadyOnTheSettingsSurface_StillHeld_ButNotNavigatedAgain()
    {
        UseBot(true);
        Nav.NavigateTo("/me/settings");

        RenderShell(phoneConfirmed: false);

        Assert.True(Services.GetRequiredService<ShellGateState>().HardGateActive);
        Assert.EndsWith("/me/settings", Nav.Uri, StringComparison.Ordinal);
        Assert.DoesNotContain("active=security", Nav.Uri, StringComparison.Ordinal);
    }

    // The escape QA found in review of #5148, and the reason a mount-time check was not enough: the
    // header wordmark links to /calendar, so one click walked a held person straight out. The gate has
    // to re-assert on every navigation, not once per circuit.
    [Fact]
    public void InCircuitNavigation_DoesNotWalkOutOfTheGate()
    {
        UseBot(true);
        RenderShell(phoneConfirmed: false);

        Nav.NavigateTo("/calendar");

        Assert.EndsWith(SettingsWithSecurity, Nav.Uri, StringComparison.Ordinal);
    }

    // Its control. Without it the test above passes for a gate that pins EVERY account to settings
    // forever — which would look like the product being broken and has no workaround.
    [Fact]
    public void InCircuitNavigation_IsFreeForAConfirmedAccount()
    {
        UseBot(true);
        RenderShell(phoneConfirmed: true);

        Nav.NavigateTo("/calendar");

        Assert.EndsWith("/calendar", Nav.Uri, StringComparison.Ordinal);
    }

    private NavigationManager Nav => Services.GetRequiredService<NavigationManager>();

    // Registered before ANY service is resolved — bUnit seals its provider on the first
    // GetRequiredService, and reading Nav counts.
    private void UseBot(bool available) =>
        Services.AddScoped<IPlatformTelegramVerificationClient>(_ => new StubVerificationClient(available));

    private void RenderShell(bool phoneConfirmed)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.Name, "Test user"),
            new(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
        };

        if (phoneConfirmed)
            claims.Add(new Claim(FlowClaimTypes.PhoneConfirmed, "true"));

        var authState = Task.FromResult(
            new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity(claims, "test"))));

        Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<MainLayout>(layout => layout
                .Add(p => p.Body, (RenderFragment)(builder => builder.AddContent(0, "Page body")))));
    }

    private sealed class StubVerificationClient(bool available) : IPlatformTelegramVerificationClient
    {
        public bool IsAvailable => available;

        public Task<PlatformPhoneVerificationInvite> IssueAsync(
            PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult(new PlatformPhoneVerificationInvite("https://t.me/bot?start=stub"));

        public Task<bool> HasActiveBindingAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult(false);

        public Task<bool> DisconnectAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult(false);
    }
}
