// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Media;
using FlowOS.Modules.ContentHub.Application.Commands;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Places;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace FlowOS.Web.Studios;

// Everything «Синтез» IS, applied to a tenant that already exists — the half both callers share
// (`ReferenceSyntezScenario` on staging, `SyntezProductionProvisioner` on production). Provisioning the
// tenant and its host account is the other half, and it is deliberately not here: that is where the two
// environments genuinely differ.
//
// Every step is a TOP-UP, safe to run again: fill a gap, never overwrite an edit. That discipline is not
// politeness — the owner edits these fields in /admin, and a composition that reasserted its own values on
// every boot would silently revert her (#3721/#3724, the same shape twice). Only through application
// command handlers, never raw SQL (ADR-0007).
internal static class SyntezStudioComposition
{
    /// <summary>
    /// Applies every fact this studio is made of. <paramref name="hallPhotoFactory"/> is invoked ONLY when
    /// the hall has no photo — a factory rather than a string because producing one is a media upload, and
    /// an unconditional upload would strand a fresh orphan blob on every boot. Staging passes one (the
    /// committed hall photos are DEMO imagery cycled across seeded studios) and production passes
    /// <c>null</c> rather than publish another studio's room to real visitors.
    /// </summary>
    internal static async Task ApplyAsync(
        IServiceProvider services,
        TenantId tenantId,
        PlatformActorId hostActorId,
        Func<CancellationToken, Task<string?>>? hallPhotoFactory,
        CancellationToken cancellationToken)
    {
        // Resolved once, not per step: every step below reads the same deployment-supplied facts, and a
        // second resolution could only ever return the same IOptions snapshot for the life of one boot.
        var facts = services.GetRequiredService<IOptions<ReferenceTenantOptions>>().Value;

        await ApplyStudioSettingsAsync(services, tenantId, facts, cancellationToken).ConfigureAwait(false);
        await ApplyBookingGateAsync(services, tenantId, cancellationToken).ConfigureAwait(false);
        await ApplyHallAsync(services, tenantId, hallPhotoFactory, cancellationToken).ConfigureAwait(false);
        await ApplyStudioDisciplinesAsync(services, tenantId, facts, cancellationToken).ConfigureAwait(false);
        await ApplyLogoAsync(services, tenantId, cancellationToken).ConfigureAwait(false);
        await ApplyTenantPagesAsync(services, tenantId, facts, cancellationToken).ConfigureAwait(false);
        await ApplyFounderPageAsync(services, hostActorId, facts, cancellationToken).ConfigureAwait(false);
    }

    private static async Task ApplyStudioSettingsAsync(
        IServiceProvider services, TenantId tenantId, ReferenceTenantOptions facts, CancellationToken cancellationToken)
    {
        var tenant = await RequireTenantAsync(services, tenantId, cancellationToken).ConfigureAwait(false);
        if (SyntezStudioFacts.StudioSettingsTopUpFor(tenant, facts) is not { } command)
            return;

        await services.GetRequiredService<UpdateStudioSettingsHandler>()
            .HandleAsync(command, cancellationToken).ConfigureAwait(false);
    }

    private static async Task ApplyBookingGateAsync(
        IServiceProvider services, TenantId tenantId, CancellationToken cancellationToken)
    {
        // Re-read: ApplyStudioSettingsAsync may just have set the time zone this gate resolves against, and
        // resolving 28.08 midnight against a stale UTC would silently place the gate three hours early.
        var tenant = await RequireTenantAsync(services, tenantId, cancellationToken).ConfigureAwait(false);
        if (SyntezStudioFacts.BookingGateTopUpFor(tenant) is not { } command)
            return;

        await services.GetRequiredService<SetTenantBookingGateHandler>()
            .HandleAsync(command, cancellationToken).ConfigureAwait(false);
    }

    private static async Task ApplyHallAsync(
        IServiceProvider services,
        TenantId tenantId,
        Func<CancellationToken, Task<string?>>? hallPhotoFactory,
        CancellationToken cancellationToken)
    {
        var halls = await services.GetRequiredService<IHallRepository>()
            .GetByTenantAsync(tenantId, cancellationToken).ConfigureAwait(false);
        var hall = halls.SingleOrDefault(h => h.Name == SyntezStudioFacts.HallName)
            ?? throw new InvalidOperationException(
                $"syntez composition: tenant '{SyntezStudioFacts.Slug}' is missing its hall "
              + $"'{SyntezStudioFacts.HallName}'");

        var photoUrl = string.IsNullOrWhiteSpace(hall.PhotoUrl) && hallPhotoFactory is not null
            ? await hallPhotoFactory(cancellationToken).ConfigureAwait(false)
            : null;

        if (SyntezStudioFacts.HallTopUpFor(hall, photoUrl) is not { } command)
            return;

        await services.GetRequiredService<UpdateHallHandler>()
            .HandleAsync(command, cancellationToken).ConfigureAwait(false);
    }

    // Full-replace command, so it only fires while the list is still empty — a host who has declared
    // anything at all in /admin/settings/disciplines owns the list from then on.
    private static async Task ApplyStudioDisciplinesAsync(
        IServiceProvider services, TenantId tenantId, ReferenceTenantOptions facts, CancellationToken cancellationToken)
    {
        var characteristics = await services.GetRequiredService<IPlaceCharacteristicsRepository>()
            .FindAsync(tenantId, cancellationToken).ConfigureAwait(false);
        if (characteristics is not null && characteristics.DisciplinesWelcomed.Count > 0)
            return;

        await services.GetRequiredService<SetDisciplinesWelcomedHandler>()
            .HandleAsync(
                new SetDisciplinesWelcomedCommand(
                    tenantId, SyntezStudioFacts.StudioDisciplinesWelcomed,
                    ReferenceTenantOptions.Required(facts.HostName, "HostName")),
                cancellationToken)
            .ConfigureAwait(false);
    }

