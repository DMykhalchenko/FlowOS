using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Admin;
using FlowOS.Web.Components.Pages.Admin.Settings;
using Microsoft.AspNetCore.Authentication;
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
        Services.AddSingleton<IDisciplineTaxonomyReader>(new FakeDisciplineTaxonomyReader());
    }

    [Fact]
    public void SocialSignIn_RendersToggle_OnlyForConfiguredProvider_AndTogglesThroughClient()
    {
        var tenantId = Guid.NewGuid();
        _settingsClient.Settings = new StudioSettingsDto(
            "Studio", null, null, null, null, "UTC", IsGoogleSignInEnabled: true, IsFacebookSignInEnabled: true);
        // Only Google's credentials are configured (its scheme is registered); Facebook is not.
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider("Google"));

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
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider());

        var cut = RenderStudioSettingsPage(tenantId);

        cut.WaitForAssertion(() => Assert.DoesNotContain("Social sign-in", cut.Markup));
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderStudioSettingsPage(Guid tenantId)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Owner"),
            new Claim(ClaimTypes.Role, FlowOSRoles.Host),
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

        public Task<IReadOnlyList<string>> GetDisciplinesWelcomedAsync(TenantId tenantId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<string>>([]);

        public Task SetDisciplinesWelcomedAsync(TenantId tenantId, string actor, IReadOnlyList<string> disciplines, CancellationToken cancellationToken)
            => Task.CompletedTask;
    }

    private sealed class FakeDisciplineTaxonomyReader : IDisciplineTaxonomyReader
    {
        private static readonly IReadOnlyList<DisciplineTaxonomyEntry> Entries =
        [
            new("Hatha Yoga", "Earth"),
            new("Vinyasa", "Wood"),
            new("Yin Yoga", "Metal"),
        ];

        public bool TryGetElement(string disciplineName, out string element)
        {
            foreach (var e in Entries)
            {
                if (string.Equals(e.Name, disciplineName, StringComparison.OrdinalIgnoreCase))
                {
                    element = e.Element;
                    return true;
                }
            }
            element = string.Empty;
            return false;
        }

        public IReadOnlyList<DisciplineTaxonomyEntry> GetAll() => Entries;
    }

}
