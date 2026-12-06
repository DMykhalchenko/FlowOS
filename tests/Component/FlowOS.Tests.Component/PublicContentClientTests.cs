using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Web.ContentHub;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #4085 — measured live on staging.mykhalchenko.org/s/syntez: a founder's own published Content Hub
// page (actor-owned, portable per ADR-0013) was reachable only via Викладачі → the teacher's own
// /p/{slug} → its own separate Сторінки region, never from the studio's own Сторінки list. This suite
// pins the join `ListPublishedPagesAsync` now performs — the studio's own pages plus its Active-linked
// instructors' published pages — the same posture `StudioPublicHomeClientTests` uses for Викладачі.
public sealed class PublicContentClientTests
{
    private const string TenantSlug = "syntez";

    [Fact]
    public async Task FounderPage_AppearsUnderTheStudio_WhenTheStudioHasPublishedNoPagesOfItsOwn()
    {
        var tenant = ActiveTenant();
        var instructor = StudioInstructor.Create(tenant.Id, "Маргарита");
        var actor = new PlatformActorId(Guid.NewGuid());
        instructor.LinkActor(actor);

        var profile = PractitionerProfile.Create(actor, "Тестова Практикиня");
        profile.AddDiscipline(new PractitionerDiscipline("Yoga", "Movement", DisciplineElement.Wood));
        profile.Activate();

        var founderPage = PlatformPage("pro-zasnovnytsyu", "Про засновницю");

        using var harness = Build(tenant, roster: [instructor], profiles: Map(actor, profile), platformPages: [founderPage]);

        var links = await harness.Client.ListPublishedPagesAsync(TenantSlug, CancellationToken.None);

        var link = Assert.Single(links);
        Assert.Equal("Про засновницю", link.Title);
        Assert.Equal($"/p/{profile.Slug.Value}/pages/pro-zasnovnytsyu", link.Href);
    }

    [Fact]
    public async Task TenantPages_ComeBeforeInstructorPages()
    {
        var tenant = ActiveTenant();
        var instructor = StudioInstructor.Create(tenant.Id, "Маргарита");
        var actor = new PlatformActorId(Guid.NewGuid());
        instructor.LinkActor(actor);

        var profile = PractitionerProfile.Create(actor, "Тестова Практикиня");
        profile.AddDiscipline(new PractitionerDiscipline("Yoga", "Movement", DisciplineElement.Wood));
        profile.Activate();

        var tenantPage = ContentPage.Create(
            tenant.Id, Slug.Create("about"), "Про студію",
            [ContentBlock.CreateRichText(0, new RichTextPayload("Текст")), ClosingAction()], DateTimeOffset.UtcNow);
        tenantPage.Publish(DateTimeOffset.UtcNow);

        var founderPage = PlatformPage("pro-zasnovnytsyu", "Про засновницю");

        using var harness = Build(
            tenant, tenantPages: [tenantPage], roster: [instructor], profiles: Map(actor, profile), platformPages: [founderPage]);

        var links = await harness.Client.ListPublishedPagesAsync(TenantSlug, CancellationToken.None);

        Assert.Equal(2, links.Count);
        Assert.Equal($"/pages/{TenantSlug}/about", links[0].Href);
        Assert.Equal($"/p/{profile.Slug.Value}/pages/pro-zasnovnytsyu", links[1].Href);
    }

    // D52-X36 — the row of a page carries the first line of its text: the first paragraph, without markup, cut by the server.
    private static ContentPage PublishedTenantPage(Tenant tenant, string slug, string title, params ContentBlock[] blocks)
    {
        // A page cannot be published without a closing action (DEC-314), so a helper that publishes supplies one.
        IReadOnlyList<ContentBlock> closed = blocks.Length > 0 && blocks.MaxBy(b => b.Order)!.BlockType == BlockType.Cta
            ? blocks
            : [.. blocks, ClosingAction()];
        var page = ContentPage.Create(tenant.Id, Slug.Create(slug), title, closed, DateTimeOffset.UtcNow);
        page.Publish(DateTimeOffset.UtcNow);
        return page;
    }

