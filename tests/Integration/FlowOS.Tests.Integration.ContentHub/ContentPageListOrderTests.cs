// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;
using FlowOS.Modules.ContentHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.ContentHub;

// #11449 against a real database: the list of a studio's (or a teacher's) pages in settings reads a draft above, then the newest edit, the id last. It was `OrderByDescending(UpdatedAt)` alone
// over Skip/Take, so two pages saved in one instant could be dropped or repeated by the page boundary, and a draft sat wherever its date put it (the spec says above).
// One save per page, the highest id first: the provider sorts the inserts of a single SaveChanges by key, so a batch would land in id order and hide a missing tie-break.
[Trait("Category", "RequiresContainer")]
[Collection(ContentHubPostgresCollection.Name)]
public sealed class ContentPageListOrderTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 20, 9, 0, 0, TimeSpan.Zero);
    private static readonly RichTextPayload Text = new("Привіт");

    private string _studioConnection = "";
    private string _platformConnection = "";

    public async ValueTask InitializeAsync()
    {
        var studio = $"ch_list_order_{Guid.NewGuid():N}";
        var platform = $"ch_list_order_platform_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(studio);
        await postgres.EnsureDatabaseAsync(platform);
        _studioConnection = postgres.GetConnectionString(studio);
        _platformConnection = postgres.GetConnectionString(platform);
        await using (var ctx = new ContentHubDbContext(StudioOptions()))
            await ctx.Database.MigrateAsync();
        await using (var ctx = new ContentHubPlatformDbContext(PlatformOptions()))
            await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<ContentHubDbContext> StudioOptions() => new DbContextOptionsBuilder<ContentHubDbContext>().UseNpgsql(_studioConnection).Options;

    private DbContextOptions<ContentHubPlatformDbContext> PlatformOptions() => new DbContextOptionsBuilder<ContentHubPlatformDbContext>().UseNpgsql(_platformConnection).Options;

    [Fact]
    public async Task AStudiosPages_ReadADraftFirst_ThenTheNewestEdit_TheIdBreaksATie_AndPagesDoNotOverlap()
    {
        var tenant = TenantId.New();
        var pages = new List<ContentPage>();
        var n = 0;
        ContentPage New(DateTimeOffset at) => ContentPage.Create(tenant, Slug.Create($"page-{n++}"), "Сторінка", [ContentBlock.CreateRichText(0, Text), ContentBlock.CreateCta(9, CtaPayload.Literal("Book a class", "/s/demo/classes"))], at);

        var draftOld = New(T0);
        var draftNew = New(T0.AddHours(3));
        var archived = New(T0.AddHours(1));
        archived.Publish(T0.AddHours(1));
        archived.Archive(T0.AddHours(1).AddMinutes(10));
        pages.AddRange([draftOld, draftNew, archived]);
        for (var i = 0; i < 4; i++)
        {
            var published = New(T0.AddHours(1));
            published.Publish(T0.AddHours(2));
            pages.Add(published);
        }

        foreach (var page in pages.OrderByDescending(p => p.Id.Value.ToString(), StringComparer.Ordinal))
        {
            await using var write = new ContentHubDbContext(StudioOptions());
            var repository = new ContentPageRepository(write);
            await repository.AddAsync(page, CancellationToken.None);
            await repository.SaveChangesAsync(CancellationToken.None);
        }

        await using var ctx = new ContentHubDbContext(StudioOptions());
        var read = new ContentPageRepository(ctx);
        var all = await read.GetAllByTenantAsync(tenant, CancellationToken.None);
        var (paged, total) = await read.GetPagedAsync(tenant, null, PageRequest.Of(1, 100), CancellationToken.None);
        var (first, _) = await read.GetPagedAsync(tenant, null, PageRequest.Of(1, 4), CancellationToken.None);
        var (second, _) = await read.GetPagedAsync(tenant, null, PageRequest.Of(2, 4), CancellationToken.None);
        var publishedBySlug = await read.GetPublishedWithBlocksAsync(tenant, 100, CancellationToken.None);
        var tiedByTheDatabase = await ctx.ContentPages.Where(p => p.TenantId == tenant && p.Status == ContentPageStatus.Published).OrderBy(p => p.Id).Select(p => p.Id).ToListAsync();

        Assert.Equal(7, total);
        var expectedFirstThree = new[] { draftNew.Id, draftOld.Id };
        Assert.Equal(expectedFirstThree, all.Take(2).Select(p => p.Id));
        Assert.Equal(tiedByTheDatabase, all.Skip(2).Take(4).Select(p => p.Id));
        Assert.Equal(archived.Id, all[6].Id);
        Assert.Equal(all.Select(p => p.Id), paged.Select(p => p.Id));
        Assert.Equal(all.Select(p => p.Id), [.. first.Select(p => p.Id), .. second.Select(p => p.Id)]);
        Assert.Equal(tiedByTheDatabase, publishedBySlug.Select(p => p.Id));
    }

    [Fact]
    public async Task ATeachersPages_ReadADraftFirst_ThenTheNewestEdit_TheIdBreaksATie_AndPagesDoNotOverlap()
    {
        var actor = PlatformActorId.New();
        var pages = new List<PlatformContentPage>();
        var n = 0;
        PlatformContentPage New(DateTimeOffset at)
        {
            var page = PlatformContentPage.Create(actor, Slug.Create($"page-{n++}"), "Сторінка", at);
            page.UpdateContent("Сторінка", [ContentBlock.CreateRichText(0, Text), ContentBlock.CreateCta(9, CtaPayload.Literal("Book a class", "/s/demo/classes"))], SeoMetadata.Empty, at);
            return page;
        }

        var draftOld = New(T0);
        var draftNew = New(T0.AddHours(3));
        pages.AddRange([draftOld, draftNew]);
        for (var i = 0; i < 4; i++)
        {
            var published = New(T0.AddHours(1));
            published.Publish(T0.AddHours(2));
            pages.Add(published);
        }

        foreach (var page in pages.OrderByDescending(p => p.Id.Value.ToString(), StringComparer.Ordinal))
        {
            await using var write = new ContentHubPlatformDbContext(PlatformOptions());
            var repository = new PlatformContentPageRepository(write);
            await repository.AddAsync(page, CancellationToken.None);
            await repository.SaveChangesAsync(CancellationToken.None);
        }

        await using var ctx = new ContentHubPlatformDbContext(PlatformOptions());
        var read = new PlatformContentPageRepository(ctx);
        var all = await read.GetPagedAsync(actor, null, PageRequest.Of(1, 100), CancellationToken.None);
        var first = await read.GetPagedAsync(actor, null, PageRequest.Of(1, 3), CancellationToken.None);
        var second = await read.GetPagedAsync(actor, null, PageRequest.Of(2, 3), CancellationToken.None);
        var publishedBySlug = await read.GetPublishedWithBlocksAsync(actor, 100, CancellationToken.None);
        var tiedByTheDatabase = await ctx.PlatformContentPages.Where(p => p.ActorId == actor && p.Status == ContentPageStatus.Published).OrderBy(p => p.Id).Select(p => p.Id.Value).ToListAsync();

        Assert.Equal([draftNew.Id.Value, draftOld.Id.Value], all.Items.Take(2).Select(p => p.Id));
        Assert.Equal(tiedByTheDatabase, all.Items.Skip(2).Select(p => p.Id));
        Assert.Equal(all.Items.Select(p => p.Id), [.. first.Items.Select(p => p.Id), .. second.Items.Select(p => p.Id)]);
        Assert.Equal(tiedByTheDatabase, publishedBySlug.Select(p => p.Id.Value));
    }
}
