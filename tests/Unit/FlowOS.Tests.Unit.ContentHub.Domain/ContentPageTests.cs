using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.Events;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.ContentHub.Domain;

public class ContentPageTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly DateTimeOffset Now = new(2026, 6, 9, 12, 0, 0, TimeSpan.Zero);

    private static ContentPage NewDraft(string title = "About us", string body = "Welcome.")
        => ContentPage.Create(Tenant, Slug.Create("about"), title, ContentBody.Create(body, ContentFormat.Markdown), Now);

    [Fact]
    public void Create_StartsAsDraft_AndRaisesCreatedEvent()
    {
        var page = NewDraft();

        Assert.Equal(ContentPageStatus.Draft, page.Status);
        Assert.Null(page.PublishedAt);
        Assert.Equal(Tenant, page.TenantId);
        Assert.Contains(page.DomainEvents, e => e is ContentPageCreated);
    }

    [Fact]
    public void Publish_FromDraft_SetsPublishedAtAndRaisesEvent()
    {
        var page = NewDraft();

        page.Publish(Now);

        Assert.Equal(ContentPageStatus.Published, page.Status);
        Assert.Equal(Now, page.PublishedAt);
        Assert.Contains(page.DomainEvents, e => e is ContentPagePublished);
    }

    [Fact]
    public void Publish_WhenAlreadyPublished_ThrowsInvalidTransition()
    {
        var page = NewDraft();
        page.Publish(Now);

        var ex = Assert.Throws<InvalidOperationException>(() => page.Publish(Now));
        Assert.Equal("content.invalid_status_transition", ex.Message);
    }

    [Fact]
    public void Publish_WithEmptyBody_ThrowsBodyRequired()
    {
        var page = NewDraft(body: "   ");

        var ex = Assert.Throws<InvalidOperationException>(() => page.Publish(Now));
        Assert.Equal("content.body_required", ex.Message);
    }

    [Fact]
    public void Publish_FromArchived_ReturnsToPublished()
    {
        var page = NewDraft();
        page.Archive(Now);

        page.Publish(Now);

        Assert.Equal(ContentPageStatus.Published, page.Status);
    }

    [Fact]
    public void Unpublish_FromPublished_ReturnsToDraft()
    {
        var page = NewDraft();
        page.Publish(Now);

        page.Unpublish(Now);

        Assert.Equal(ContentPageStatus.Draft, page.Status);
        Assert.Contains(page.DomainEvents, e => e is ContentPageUnpublished);
    }

    [Fact]
    public void Unpublish_WhenNotPublished_ThrowsInvalidTransition()
    {
        var page = NewDraft();

        var ex = Assert.Throws<InvalidOperationException>(() => page.Unpublish(Now));
        Assert.Equal("content.invalid_status_transition", ex.Message);
    }

    [Fact]
    public void Archive_WhenAlreadyArchived_ThrowsInvalidTransition()
    {
        var page = NewDraft();
        page.Archive(Now);

        var ex = Assert.Throws<InvalidOperationException>(() => page.Archive(Now));
        Assert.Equal("content.invalid_status_transition", ex.Message);
    }

    [Fact]
    public void UpdateContent_WhenArchived_ThrowsInvalidTransition()
    {
        var page = NewDraft();
        page.Archive(Now);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            page.UpdateContent("New", ContentBody.Create("body", ContentFormat.Markdown), SeoMetadata.Empty, Now));
        Assert.Equal("content.invalid_status_transition", ex.Message);
    }

    [Fact]
    public void UpdateContent_OnPublishedPage_KeepsItPublishedAndRaisesEvent()
    {
        var page = NewDraft();
        page.Publish(Now);

        page.UpdateContent("Updated title", ContentBody.Create("New body", ContentFormat.Markdown), SeoMetadata.Empty, Now);

        Assert.Equal(ContentPageStatus.Published, page.Status);
        Assert.Equal("Updated title", page.Title);
        Assert.Contains(page.DomainEvents, e => e is ContentPageContentUpdated);
    }

    [Fact]
    public void ChangeSlug_ToSameValue_IsNoOp()
    {
        var page = NewDraft();

        page.ChangeSlug(Slug.Create("about"), Now);

        Assert.DoesNotContain(page.DomainEvents, e => e is ContentPageSlugChanged);
    }

    [Fact]
    public void ChangeSlug_ToNewValue_UpdatesSlugAndRaisesEvent()
    {
        var page = NewDraft();

        page.ChangeSlug(Slug.Create("about-us"), Now);

        Assert.Equal("about-us", page.Slug.Value);
        Assert.Contains(page.DomainEvents, e => e is ContentPageSlugChanged);
    }
}