    [Fact]
    public async Task TheExcerpt_IsTheFirstParagraphOfText_WithoutMarkup_NotTheHeadingAndNotTheNextParagraph()
    {
        var tenant = ActiveTenant();
        var page = PublishedTenantPage(tenant, "yak-pidhotuvatysia", "Як підготуватися",
            ContentBlock.CreateRichText(0, new RichTextPayload("## Перший\n\n**Що взяти**, як [дістатися](https://example.com) і що буде на занятті.\n\nДругий абзац сюди не потрапляє.")));

        using var harness = Build(tenant, tenantPages: [page]);
        var link = Assert.Single(await harness.Client.ListPublishedPagesAsync(TenantSlug, CancellationToken.None));

        Assert.Equal("Що взяти, як дістатися і що буде на занятті.", link.Excerpt);
    }

    [Fact]
    public async Task TheExcerpt_SkipsAParagraphWithNoText_AndStripsTheMarkupOfTheNext()
    {
        var tenant = ActiveTenant();
        var page = PublishedTenantPage(tenant, "pravyla", "Правила",
            ContentBlock.CreateRichText(0, new RichTextPayload("![фото](https://example.com/a.jpg)\n\n**Запізнення**, скасування і [що робимо](https://example.com) під час тривоги.")));

        using var harness = Build(tenant, tenantPages: [page]);
        var link = Assert.Single(await harness.Client.ListPublishedPagesAsync(TenantSlug, CancellationToken.None));

        Assert.Equal("Запізнення, скасування і що робимо під час тривоги.", link.Excerpt);
    }

    [Fact]
    public async Task TheExcerpt_IsCutNearAHundredCharacters_AndClosedWithAnEllipsis()
    {
        var tenant = ActiveTenant();
        var page = PublishedTenantPage(tenant, "dovha", "Довга",
            ContentBlock.CreateRichText(0, new RichTextPayload(string.Join(' ', Enumerable.Repeat("слово", 60)))));

        using var harness = Build(tenant, tenantPages: [page]);
        var excerpt = Assert.Single(await harness.Client.ListPublishedPagesAsync(TenantSlug, CancellationToken.None)).Excerpt;

        Assert.NotNull(excerpt);
        Assert.EndsWith("…", excerpt, StringComparison.Ordinal);
        Assert.InRange(excerpt!.Length, 80, 101);
    }

    [Fact]
    public async Task APageWithNoText_StillAppears_WithoutAnExcerpt()
    {
        var tenant = ActiveTenant();
        var withText = PublishedTenantPage(tenant, "z-tekstom", "З текстом", ContentBlock.CreateRichText(0, new RichTextPayload("Є текст.")));
        var noText = PublishedTenantPage(tenant, "bez-tekstu", "Без тексту",
            ContentBlock.CreateCta(0, CtaPayload.AddressingFact("Зателефонувати", TenantFact.Telephone)));

        using var harness = Build(tenant, tenantPages: [withText, noText]);
        var links = await harness.Client.ListPublishedPagesAsync(TenantSlug, CancellationToken.None);

        Assert.Equal(["Є текст.", null], links.Select(l => l.Excerpt));
        Assert.Equal(["З текстом", "Без тексту"], links.Select(l => l.Title));
    }

    [Fact]
    public async Task AnInstructorPage_CarriesItsExcerptToo()
    {
        var tenant = ActiveTenant();
        var instructor = StudioInstructor.Create(tenant.Id, "Маргарита");
        var actor = new PlatformActorId(Guid.NewGuid());
        instructor.LinkActor(actor);
        var profile = PractitionerProfile.Create(actor, "Тестова Практикиня");
        profile.AddDiscipline(new PractitionerDiscipline("Yoga", "Movement", DisciplineElement.Wood));
        profile.Activate();

        using var harness = Build(tenant, roster: [instructor], profiles: Map(actor, profile),
            platformPages: [PlatformPage("pro-mene", "Про мене", "Практика, яка *повертає* дихання.")]);
        var link = Assert.Single(await harness.Client.ListPublishedPagesAsync(TenantSlug, CancellationToken.None));

        Assert.Equal("Практика, яка повертає дихання.", link.Excerpt);
    }

