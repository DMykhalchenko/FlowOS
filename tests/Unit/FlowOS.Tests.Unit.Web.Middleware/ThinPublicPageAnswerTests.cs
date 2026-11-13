// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Practitioner.Application.Hiding;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Web.ClassCatalogue;
using FlowOS.Web.Components;
using FlowOS.Web.ContentHub;
using FlowOS.Web.Help;
using FlowOS.Web.Localization;
using FlowOS.Web.Middleware;
using FlowOS.Web.SEO;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Middleware;

// #10314 — a teacher's or a space's page that exists but has nothing a search result could show still answers its visitor, and says
// «noindex, follow» in the header and (through the request item) in the head. Each refusal has its control: the same page with a class
// and a bio is untouched.
public sealed class ThinPublicPageAnswerTests
{
    private static readonly string LongBio = new('а', PublicPageIndexing.MinBioLength);

    private sealed class KeyLocalizer : IStringLocalizer<PublicResource>
    {
        public LocalizedString this[string name] => new(name, name);
        public LocalizedString this[string name, params object[] arguments] => new(name, name);
        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => [];
    }

    private sealed class FixedActivity(PublicClassActivity activity) : IPublicClassActivity
    {
        public Task<PublicClassActivity> GetAsync(CancellationToken cancellationToken) => Task.FromResult(activity);
    }

    private static async Task<(DefaultHttpContext Context, bool Reached)> Run(
        string path, ITenantRepository tenants, IPractitionerProfileRepository practitioners, PublicClassActivity activity)
    {
        var hidden = Substitute.For<IPractitionerHiddenActors>();
        hidden.GetAsync(Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(new HiddenActorSet(true, []));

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
            context, tenants, practitioners, Substitute.For<IPublicContentClient>(),
            Substitute.For<IPublicPlatformContentClient>(), Substitute.For<IHelpCatalogue>(), Substitute.For<FlowOS.Web.Guides.IGuideCatalogue>(), hidden,
            Substitute.For<IClassCatalogueResolver>(), Substitute.For<ICityReference>(), Substitute.For<ICatalogueReader>(),
            Substitute.For<IWithheldTenants>(), new KeyLocalizer(), new FixedActivity(activity));

        return (context, reached);
    }

    private static PublicClassActivity Activity(Guid? actor = null, Guid? tenant = null) =>
        new(actor is { } a ? new HashSet<Guid> { a } : [], tenant is { } t ? new HashSet<Guid> { t } : []);

    private static (IPractitionerProfileRepository Repository, PractitionerProfile Profile) Profile(string? bio)
    {
        var profile = PractitionerProfile.Create(new PlatformActorId(Guid.NewGuid()), "Олена Йога");
        if (bio is not null)
            profile.SetBio(new PractitionerBio(bio));
        profile.AddDiscipline(new PractitionerDiscipline("Hatha Yoga", "Yoga", DisciplineElement.Earth));
        profile.Activate();

        var repository = Substitute.For<IPractitionerProfileRepository>();
        repository.FindBySlugAsync(profile.Slug, Arg.Any<CancellationToken>()).Returns(profile);
        return (repository, profile);
    }

    private static (ITenantRepository Repository, Tenant Tenant) Studio()
    {
        var tenant = Tenant.Create(TenantId.New(), "Studio", "studio");
        var repository = Substitute.For<ITenantRepository>();
        repository.FindBySlugAsync("studio", Arg.Any<CancellationToken>()).Returns(tenant);
        return (repository, tenant);
    }

    private static void AssertThin(DefaultHttpContext context, bool reached)
    {
        Assert.True(reached);
        Assert.Equal(PublicPageIndexing.ThinDirective, context.Response.Headers["X-Robots-Tag"].ToString());
        Assert.Equal(true, context.Items[PublicPageIndexing.ThinItemKey]);
    }

    private static void AssertIndexable(DefaultHttpContext context, bool reached)
    {
        Assert.True(reached);
        Assert.False(context.Response.Headers.ContainsKey("X-Robots-Tag"));
        Assert.False(context.Items.ContainsKey(PublicPageIndexing.ThinItemKey));
    }

    [Fact]
    public async Task A_profile_with_a_bio_and_a_class_is_indexable()
    {
        var (practitioners, profile) = Profile(LongBio);

        var (context, reached) = await Run($"/p/{profile.Slug.Value}", Substitute.For<ITenantRepository>(), practitioners, Activity(actor: profile.ActorId.Value));

        AssertIndexable(context, reached);
    }

    [Fact]
    public async Task A_profile_with_a_short_bio_answers_and_says_noindex_follow()
    {
        var (practitioners, profile) = Profile(new string('а', PublicPageIndexing.MinBioLength - 1));

        var (context, reached) = await Run($"/p/{profile.Slug.Value}", Substitute.For<ITenantRepository>(), practitioners, Activity(actor: profile.ActorId.Value));

        AssertThin(context, reached);
    }

    [Fact]
    public async Task A_profile_with_no_bio_answers_and_says_noindex_follow()
    {
        var (practitioners, profile) = Profile(bio: null);

        var (context, reached) = await Run($"/p/{profile.Slug.Value}", Substitute.For<ITenantRepository>(), practitioners, Activity(actor: profile.ActorId.Value));

        AssertThin(context, reached);
    }

    [Fact]
    public async Task A_profile_with_a_bio_and_no_class_in_the_window_answers_and_says_noindex_follow()
    {
        var (practitioners, profile) = Profile(LongBio);

        var (context, reached) = await Run($"/p/{profile.Slug.Value}", Substitute.For<ITenantRepository>(), practitioners, Activity());

        AssertThin(context, reached);
    }

    [Theory]
    [InlineData("/s/studio")]
    [InlineData("/s/studio/classes")]
    [InlineData("/s/studio/shop")]
    public async Task A_space_with_a_class_in_the_window_is_indexable(string path)
    {
        var (tenants, tenant) = Studio();

        var (context, reached) = await Run(path, tenants, Substitute.For<IPractitionerProfileRepository>(), Activity(tenant: tenant.Id.Value));

        AssertIndexable(context, reached);
    }

    [Theory]
    [InlineData("/s/studio")]
    [InlineData("/s/studio/classes")]
    [InlineData("/s/studio/shop")]
    public async Task A_space_with_no_class_in_the_window_answers_and_says_noindex_follow(string path)
    {
        var (tenants, _) = Studio();

        var (context, reached) = await Run(path, tenants, Substitute.For<IPractitionerProfileRepository>(), Activity());

        AssertThin(context, reached);
    }
}
