// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Infrastructure.Catalogue;
using FlowOS.Modules.Practitioner.Application.Hiding;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Web.ClassCatalogue;
using FlowOS.Web.ContentHub;
using FlowOS.Web.Help;
using FlowOS.Web.Localization;
using FlowOS.Web.Middleware;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Middleware;

// #9976 layer 4 — the answer of a catalogue page is its resolved state, written ahead of Blazor (a non-2xx status set inside an interactive render loses its body, #3719): Absent — or an address that
// names no page — is a 404; Thin answers and says «noindex, follow» in a header too; an Indexable page says nothing; an address that is not the page's own canonical one moves to it permanently.
// Each refusal carries its positive control (the Indexable page that reaches Blazor) in the same class.
public sealed class ClassCatalogueStateAnswerTests
{
    private static readonly JsonCityReference Cities = JsonCityReference.FromJson("""
        { "version": "v1", "cities": [ { "slug": "kyiv", "nameUk": "Київ", "locativeUk": "у Києві", "aliases": [],
          "districts": [ { "slug": "podil", "nameUk": "Поділ", "locativeUk": "на Подолі" } ] } ] }
        """);

    private static readonly JsonCatalogueReader Catalogue = JsonCatalogueReader.FromJson("""
        { "version": "v4",
          "directions": [ { "key": "movement-body", "nameUk": "Рух", "nameEn": "Movement", "families": [
              { "key": "yoga", "nameUk": "Йога", "nameEn": "Yoga", "classesOfUk": "з йоги" } ] } ],
          "disciplines": [ { "name": "Vinyasa", "element": "Wood", "nameUk": "Віньяса", "nameEn": "Vinyasa", "direction": "movement-body", "family": "yoga" } ] }
        """);

    // PublicResource is internal, so it cannot be proxied; the key itself is the text, which is all a 404 body needs here.
    private sealed class KeyLocalizer : IStringLocalizer<PublicResource>
    {
        public LocalizedString this[string name] => new(name, name);

        public LocalizedString this[string name, params object[] arguments] => new(name, name);

        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => [];
    }

    private sealed class FixedResolver(ClassCataloguePageState state) : IClassCatalogueResolver
    {
        public Task<ClassCatalogueResolution> ResolveAsync(ClassCatalogueTarget target, CancellationToken cancellationToken) =>
            Task.FromResult(new ClassCatalogueResolution(target, state, state == ClassCataloguePageState.Absent ? 0 : 12, 4));

        public Task<IReadOnlyList<ClassCatalogueResolution>> ResolveAllAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ClassCatalogueResolution>>([]);
    }

    private static async Task<(DefaultHttpContext Context, bool ReachedBlazor)> RunAsync(string path, ClassCataloguePageState state)
    {
        var context = new DefaultHttpContext();
        context.Request.Path = path;
        context.Response.Body = new MemoryStream();
        var reached = false;
        var middleware = new PublicSurfaceExistenceMiddleware(_ =>
        {
            reached = true;
            return Task.CompletedTask;
        });
        var localizer = new KeyLocalizer();

        await middleware.InvokeAsync(
            context, Substitute.For<ITenantRepository>(), Substitute.For<IPractitionerProfileRepository>(), Substitute.For<IPublicContentClient>(),
            Substitute.For<IPublicPlatformContentClient>(), Substitute.For<IHelpCatalogue>(), Substitute.For<FlowOS.Web.Guides.IGuideCatalogue>(), Substitute.For<IPractitionerHiddenActors>(),
            new FixedResolver(state), Cities, Catalogue, Substitute.For<IWithheldTenants>(), localizer, new NoClassActivity());

        return (context, reached);
    }

    [Theory]
    [InlineData("/classes")]
    [InlineData("/classes/kyiv")]
    [InlineData("/classes/kyiv/yoga")]
    [InlineData("/classes/online/yoga")]
    [InlineData("/classes/kyiv/yoga/podil")]
    public async Task AnAbsentPage_Answers404_AheadOfBlazor(string path)
    {
        var (context, reached) = await RunAsync(path, ClassCataloguePageState.Absent);

        Assert.Equal(404, context.Response.StatusCode);
        Assert.False(reached);
    }

    [Theory]
    [InlineData("/classes/atlantis")]
    [InlineData("/classes/kyiv/knitting")]
    [InlineData("/classes/online")]
    [InlineData("/classes/kyiv/yoga/atlantis")]
    [InlineData("/classes/online/yoga/podil")]
    public async Task AnAddressThatNamesNoPage_Answers404_EvenWhenEveryPageThereIsIsIndexable(string path)
    {
        var (context, reached) = await RunAsync(path, ClassCataloguePageState.Indexable);

        Assert.Equal(404, context.Response.StatusCode);
        Assert.False(reached);
    }

    [Fact]
    public async Task AThinPage_ReachesBlazor_AndSaysNoindexFollowInAHeader()
    {
        var (context, reached) = await RunAsync("/classes/kyiv/yoga", ClassCataloguePageState.Thin);

        Assert.True(reached);
        Assert.Equal("noindex, follow", context.Response.Headers["X-Robots-Tag"].ToString());
    }

    // #10317 — a district page answers by the same rule: Thin says so in a header, Indexable says nothing.
    [Fact]
    public async Task AThinDistrictPage_ReachesBlazor_AndSaysNoindexFollowInAHeader()
    {
        var (context, reached) = await RunAsync("/classes/kyiv/yoga/podil", ClassCataloguePageState.Thin);

        Assert.True(reached);
        Assert.Equal("noindex, follow", context.Response.Headers["X-Robots-Tag"].ToString());
    }

    [Fact]
    public async Task AnIndexablePage_ReachesBlazor_AndSaysNothingToACrawler()
    {
        var (context, reached) = await RunAsync("/classes/kyiv/yoga", ClassCataloguePageState.Indexable);

        Assert.True(reached);
        Assert.Equal(200, context.Response.StatusCode);
        Assert.False(context.Response.Headers.ContainsKey("X-Robots-Tag"));
    }

    [Theory]
    [InlineData("/classes/Kyiv/Yoga", "/classes/kyiv/yoga")]
    [InlineData("/classes/kyiv/yoga/", "/classes/kyiv/yoga")]
    [InlineData("/classes/KYIV", "/classes/kyiv")]
    [InlineData("/classes/kyiv/yoga/Podil", "/classes/kyiv/yoga/podil")]
    public async Task AnAddressThatIsNotTheCanonicalOne_MovesToItPermanently(string requested, string canonical)
    {
        var (context, reached) = await RunAsync(requested, ClassCataloguePageState.Indexable);

        Assert.Equal(301, context.Response.StatusCode);
        Assert.Equal(canonical, context.Response.Headers.Location.ToString());
        Assert.False(reached);
    }

    [Fact]
    public async Task AnAddressThatIsNotTheCatalogue_IsLeftToTheOtherRoutes()
    {
        var (context, reached) = await RunAsync("/classes-of-the-future", ClassCataloguePageState.Absent);

        Assert.True(reached);
        Assert.Equal(200, context.Response.StatusCode);
    }

    private sealed class NoClassActivity : FlowOS.Web.SEO.IPublicClassActivity
    {
        public Task<FlowOS.Web.SEO.PublicClassActivity> GetAsync(CancellationToken cancellationToken) =>
            Task.FromResult(new FlowOS.Web.SEO.PublicClassActivity(new HashSet<Guid>(), new HashSet<Guid>()));
    }
}