    // #9975, DEC-139 — a teacher hidden everywhere (an account lock) contributes no content page to a studio's public page; another teacher of the same studio still does (the control), and a projection that is not
    // seeded contributes none for anyone.
    [Fact]
    public async Task ATeacherHiddenEverywhere_ContributesNoPages_WhileAnotherTeacherStillDoes()
    {
        var tenant = ActiveTenant();
        PractitionerProfile Active(PlatformActorId actor, string name)
        {
            var profile = PractitionerProfile.Create(actor, name);
            profile.AddDiscipline(new PractitionerDiscipline("Yoga", "Movement", DisciplineElement.Wood));
            profile.Activate();
            return profile;
        }

        var hiddenActor = new PlatformActorId(Guid.NewGuid());
        var shownActor = new PlatformActorId(Guid.NewGuid());
        var hiddenInstructor = StudioInstructor.Create(tenant.Id, "Ірина");
        hiddenInstructor.LinkActor(hiddenActor);
        var shownInstructor = StudioInstructor.Create(tenant.Id, "Маргарита");
        shownInstructor.LinkActor(shownActor);
        var profiles = new Dictionary<Guid, PractitionerProfile>
        {
            [hiddenActor.Value] = Active(hiddenActor, "Ірина Коваль"),
            [shownActor.Value] = Active(shownActor, "Тестова Практикиня"),
        };
        var page = PlatformPage("pro-mene", "Про мене");

        using var oneHidden = Build(tenant, roster: [hiddenInstructor, shownInstructor], profiles: profiles, platformPages: [page],
            hidden: new HiddenPractitioners(new FlowOS.BuildingBlocks.Application.Platform.HiddenActorSet(true, [hiddenActor])));
        var links = await oneHidden.Client.ListPublishedPagesAsync(TenantSlug, CancellationToken.None);
        Assert.Single(links);
        Assert.Equal($"/p/{profiles[shownActor.Value].Slug.Value}/pages/pro-mene", links[0].Href);

        using var notSeeded = Build(tenant, roster: [shownInstructor], profiles: profiles, platformPages: [page],
            hidden: new HiddenPractitioners(FlowOS.BuildingBlocks.Application.Platform.HiddenActorSet.NotReady));
        Assert.Empty(await notSeeded.Client.ListPublishedPagesAsync(TenantSlug, CancellationToken.None));
    }

    private sealed class HiddenPractitioners(FlowOS.BuildingBlocks.Application.Platform.HiddenActorSet set) : FlowOS.Modules.Practitioner.Application.Hiding.IPractitionerHiddenActors
    {
        public Task<FlowOS.BuildingBlocks.Application.Platform.HiddenActorSet> GetAsync(int minimumLevel, CancellationToken cancellationToken) => Task.FromResult(set);
    }

    // Same activeness gate Викладачі already applies (StudioPublicHomeClientTests.Teachers_CarryTheProfileSlug_
    // OnlyWhenTheLinkedProfileIsActive): a Draft profile or an unlinked instructor must not leak a page onto a
    // public surface the profile itself has not gone public on yet.
    [Fact]
    public async Task DraftProfileOrUnlinkedInstructor_ContributesNoPages()
    {
        var tenant = ActiveTenant();

        var draftInstructor = StudioInstructor.Create(tenant.Id, "Ірина");
        var draftActor = new PlatformActorId(Guid.NewGuid());
        draftInstructor.LinkActor(draftActor);
        var draftProfile = PractitionerProfile.Create(draftActor, "Ірина Коваль");

        var unlinkedInstructor = StudioInstructor.Create(tenant.Id, "Олена");

        var founderPage = PlatformPage("pro-zasnovnytsyu", "Про засновницю");

        using var harness = Build(
            tenant, roster: [draftInstructor, unlinkedInstructor], profiles: Map(draftActor, draftProfile),
            platformPages: [founderPage]);

        var links = await harness.Client.ListPublishedPagesAsync(TenantSlug, CancellationToken.None);

        Assert.Empty(links);
    }

    // #4593 — a CTA that addresses TenantFact.Telephone must resolve against the tenant's live
    // Tenant.Telephone at render time, and must not surface the raw token to a caller.
    [Fact]
    public async Task GetPublishedPageBySlug_ResolvesTelephoneTenantFactCta()
    {
        var tenant = ActiveTenant();
        var page = ContentPage.Create(
            tenant.Id, Slug.Create("pershyi-vizyt"), "Перший візит",
            [ContentBlock.CreateCta(0, CtaPayload.AddressingFact("Зателефонувати", TenantFact.Telephone))],
            DateTimeOffset.UtcNow);
        page.Publish(DateTimeOffset.UtcNow);

        using var harness = Build(tenant, publishedPagesBySlug: new Dictionary<string, ContentPage> { ["pershyi-vizyt"] = page });

        var result = await harness.Client.GetPublishedPageBySlugAsync(TenantSlug, "pershyi-vizyt", CancellationToken.None);

        var block = Assert.Single(result!.Blocks);
        Assert.Equal("tel:+380501234567", block.CtaUrl);
    }

