using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Admin;
using FlowOS.Web.Components.Pages.Admin.Settings;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Radzen;

namespace FlowOS.Tests.Component;

public sealed class StudioSettingsPageTests : FlowOSTestContext
{
    private readonly FakeStudioSettingsClient _settingsClient = new();

    public StudioSettingsPageTests()
    {
        Services.AddRadzenComponents();
        Services.AddSingleton<IStudioSettingsClient>(_settingsClient);
    }

    [Fact]
    public void SocialSignIn_RendersToggle_OnlyForConfiguredProvider_AndTogglesThroughClient()
    {
        var tenantId = Guid.NewGuid();
        _settingsClient.Settings = new StudioSettingsDto(
            "Studio", null, null, null, null, "UTC", IsGoogleSignInEnabled: true, IsFacebookSignInEnabled: true);
        // Only Google's credentials are configured (its scheme is registered); Facebook is not.
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeSchemeProvider("Google"));

        var cut = RenderStudioSettingsPage(tenantId);

        cut.WaitForAssertion(() =>
        {
            // Google provider row renders with an interactive toggle.
            Assert.Contains("Google", cut.Markup);
            Assert.Contains("Disable", cut.Markup);
            // Facebook is not configured → no provider row / no fake toggle.
            Assert.DoesNotContain("Facebook", cut.Markup);
            // No legacy server-side form-post path.
            Assert.DoesNotContain("/account/google-sign-in-enabled", cut.Markup);
        });

        cut.FindAll("button").First(b => b.TextContent.Contains("Disable", StringComparison.OrdinalIgnoreCase)).Click();

        cut.WaitForAssertion(() => Assert.False(_settingsClient.GoogleEnabled));
    }

    [Fact]
    public void SocialSignIn_PanelHidden_WhenNoProviderConfigured()
    {
        var tenantId = Guid.NewGuid();
        _settingsClient.Settings = new StudioSettingsDto(
            "Studio", null, null, null, null, "UTC", IsGoogleSignInEnabled: true, IsFacebookSignInEnabled: true);
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeSchemeProvider());

        var cut = RenderStudioSettingsPage(tenantId);

        cut.WaitForAssertion(() => Assert.DoesNotContain("Social sign-in", cut.Markup));
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderStudioSettingsPage(Guid tenantId)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Owner"),
            new Claim(ClaimTypes.Role, FlowOSRoles.StudioOwner),
            new Claim("tenant_id", tenantId.ToString())
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<StudioSettingsPage>());
    }

    private sealed class FakeStudioSettingsClient : IStudioSettingsClient
    {
        public StudioSettingsDto? Settings { get; set; }
        public bool? GoogleEnabled { get; private set; }
        public bool? FacebookEnabled { get; private set; }

        public Task<StudioSettingsDto?> GetAsync(TenantId tenantId, CancellationToken cancellationToken)
        {
            if (GoogleEnabled is { } g && Settings is not null)
                Settings = Settings with { IsGoogleSignInEnabled = g };
            if (FacebookEnabled is { } f && Settings is not null)
                Settings = Settings with { IsFacebookSignInEnabled = f };
            return Task.FromResult(Settings);
        }

        public Task UpdateAsync(TenantId tenantId, string actor, string? streetAddress, string? addressLocality, string? telephone, string? googleBusinessProfileUrl, string timeZoneId, CancellationToken cancellationToken)
            => Task.CompletedTask;

        public Task SetGoogleSignInEnabledAsync(TenantId tenantId, string actor, bool enabled, CancellationToken cancellationToken)
        {
            GoogleEnabled = enabled;
            return Task.CompletedTask;
        }

        public Task SetFacebookSignInEnabledAsync(TenantId tenantId, string actor, bool enabled, CancellationToken cancellationToken)
        {
            FacebookEnabled = enabled;
            return Task.CompletedTask;
        }
    }

    private sealed class FakeSchemeProvider : IAuthenticationSchemeProvider
    {
        private readonly List<AuthenticationScheme> _schemes;

        public FakeSchemeProvider(params string[] names) =>
            _schemes = [.. names.Select(n => new AuthenticationScheme(n, n, typeof(CookieAuthenticationHandler)))];

        public Task<IEnumerable<AuthenticationScheme>> GetAllSchemesAsync() =>
            Task.FromResult<IEnumerable<AuthenticationScheme>>(_schemes);

        public Task<AuthenticationScheme?> GetSchemeAsync(string name) =>
            Task.FromResult(_schemes.FirstOrDefault(s => s.Name == name));

        public Task<IEnumerable<AuthenticationScheme>> GetRequestHandlerSchemesAsync() =>
            Task.FromResult<IEnumerable<AuthenticationScheme>>([]);

        public Task<AuthenticationScheme?> GetDefaultAuthenticateSchemeAsync() => Task.FromResult<AuthenticationScheme?>(null);
        public Task<AuthenticationScheme?> GetDefaultChallengeSchemeAsync() => Task.FromResult<AuthenticationScheme?>(null);
        public Task<AuthenticationScheme?> GetDefaultForbidSchemeAsync() => Task.FromResult<AuthenticationScheme?>(null);
        public Task<AuthenticationScheme?> GetDefaultSignInSchemeAsync() => Task.FromResult<AuthenticationScheme?>(null);
        public Task<AuthenticationScheme?> GetDefaultSignOutSchemeAsync() => Task.FromResult<AuthenticationScheme?>(null);
        public void AddScheme(AuthenticationScheme scheme) { }
        public void RemoveScheme(string name) { }
    }
}
