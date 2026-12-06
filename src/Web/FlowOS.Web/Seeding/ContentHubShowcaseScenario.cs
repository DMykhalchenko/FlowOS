// SPDX-License-Identifier: Apache-2.0
using Bogus;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Web.Studios;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Seeding;

/// <summary>
/// Seeds a "Demo Studio" tenant with a few published Content Hub pages, so the public site and the
/// admin content surface have realistic data. Provisions through the Platform tenant repository and
/// the ContentHub repository (no raw SQL). Idempotent: skips entirely if the demo tenant exists.
/// </summary>
internal sealed class ContentHubShowcaseScenario : ISeedScenario
{
    internal const string DemoTenantSlug = "demo-studio";

    public string Name => "content-hub-showcase";

    public async Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var tenantRepository = services.GetRequiredService<ITenantRepository>();
        if (await tenantRepository.FindBySlugAsync(DemoTenantSlug, cancellationToken).ConfigureAwait(false) is not null)
            return; // already seeded

        var tenantId = TenantId.New();
        // The studio and its default SPACE, together — a studio with no space can hold no class
        // (#2603): every slot below would throw `schedule.studio_has_no_space`.
        await StudioProvisioning.CreateStudioAsync(
            services, tenantId, "Demo Studio", DemoTenantSlug, cancellationToken).ConfigureAwait(false);

        var faker = new Faker("en") { Random = new Randomizer(20260101) };
        var now = SeedClock.Now(services);
        var pages = new[]
        {
            ("about", "About Demo Studio"),
            ("pricing", "Membership & Pricing"),
            ("faq", "Frequently Asked Questions"),
        };

        var pageRepository = services.GetRequiredService<IContentPageRepository>();
        foreach (var (slug, title) in pages)
        {
            var markdown = $"# {title}\n\n{faker.Lorem.Paragraphs(2)}";
            var blocks = new List<ContentBlock>
            {
                ContentBlock.CreateRichText(1, new RichTextPayload(markdown)),
                ContentBlock.CreateCta(2, CtaPayload.AddressingFact("Подивитися розклад", TenantFact.ScheduleUrl)),
            };
            var page = ContentPage.Create(tenantId, Slug.Create(slug), title, blocks, now);
            page.Publish(now);
            await pageRepository.AddAsync(page, cancellationToken).ConfigureAwait(false);
        }

        await pageRepository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