    // The empty-value rule from DEC-100: no phone set on the tenant must never render a dead `tel:`
    // link or a raw placeholder — resolving to null is what makes PublicContentPage.razor omit the
    // whole Cta block (it already gates on `CtaUrl is not null`).
    [Fact]
    public async Task GetPublishedPageBySlug_ResolvesToNull_WhenTenantHasNoPhone()
    {
        var tenant = Tenant.Create(TenantId.New(), "Синтез", TenantSlug);
        var page = ContentPage.Create(
            tenant.Id, Slug.Create("pershyi-vizyt"), "Перший візит",
            [ContentBlock.CreateCta(0, CtaPayload.AddressingFact("Зателефонувати", TenantFact.Telephone))],
            DateTimeOffset.UtcNow);
        page.Publish(DateTimeOffset.UtcNow);

        using var harness = Build(tenant, publishedPagesBySlug: new Dictionary<string, ContentPage> { ["pershyi-vizyt"] = page });

        var result = await harness.Client.GetPublishedPageBySlugAsync(TenantSlug, "pershyi-vizyt", CancellationToken.None);

        var block = Assert.Single(result!.Blocks);
        Assert.Null(block.CtaUrl);
    }

    [Fact]
    public async Task GetPublishedPageBySlug_ResolvesScheduleUrlTenantFactCta_AgainstTheTenantsCurrentSlug()
    {
        var tenant = ActiveTenant();
        var page = ContentPage.Create(
            tenant.Id, Slug.Create("tsiny"), "Ціни",
            [ContentBlock.CreateCta(0, CtaPayload.AddressingFact("Розклад", TenantFact.ScheduleUrl))],
            DateTimeOffset.UtcNow);
        page.Publish(DateTimeOffset.UtcNow);

        using var harness = Build(tenant, publishedPagesBySlug: new Dictionary<string, ContentPage> { ["tsiny"] = page });

        var result = await harness.Client.GetPublishedPageBySlugAsync(TenantSlug, "tsiny", CancellationToken.None);

        var block = Assert.Single(result!.Blocks);
        Assert.Equal($"/s/{TenantSlug}/classes", block.CtaUrl);
    }

    // A literal CTA (e.g. the Instagram link) must pass through resolution untouched.
    [Fact]
    public async Task GetPublishedPageBySlug_LeavesALiteralCtaUnchanged()
    {
        var tenant = ActiveTenant();
        var page = ContentPage.Create(
            tenant.Id, Slug.Create("pershyi-vizyt"), "Перший візит",
            [ContentBlock.CreateCta(0, CtaPayload.Literal("Instagram", "https://www.instagram.com/syntez.yoga"))],
            DateTimeOffset.UtcNow);
        page.Publish(DateTimeOffset.UtcNow);

        using var harness = Build(tenant, publishedPagesBySlug: new Dictionary<string, ContentPage> { ["pershyi-vizyt"] = page });

        var result = await harness.Client.GetPublishedPageBySlugAsync(TenantSlug, "pershyi-vizyt", CancellationToken.None);

        var block = Assert.Single(result!.Blocks);
        Assert.Equal("https://www.instagram.com/syntez.yoga", block.CtaUrl);
    }

    private static Tenant ActiveTenant()
    {
        var tenant = Tenant.Create(TenantId.New(), "Синтез", TenantSlug);
        tenant.UpdateStudioSettings(
            "test", "вул. Прикладна, 1", "Київ", "+380501234567", null,
            Tenant.DefaultTimeZoneId, null, DateTimeOffset.UtcNow);
        return tenant;
    }

    private static IReadOnlyDictionary<Guid, PractitionerProfile> Map(PlatformActorId actor, PractitionerProfile profile)
        => new Dictionary<Guid, PractitionerProfile> { [actor.Value] = profile };

    private static Harness Build(
        Tenant tenant,
        IReadOnlyList<ContentPage>? tenantPages = null,
        IReadOnlyList<StudioInstructor>? roster = null,
        IReadOnlyDictionary<Guid, PractitionerProfile>? profiles = null,
        IReadOnlyList<PlatformContentPage>? platformPages = null,
        IReadOnlyDictionary<string, ContentPage>? publishedPagesBySlug = null,
        FlowOS.Modules.Practitioner.Application.Hiding.IPractitionerHiddenActors? hidden = null)
        => new(tenant, tenantPages, roster, profiles, platformPages, publishedPagesBySlug, hidden);