    // The studio mark (#4094/#4086) — the one committed asset that is genuinely THIS studio's, unlike the
    // demo hall photos and instructor portraits. Fill-if-missing: a host who uploads her own mark keeps it.
    private static async Task ApplyLogoAsync(
        IServiceProvider services, TenantId tenantId, CancellationToken cancellationToken)
    {
        var tenant = await RequireTenantAsync(services, tenantId, cancellationToken).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(tenant.LogoRef))
            return;

        if (Seeding.SeedImages.Read(Seeding.SeedImages.SyntezLogo) is not { } logo)
            return;

        // PublicTenant (#4109): the mark is rendered on the anonymous public studio page.
        var logoRef = await services.GetRequiredService<MediaUploadService>()
            .UploadAsync(logo, MediaScope.ForPublicTenant(tenantId), cancellationToken).ConfigureAwait(false);

        await services.GetRequiredService<SetTenantLogoHandler>()
            .HandleAsync(new SetTenantLogoCommand(tenantId, logoRef.Key), cancellationToken).ConfigureAwait(false);
    }

    // Guarded per page by slug, not by "was the tenant just created": a page added to the facts later must
    // reach a tenant that already exists, instead of only ever taking effect on a fresh database (#3653).
    private static async Task ApplyTenantPagesAsync(
        IServiceProvider services, TenantId tenantId, ReferenceTenantOptions facts, CancellationToken cancellationToken)
    {
        var pages = services.GetRequiredService<IContentPageRepository>();

        foreach (var definition in SyntezStudioFacts.TenantPages(facts))
        {
            var slug = Slug.Create(definition.Slug);
            if (await pages.SlugExistsAsync(tenantId, slug, cancellationToken).ConfigureAwait(false))
            {
                // #4680 — this page was composed before #4593 shipped, so it was skipped here on every
                // boot since and its `tel:` literal CTA never upgraded to the fact form.
                await TopUpLegacyTelephoneCtaAsync(services, tenantId, slug, cancellationToken).ConfigureAwait(false);
                continue;
            }

            var page = await services.GetRequiredService<CreateContentPageHandler>()
                .HandleAsync(
                    new CreateContentPageCommand(tenantId, definition.Slug, definition.Title, definition.Blocks),
                    cancellationToken)
                .ConfigureAwait(false);

            await services.GetRequiredService<PublishContentPageHandler>()
                .HandleAsync(new PublishContentPageCommand(tenantId, new ContentPageId(page.Id)), cancellationToken)
                .ConfigureAwait(false);
        }
    }

    // #4680 — top-up, not overwrite: reaches a page that already existed before #4593 shipped and was
    // therefore skipped above forever. The decision of WHAT to patch is pure (SyntezStudioFacts) — this
    // is only the I/O around it.
    private static async Task TopUpLegacyTelephoneCtaAsync(
        IServiceProvider services, TenantId tenantId, Slug slug, CancellationToken cancellationToken)
    {
        var pages = services.GetRequiredService<IContentPageRepository>();
        var page = await pages.FindBySlugAsync(tenantId, slug, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException(
                $"syntez composition: tenant '{tenantId}' page '{slug}' vanished between exists-check and read");

        var dto = ContentPageDto.From(page);
        if (SyntezStudioFacts.LegacyTelephoneCtaTopUpFor(dto) is not { } blocks)
            return;

        await services.GetRequiredService<UpdateContentPageHandler>()
            .HandleAsync(
                new UpdateContentPageCommand(
                    tenantId, new ContentPageId(dto.Id), dto.Title, blocks,
                    dto.MetaTitle, dto.MetaDescription, dto.OgImageUrl),
                cancellationToken)
            .ConfigureAwait(false);
    }

    private static async Task ApplyFounderPageAsync(
        IServiceProvider services, PlatformActorId hostActorId, ReferenceTenantOptions facts, CancellationToken cancellationToken)
    {
        var definition = SyntezStudioFacts.FounderPage(facts);

        if (await services.GetRequiredService<IPlatformContentPageRepository>()
                .SlugExistsAsync(hostActorId, Slug.Create(definition.Slug), cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        var created = await services.GetRequiredService<CreatePlatformContentPageHandler>()
            .HandleAsync(new CreatePlatformContentPageCommand(hostActorId, definition.Slug, definition.Title), cancellationToken)
            .ConfigureAwait(false);

        await services.GetRequiredService<UpdatePlatformContentPageHandler>()
            .HandleAsync(
                new UpdatePlatformContentPageCommand(
                    hostActorId, new ContentPageId(created.Id), definition.Title, definition.Blocks,
                    MetaTitle: null, MetaDescription: null, OgImageUrl: null),
                cancellationToken)
            .ConfigureAwait(false);

        await services.GetRequiredService<PublishPlatformContentPageHandler>()
            .HandleAsync(new PublishPlatformContentPageCommand(hostActorId, new ContentPageId(created.Id)), cancellationToken)
            .ConfigureAwait(false);
    }

    private static async Task<Modules.Platform.Domain.Tenants.Tenant> RequireTenantAsync(
        IServiceProvider services, TenantId tenantId, CancellationToken cancellationToken)
        => await services.GetRequiredService<ITenantRepository>()
               .FindAsync(tenantId, cancellationToken).ConfigureAwait(false)
           ?? throw new InvalidOperationException(
               $"syntez composition: tenant '{tenantId}' is missing immediately after provisioning");
}
