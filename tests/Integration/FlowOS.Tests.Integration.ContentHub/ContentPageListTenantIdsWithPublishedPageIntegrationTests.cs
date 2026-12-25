using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;
using FlowOS.Modules.ContentHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.ContentHub;

// #3610 — the public studio directory's "has a published Content Hub page" half of the de-facto
// opt-in listability rule (owner ruling 2026-08-05). A Draft page must not count, and a tenant absent
// from the candidate set must not count even if it has a Published page — the method's job is
// membership within the given candidates, not a global scan.
[Trait("Category", "RequiresContainer")]
[Collection(ContentHubPostgresCollection.Name)]
public sealed class ContentPageListTenantIdsWithPublishedPageIntegrationTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"ch_listable_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<ContentHubDbContext> Options() =>
        new DbContextOptionsBuilder<ContentHubDbContext>()
            .UseNpgsql(_connectionString)
            .Options;

    private static ContentPage NewPage(TenantId tenantId, string slug) =>
        ContentPage.Create(
            tenantId, Slug.Create(slug), "Про студію",
            [ContentBlock.CreateRichText(0, new RichTextPayload("Ласкаво просимо")), ContentBlock.CreateCta(9, CtaPayload.Literal("Book a class", "/s/demo/classes"))],
            DateTimeOffset.UtcNow);

    [Fact]
    public async Task ReturnsOnlyCandidatesWithAPublishedPage()
    {
        await using (var ctx = new ContentHubDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var published = TenantId.New();
        var draft = TenantId.New();
        var notACandidate = TenantId.New();

        var publishedPage = NewPage(published, "published-page");
        publishedPage.Publish(DateTimeOffset.UtcNow);
        var draftPage = NewPage(draft, "draft-page");
        // A Published page belonging to a tenant NOT in the candidate list below — the should-succeed
        // control that proves the query is scoped to the candidate set, not a global scan.
        var otherTenantsPublishedPage = NewPage(notACandidate, "not-a-candidate-page");
        otherTenantsPublishedPage.Publish(DateTimeOffset.UtcNow);

        await using (var ctx = new ContentHubDbContext(Options()))
        {
            ctx.ContentPages.AddRange(publishedPage, draftPage, otherTenantsPublishedPage);
            await ctx.SaveChangesAsync();
        }

        await using (var ctx = new ContentHubDbContext(Options()))
        {
            var repo = new ContentPageRepository(ctx);
            var listable = await repo.ListTenantIdsWithPublishedPageAsync([published, draft], CancellationToken.None);

            Assert.Contains(published, listable);
            Assert.DoesNotContain(draft, listable);
            Assert.DoesNotContain(notACandidate, listable);
        }
    }

    [Fact]
    public async Task EmptyCandidateList_ReturnsEmptySet()
    {
        await using (var ctx = new ContentHubDbContext(Options()))
            await ctx.Database.MigrateAsync();

        await using (var ctx = new ContentHubDbContext(Options()))
        {
            var repo = new ContentPageRepository(ctx);
            var listable = await repo.ListTenantIdsWithPublishedPageAsync([], CancellationToken.None);

            Assert.Empty(listable);
        }
    }
}