    // A Published actor page with the given text in its one rich-text block (a page cannot be published without a block).
    private static ContentBlock ClosingAction() =>
        ContentBlock.CreateCta(99, CtaPayload.Literal("Book a class", "/s/demo/classes"));

    private static PlatformContentPage PlatformPage(string slug, string title, string text = "Текст")
    {
        var moment = new DateTimeOffset(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var page = PlatformContentPage.Create(new PlatformActorId(Guid.NewGuid()), Slug.Create(slug), title, moment);
        page.UpdateContent(title, [ContentBlock.CreateRichText(0, new RichTextPayload(text)), ClosingAction()], null, moment);
        page.Publish(moment);
        return page;
    }

    // Same pattern StudioPublicHomeClientTests uses: real ServiceProvider, substituted repositories,
    // the client resolved from a child scope (ADR-0014) exactly as it resolves in production.
    private sealed class Harness : IDisposable
    {
        private readonly ServiceProvider _provider;

        public PublicContentClient Client { get; }

        public Harness(
            Tenant tenant,
            IReadOnlyList<ContentPage>? tenantPages,
            IReadOnlyList<StudioInstructor>? roster,
            IReadOnlyDictionary<Guid, PractitionerProfile>? profiles,
            IReadOnlyList<PlatformContentPage>? platformPages,
            IReadOnlyDictionary<string, ContentPage>? publishedPagesBySlug = null,
            FlowOS.Modules.Practitioner.Application.Hiding.IPractitionerHiddenActors? hidden = null)
        {
            var tenants = Substitute.For<ITenantRepository>();
            tenants.FindBySlugAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
                .Returns(call => Task.FromResult((string)call[0] == tenant.Slug ? tenant : null));

            var contentPages = Substitute.For<IContentPageRepository>();
            contentPages.GetPublishedWithBlocksAsync(Arg.Any<TenantId>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
                .Returns(call => Task.FromResult<IReadOnlyList<ContentPage>>((tenantPages ?? []).Take((int)call[1]).ToList()));
            contentPages.FindBySlugAsync(Arg.Any<TenantId>(), Arg.Any<Slug>(), Arg.Any<CancellationToken>())
                .Returns(call => Task.FromResult(
                    publishedPagesBySlug is not null
                    && publishedPagesBySlug.TryGetValue(((Slug)call[1]).Value, out var page)
                        ? page
                        : null));

            var instructors = Substitute.For<IStudioInstructorRepository>();
            instructors.GetByTenantAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
                .Returns(Task.FromResult<IReadOnlyList<StudioInstructor>>(roster ?? []));

            var practitionerProfiles = Substitute.For<IPractitionerProfileRepository>();
            practitionerProfiles.FindByActorAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>())
                .Returns(call =>
                {
                    var actorId = ((PlatformActorId)call[0]).Value;
                    return Task.FromResult(
                        profiles is not null && profiles.TryGetValue(actorId, out var profile) ? profile : null);
                });

            var platformContentPages = Substitute.For<IPlatformContentPageRepository>();
            platformContentPages.GetPublishedWithBlocksAsync(Arg.Any<PlatformActorId>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
                .Returns(call => Task.FromResult<IReadOnlyList<PlatformContentPage>>((platformPages ?? []).Take((int)call[1]).ToList()));

            var services = new ServiceCollection();

            services.AddScoped<FlowOS.Modules.Practitioner.Application.Hiding.IPractitionerHiddenActors>(_ => hidden ?? new AllVisiblePractitionerHiddenActors());
            services.AddScoped(_ => tenants);
            services.AddScoped(_ => contentPages);
            services.AddScoped(_ => instructors);
            services.AddScoped(_ => practitionerProfiles);
            services.AddScoped(_ => platformContentPages);
            services.AddScoped<GetStudioInstructorsHandler>();
            services.AddScoped<GetPublishedPageBySlugQueryHandler>();

            _provider = services.BuildServiceProvider();
            Client = new PublicContentClient(_provider.GetRequiredService<IServiceScopeFactory>());
        }

        public void Dispose() => _provider.Dispose();
    }
}
