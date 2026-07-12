using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Places;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Web.Admin;
using FlowOS.Web.Components.Pages.Admin;
using FlowOS.Web.Practitioner;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #2040 — the studio-side practitioner discovery renders flat line-rows on tone (§0 law 3: never
// bordered/rounded cards), a Common.AccessUnavailable state for a missing tenant (not a silent
// redirect), and localized copy.
public sealed class PractitionerBrowsePageTests : FlowOSTestContext
{
    private readonly FakeDiscoverClient _discover = new();
    private readonly FakeStudioSettingsClient _settings = new();

    public PractitionerBrowsePageTests()
    {
        Services.AddSingleton<IDiscoverClient>(_discover);
        Services.AddSingleton<IStudioSettingsClient>(_settings);
    }

    [Fact]
    public void RendersPractitioners_AsFlatLineRows_NotBorderedCards()
    {
        _settings.Welcomed = ["Yoga"];
        _discover.Results =
        [
            new PractitionerSearchResultReadModel(Guid.NewGuid(), "Ada Practitioner", "ada",
                [new DisciplineSearchItemDto("Yoga", "wood")]),
        ];

        var cut = RenderPage(Guid.NewGuid());

        cut.WaitForAssertion(() => Assert.Contains("Ada Practitioner", cut.Markup));
        Assert.Contains("pb-row", cut.Markup);        // flat line-row
        Assert.Contains("flow-el-dot", cut.Markup);   // element dot, not a coloured card tag
        Assert.DoesNotContain("pb-card", cut.Markup);  // no bordered card grid (§0)
        Assert.DoesNotContain("disc-tag", cut.Markup);
    }

    [Fact]
    public void MissingTenant_ShowsAccessUnavailable_NotSilentRedirect()
    {
        var cut = RenderPage(tenantId: null);

        cut.WaitForAssertion(() => Assert.Contains("flow-state-panel", cut.Markup));
        Assert.DoesNotContain("pb-row", cut.Markup);
    }

    [Fact]
    public void NoWelcomedDisciplines_ShowsConfigurePrompt()
    {
        _settings.Welcomed = [];

        var cut = RenderPage(Guid.NewGuid());

        cut.WaitForAssertion(() => Assert.Contains("pb-configure", cut.Markup));
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage(Guid? tenantId)
    {
        var claims = new List<Claim> { new(ClaimTypes.Name, "Host") };
        if (tenantId is { } id)
            claims.Add(new Claim("tenant_id", id.ToString()));

        var user = new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<PractitionerBrowsePage>());
    }

    private sealed class FakeDiscoverClient : IDiscoverClient
    {
        public IReadOnlyList<PractitionerSearchResultReadModel> Results { get; set; } = [];

        public Task<IReadOnlyList<PractitionerSearchResultReadModel>> SearchPractitionersAsync(
            IReadOnlyList<string>? elements, IReadOnlyList<string>? disciplines, int pageSize, CancellationToken ct)
            => Task.FromResult(Results);

        public Task<IReadOnlyList<SpaceSearchResultDto>> SearchSpacesAsync(
            IReadOnlyList<string>? disciplineNames, CancellationToken ct)
            => throw new NotSupportedException();
    }

    private sealed class FakeStudioSettingsClient : IStudioSettingsClient
    {
        public IReadOnlyList<string> Welcomed { get; set; } = [];

        public Task<string?> GetSlugAsync(TenantId tenantId, CancellationToken ct) => Task.FromResult<string?>("demo-studio");


        public Task<IReadOnlyList<string>> GetDisciplinesWelcomedAsync(TenantId tenantId, CancellationToken cancellationToken)
            => Task.FromResult(Welcomed);

        public Task<StudioSettingsDto?> GetAsync(TenantId tenantId, CancellationToken cancellationToken)
            => Task.FromResult<StudioSettingsDto?>(null);

        public Task UpdateAsync(TenantId tenantId, string actor, string? streetAddress, string? addressLocality, string? telephone, string? googleBusinessProfileUrl, string timeZoneId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task SetGoogleSignInEnabledAsync(TenantId tenantId, string actor, bool enabled, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task SetFacebookSignInEnabledAsync(TenantId tenantId, string actor, bool enabled, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task SetDisciplinesWelcomedAsync(TenantId tenantId, string actor, IReadOnlyList<string> disciplines, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }
}
