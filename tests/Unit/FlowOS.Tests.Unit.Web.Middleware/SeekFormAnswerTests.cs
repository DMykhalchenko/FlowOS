// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Practitioner.Application.Hiding;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Web.ClassCatalogue;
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

// #12147 layer 3, review of #12161 — the «Шукаю» form answers a real 404 ahead of Blazor while its flag is off, for a space that is not Active or is a withheld
// review account, and for an unknown space or teacher; an active space with the flag on reaches the page. Each refusal has that control in the same class.
public sealed class SeekFormAnswerTests
{
    private const string Form = "/s/off-studio/шукаю";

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

    private static async Task<(DefaultHttpContext Context, bool Reached)> Run(
        string path, bool flagOn = true, TenantStatus status = TenantStatus.Active, bool withheld = false)
    {
        var tenant = Tenant.Create(TenantId.New(), "Off Studio", "off-studio");
        if (status == TenantStatus.Suspended)
            tenant.Suspend("test", "unpaid subscription", new DateTimeOffset(2026, 11, 24, 9, 0, 0, TimeSpan.Zero));

        var tenants = Substitute.For<ITenantRepository>();
        tenants.FindBySlugAsync("off-studio", Arg.Any<CancellationToken>()).Returns(tenant);
        var withheldTenants = Substitute.For<IWithheldTenants>();
        withheldTenants.IsWithheldAsync(tenant.Id, Arg.Any<CancellationToken>()).Returns(withheld);

        var flags = Substitute.For<IReleaseFlagGate>();
        flags.IsEnabled(ReleaseFlags.RelationshipsSeek).Returns(flagOn);

        // An anonymous visitor: the withheld branch asks who is looking, and a nobody is not the review account.
        var auth = Substitute.For<IAuthenticationService>();
        auth.AuthenticateAsync(Arg.Any<HttpContext>(), IdentityConstants.ApplicationScheme).Returns(AuthenticateResult.NoResult());

        var context = new DefaultHttpContext { RequestServices = new ServiceCollection().AddSingleton(flags).AddSingleton(auth).BuildServiceProvider() };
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
            withheldTenants, new KeyLocalizer(), new NoClassActivity());

        return (context, reached);
    }

    [Theory]
    [InlineData(Form)]
    [InlineData(Form + "/")]
    public async Task AnActiveSpace_WithTheFlagOn_ReachesTheForm(string path)
    {
        var (context, reached) = await Run(path);

        Assert.True(reached);
        Assert.Equal(200, context.Response.StatusCode);
        Assert.False(context.Response.Headers.ContainsKey("X-Robots-Tag"));
    }

    [Theory]
    [InlineData(Form)]
    [InlineData("/p/maria/шукаю")]
    [InlineData("/шукаю")]
    [InlineData("/попит")]
    [InlineData("/попит/київ")]
    public async Task WithTheFlagOff_TheFormIsA404(string path)
    {
        var (context, reached) = await Run(path, flagOn: false);

        Assert.Equal(404, context.Response.StatusCode);
        Assert.False(reached);
    }

    [Fact]
    public async Task ASuspendedSpace_HasNoForm()
    {
        var (context, reached) = await Run(Form, status: TenantStatus.Suspended);

        Assert.Equal(404, context.Response.StatusCode);
        Assert.False(reached);
    }

    [Fact]
    public async Task AWithheldReviewSpace_HasNoForm()
    {
        var (context, reached) = await Run(Form, withheld: true);

        Assert.Equal(404, context.Response.StatusCode);
        Assert.False(reached);
    }

    [Theory]
    [InlineData("/s/nobody/шукаю")]
    [InlineData("/p/nobody/шукаю")]
    public async Task AnUnknownSpaceOrTeacher_HasNoForm(string path)
    {
        var (context, reached) = await Run(path);

        Assert.Equal(404, context.Response.StatusCode);
        Assert.False(reached);
    }
}
