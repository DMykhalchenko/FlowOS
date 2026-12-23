using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.ContentHub.Application.Commands;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;
using FlowOS.Tests.TestKit;
using FlowOS.Tests.TestKit.Builders;
using Xunit;

namespace FlowOS.Tests.Unit.ContentHub.Application;

public class ContentPageHandlersTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly TenantId OtherTenant = TenantId.New();

    private static IReadOnlyList<ContentBlockRequest> OneBlock(string text = "Body") =>
        [new ContentBlockRequest("RichText", 1, null, null, text, null, null, null, null, null, null, null, null, null)];

    [Fact]
    public async Task Create_PersistsDraftPage()
    {
        var repo = new FakeContentPageRepository();
        var handler = new CreateContentPageHandler(repo, FixedTimeProvider.At20260115);

        var dto = await handler.HandleAsync(
            new CreateContentPageCommand(Tenant, "about-page", "About", OneBlock()),
            CancellationToken.None);

        Assert.Equal("about-page", dto.Slug);
        Assert.Equal("Draft", dto.Status);
        Assert.Single(repo.Pages);
    }

    [Fact]
    public async Task Create_InvalidSlug_ThrowsSlugInvalid()
    {
        var repo = new FakeContentPageRepository();
        var handler = new CreateContentPageHandler(repo, FixedTimeProvider.At20260115);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(
                new CreateContentPageCommand(Tenant, "About Page", "About", OneBlock()),
                CancellationToken.None));

        Assert.Equal("content.slug_invalid", ex.Message);
    }

    [Fact]
    public async Task Create_DuplicateSlug_ThrowsSlugTaken()
    {
        var repo = new FakeContentPageRepository();
        repo.Seed(Page("about"));
        var handler = new CreateContentPageHandler(repo, FixedTimeProvider.At20260115);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(
                new CreateContentPageCommand(Tenant, "about", "About", OneBlock()),
                CancellationToken.None));

        Assert.Equal("content.slug_taken", ex.Message);
    }

    [Fact]
    public async Task Create_SameSlugDifferentTenant_IsAllowed()
    {
        var repo = new FakeContentPageRepository();
        repo.Seed(Page("about", OtherTenant));
        var handler = new CreateContentPageHandler(repo, FixedTimeProvider.At20260115);

        var dto = await handler.HandleAsync(
            new CreateContentPageCommand(Tenant, "about", "About", OneBlock()),
            CancellationToken.None);

        Assert.Equal("about", dto.Slug);
        Assert.Equal("Draft", dto.Status);
    }

    [Fact]
    public async Task Update_MissingPage_ThrowsPageNotFound()
    {
        var repo = new FakeContentPageRepository();
        var handler = new UpdateContentPageHandler(repo);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(
                new UpdateContentPageCommand(Tenant, ContentPageId.New(), "Title", OneBlock(), null, null, null),
                CancellationToken.None));

        Assert.Equal("content.page_not_found", ex.Message);
    }

    // #4845 — an emptied textbox reaches the command as "", not null; the handler must normalize it
    // so a cleared field falls back to the derived value instead of persisting as a stored "".
    [Fact]
    public async Task Update_EmptyStringSeoFields_PersistAsNull()
    {
        var repo = new FakeContentPageRepository();
        var page = Page("about");
        repo.Seed(page);
        var handler = new UpdateContentPageHandler(repo);

        var dto = await handler.HandleAsync(
            new UpdateContentPageCommand(Tenant, page.Id, "About", OneBlock(), "", "  ", ""),
            CancellationToken.None);

        Assert.Null(dto.MetaTitle);
        Assert.Null(dto.MetaDescription);
        Assert.Null(dto.OgImageUrl);
    }

    [Fact]
    public async Task Publish_MarksPagePublished()
    {
        var repo = new FakeContentPageRepository();
        var page = Page("about");
        repo.Seed(page);
        var handler = new PublishContentPageHandler(repo, FixedTimeProvider.At20260115);

        var dto = await handler.HandleAsync(new PublishContentPageCommand(Tenant, page.Id), CancellationToken.None);

        Assert.Equal("Published", dto.Status);
        Assert.NotNull(dto.PublishedAt);
    }

    [Fact]
    public async Task GetPublishedBySlug_ReturnsNullForDraft()
    {
        var repo = new FakeContentPageRepository();
        repo.Seed(Page("about"));
        var handler = new GetPublishedPageBySlugQueryHandler(repo);

        var dto = await handler.HandleAsync(
            new GetPublishedPageBySlugQuery(Tenant, Slug.Create("about")), CancellationToken.None);

        Assert.Null(dto);
    }

    [Fact]
    public async Task GetPublishedBySlug_ReturnsPublishedPage()
    {
        var repo = new FakeContentPageRepository();
        var page = Page("about");
        page.Publish(DateTimeOffset.UtcNow);
        repo.Seed(page);
        var handler = new GetPublishedPageBySlugQueryHandler(repo);

        var dto = await handler.HandleAsync(
            new GetPublishedPageBySlugQuery(Tenant, Slug.Create("about")), CancellationToken.None);

        Assert.NotNull(dto);
        Assert.Equal("about", dto!.Slug);
    }

    [Fact]
    public async Task GetPublishedBySlug_IsTenantIsolated()
    {
        var repo = new FakeContentPageRepository();
        var page = Page("about", OtherTenant);
        page.Publish(DateTimeOffset.UtcNow);
        repo.Seed(page);
        var handler = new GetPublishedPageBySlugQueryHandler(repo);

        var dto = await handler.HandleAsync(
            new GetPublishedPageBySlugQuery(Tenant, Slug.Create("about")), CancellationToken.None);

        Assert.Null(dto);
    }

    [Fact]
    public async Task GetTenantPages_FiltersByStatusAndTenant()
    {
        var repo = new FakeContentPageRepository();
        var published = Page("about");
        published.Publish(DateTimeOffset.UtcNow);
        repo.Seed(published);
        repo.Seed(Page("pricing"));
        repo.Seed(Page("about", OtherTenant));
        var handler = new GetTenantContentPagesQueryHandler(repo);

        var result = await handler.HandleAsync(
            new GetTenantContentPagesQuery(Tenant, ContentPageStatus.Published, PageRequest.Of(1, 20)),
            CancellationToken.None);

        Assert.Equal(1, result.TotalCount);
        Assert.Equal("about", Assert.Single(result.Items).Slug);
    }

    private static ContentPage Page(string slug, TenantId? tenant = null)
        => new ContentPageBuilder()
            .ForTenant(tenant ?? Tenant)
            .WithSlug(slug)
            .WithTitle("Title")
            .WithBody("Body")
            .WithClosingAction()
            .Build();
}
