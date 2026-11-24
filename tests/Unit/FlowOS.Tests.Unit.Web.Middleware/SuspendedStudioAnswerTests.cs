// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Practitioner.Application.Hiding;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Web.ClassCatalogue;
using FlowOS.Web.Components;
using FlowOS.Web.ContentHub;
using FlowOS.Web.Help;
using FlowOS.Web.Localization;
using FlowOS.Web.Middleware;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Middleware;

// D32-K-E3 (DEC-292, #7532) — the home of a SUSPENDED space is reached (its page tells the visitor «зараз не приймає записи»); every deeper address of it stays the public 404, a withheld review account stays
// invisible even when suspended, and an unknown slug is still a 404. Each refusal has its control in the same class: an active studio still passes, so «404» is a decision and not a middleware that refuses everything.
public sealed class SuspendedStudioAnswerTests
{
    private sealed class KeyLocalizer : IStringLocalizer<PublicResource>
    {
        public LocalizedString this[string name] => new(name, name);
        public LocalizedString this[string name, params object[] arguments] => new(name, name);
        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => [];
    }

    private sealed class NoClassActivity : FlowOS.Web.SEO.IPublicClassActivity
    {
        public Task<FlowOS.Web.SEO.PublicClassActivity> GetAsync(CancellationToken cancellationToken) =>
            Task.FromResult(new FlowOS.Web.SEO.PublicClassActivity(new HashSet<Guid>(), new HashSet<Guid>()));
    }

    private static async Task<(DefaultHttpContext Context, bool Reached)> Run(string path, TenantStatus status, bool withheld = false)
    {
        var tenant = Tenant.Create(TenantId.New(), "Off Studio", "off-studio");
        if (status == TenantStatus.Suspended)
            tenant.Suspend("test", "unpaid subscription", new DateTimeOffset(2026, 11, 24, 9, 0, 0, TimeSpan.Zero));

        var tenants = Substitute.For<ITenantRepository>();
        tenants.FindBySlugAsync("off-studio", Arg.Any<CancellationToken>()).Returns(tenant);

        var gate = Substitute.For<IWithheldTenants>();
        gate.IsWithheldAsync(tenant.Id, Arg.Any<CancellationToken>()).Returns(withheld);

        var context = new DefaultHttpContext { RequestServices = new ServiceCollection().BuildServiceProvider() };
        context.Request.Path = path;
        context.Response.Body = new MemoryStream();

        var reached = false;
        var middleware = new PublicSurfaceExistenceMiddleware(_ =>
        {
            reached = true;
            return Task.CompletedTask;
        });

        await middleware.InvokeAsync(
            context, tenants, Substitute.For<IPractitionerProfileRepository>(), Substitute.For<IPublicContentClient>(),
            Substitute.For<IPublicPlatformContentClient>(), Substitute.For<IHelpCatalogue>(), Substitute.For<FlowOS.Web.Guides.IGuideCatalogue>(), Substitute.For<IPractitionerHiddenActors>(),
            Substitute.For<IClassCatalogueResolver>(), Substitute.For<ICityReference>(), Substitute.For<ICatalogueReader>(),
            gate, new KeyLocalizer(), new NoClassActivity());

        return (context, reached);
    }

    [Theory]
    [InlineData("/s/off-studio")]
    [InlineData("/s/off-studio/")]
    public async Task TheHomeOfASuspendedSpace_IsReached_NotA404(string path)
    {
        var (context, reached) = await Run(path, TenantStatus.Suspended);

        Assert.True(reached);
        Assert.NotEqual(404, context.Response.StatusCode);
    }

    [Theory]
    [InlineData("/s/off-studio/classes")]
    [InlineData("/s/off-studio/shop")]
    public async Task EveryDeeperAddressOfASuspendedSpace_StaysThePublic404(string path)
    {
        var (context, reached) = await Run(path, TenantStatus.Suspended);

        Assert.Equal(404, context.Response.StatusCode);
        Assert.False(reached);
    }

    [Fact]
    public async Task ASuspendedSpaceThatIsWithheld_IsA404_EvenOnItsHome()
    {
        var (context, reached) = await Run("/s/off-studio", TenantStatus.Suspended, withheld: true);

        Assert.Equal(404, context.Response.StatusCode);
        Assert.False(reached);
    }

    // The controls: the same addresses of an ACTIVE studio pass, so the 404s above are decided, and an unknown slug is still a 404.
    [Theory]
    [InlineData("/s/off-studio")]
    [InlineData("/s/off-studio/classes")]
    public async Task AnActiveStudio_IsReached_OnTheSameAddresses(string path)
    {
        var (_, reached) = await Run(path, TenantStatus.Active);

        Assert.True(reached);
    }

    [Fact]
    public async Task AnUnknownSlug_IsStillA404()
    {
        var (context, reached) = await Run("/s/nobody-here", TenantStatus.Suspended);

        Assert.Equal(404, context.Response.StatusCode);
        Assert.False(reached);
    }
}
