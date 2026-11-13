// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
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
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Middleware;

// #10222 / DEC-401 — a review account's studio does not exist for an anonymous visitor or a crawler: the same 404 as for
// a slug nobody holds, on the three studio routes. It does exist for that one account (the reviewer reaches it) and for
// nobody else. Each refusal has its positive control in the same class: an ordinary studio still answers, and the review
// account itself still reaches its studio.
public sealed class WithheldStudioAnswerTests
{
    private static readonly Guid ReviewActor = Guid.Parse("11111111-0000-4000-8000-000000000001");
    private static readonly Guid OtherActor = Guid.Parse("22222222-0000-4000-8000-000000000002");

    private sealed class KeyLocalizer : IStringLocalizer<PublicResource>
    {
        public LocalizedString this[string name] => new(name, name);
        public LocalizedString this[string name, params object[] arguments] => new(name, name);
        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => [];
    }

    private static async Task<(DefaultHttpContext Context, bool Reached)> Run(string path, bool withheld, Guid? viewer)
    {
        var tenant = Tenant.Create(TenantId.New(), "Review Studio", "review-studio");
        var tenants = Substitute.For<ITenantRepository>();
        tenants.FindBySlugAsync("review-studio", Arg.Any<CancellationToken>()).Returns(tenant);

        var gate = Substitute.For<IWithheldTenants>();
        gate.IsWithheldAsync(tenant.Id, Arg.Any<CancellationToken>()).Returns(withheld);
        gate.IsReviewAccountOfAsync(tenant.Id, ReviewActor, Arg.Any<CancellationToken>()).Returns(true);

        var auth = Substitute.For<IAuthenticationService>();
        var result = viewer is { } actor
            ? AuthenticateResult.Success(new AuthenticationTicket(
                new ClaimsPrincipal(new ClaimsIdentity([new Claim(FlowClaimTypes.PlatformActorId, actor.ToString())], "test")),
                IdentityConstants.ApplicationScheme))
            : AuthenticateResult.NoResult();
        auth.AuthenticateAsync(Arg.Any<HttpContext>(), IdentityConstants.ApplicationScheme).Returns(result);

        var context = new DefaultHttpContext { RequestServices = new ServiceCollection().AddSingleton(auth).BuildServiceProvider() };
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
    [InlineData("/s/review-studio")]
    [InlineData("/s/review-studio/classes")]
    [InlineData("/s/review-studio/shop")]
    public async Task AWithheldStudio_IsA404_ForAnAnonymousVisitor(string path)
    {
        var (context, reached) = await Run(path, withheld: true, viewer: null);

        Assert.Equal(404, context.Response.StatusCode);
        Assert.False(reached);
    }

    [Theory]
    [InlineData("/s/review-studio")]
    [InlineData("/s/review-studio/classes")]
    [InlineData("/s/review-studio/shop")]
    public async Task AWithheldStudio_IsA404_ForASignedInPersonWhoIsNotItsReviewAccount(string path)
    {
        var (context, reached) = await Run(path, withheld: true, viewer: OtherActor);

        Assert.Equal(404, context.Response.StatusCode);
        Assert.False(reached);
    }

    [Theory]
    [InlineData("/s/review-studio")]
    [InlineData("/s/review-studio/classes")]
    [InlineData("/s/review-studio/shop")]
    public async Task AWithheldStudio_Exists_ForItsOwnReviewAccount(string path)
    {
        var (context, reached) = await Run(path, withheld: true, viewer: ReviewActor);

        Assert.NotEqual(404, context.Response.StatusCode);
        Assert.True(reached);
    }

    [Theory]
    [InlineData("/s/review-studio")]
    [InlineData("/s/review-studio/classes")]
    [InlineData("/s/review-studio/shop")]
    public async Task AnOrdinaryStudio_StillAnswersAnAnonymousVisitor(string path)
    {
        var (context, reached) = await Run(path, withheld: false, viewer: null);

        Assert.NotEqual(404, context.Response.StatusCode);
        Assert.True(reached);
    }

    private sealed class NoClassActivity : FlowOS.Web.SEO.IPublicClassActivity
    {
        public Task<FlowOS.Web.SEO.PublicClassActivity> GetAsync(CancellationToken cancellationToken) =>
            Task.FromResult(new FlowOS.Web.SEO.PublicClassActivity(new HashSet<Guid>(), new HashSet<Guid>()));
    }
}
