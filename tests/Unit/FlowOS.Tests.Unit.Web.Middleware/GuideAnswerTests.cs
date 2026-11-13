// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Practitioner.Application.Hiding;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Web.ClassCatalogue;
using FlowOS.Web.ContentHub;
using FlowOS.Web.Guides;
using FlowOS.Web.Help;
using FlowOS.Web.Localization;
using FlowOS.Web.Middleware;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Middleware;

// #10319 — a guide that is a draft, an unknown slug, and the list while nothing is published all answer 404 ahead of Blazor, like an unknown help article; a published guide and the list of published ones reach it.
// Each refusal has its positive control in the same class.
public sealed class GuideAnswerTests
{
    private sealed class KeyLocalizer : IStringLocalizer<PublicResource>
    {
        public LocalizedString this[string name] => new(name, name);

        public LocalizedString this[string name, params object[] arguments] => new(name, name);

        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => [];
    }

    private sealed class Guides(params string[] published) : IGuideCatalogue
    {
        public IReadOnlyList<Guide> All { get; } = [.. published.Select(slug => new Guide(slug, "T", "D", string.Empty, new DateOnly(2026, 11, 13), true, [], []))];

        public IReadOnlyList<string> Failed => [];

        public Guide? Find(string slug) => All.FirstOrDefault(g => g.Slug == slug);
    }

    private sealed class NoActivity : FlowOS.Web.SEO.IPublicClassActivity
    {
        public Task<FlowOS.Web.SEO.PublicClassActivity> GetAsync(CancellationToken cancellationToken) =>
            Task.FromResult(new FlowOS.Web.SEO.PublicClassActivity(new HashSet<Guid>(), new HashSet<Guid>()));
    }

    private static async Task<(DefaultHttpContext Context, bool Reached)> RunAsync(string path, params string[] published)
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

        await middleware.InvokeAsync(
            context, Substitute.For<ITenantRepository>(), Substitute.For<IPractitionerProfileRepository>(), Substitute.For<IPublicContentClient>(),
            Substitute.For<IPublicPlatformContentClient>(), Substitute.For<IHelpCatalogue>(), new Guides(published), Substitute.For<IPractitionerHiddenActors>(),
            Substitute.For<IClassCatalogueResolver>(), Substitute.For<ICityReference>(), Substitute.For<ICatalogueReader>(), Substitute.For<IWithheldTenants>(), new KeyLocalizer(), new NoActivity());

        return (context, reached);
    }

    [Theory]
    [InlineData("/guides/yoga-na-podoli")]
    [InlineData("/guides/yoga-na-podoli/")]
    [InlineData("/guides")]
    public async Task APublishedGuide_AndTheList_ReachBlazor(string path)
    {
        var (context, reached) = await RunAsync(path, "yoga-na-podoli");

        Assert.True(reached);
        Assert.Equal(200, context.Response.StatusCode);
    }

    [Theory]
    [InlineData("/guides/a-draft")]
    [InlineData("/guides/nothing-here")]
    public async Task ADraftOrAnUnknownGuide_Answers404_AheadOfBlazor(string path)
    {
        var (context, reached) = await RunAsync(path, "yoga-na-podoli");

        Assert.Equal(404, context.Response.StatusCode);
        Assert.False(reached);
    }

    [Fact]
    public async Task TheList_Answers404_WhileNothingIsPublished()
    {
        var (context, reached) = await RunAsync("/guides");

        Assert.Equal(404, context.Response.StatusCode);
        Assert.False(reached);
    }
}
