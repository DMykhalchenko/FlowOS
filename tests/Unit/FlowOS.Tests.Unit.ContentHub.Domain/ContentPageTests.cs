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

    private static IReadOnlyList<ContentBlock> OneRichTextBlock(string markdown = "Welcome.") =>
        [ContentBlock.CreateRichText(1, new RichTextPayload(markdown))];

    private static ContentBlock ClosingAction(int order = 99) =>
        ContentBlock.CreateCta(order, CtaPayload.Literal("Book a class", "/s/demo/classes"));

    [Fact]
    public void Publish_WithImageBlock_Succeeds()
    {
        var block = ContentBlock.CreateImage(1, new ImagePayload("p.abc.def", "A photo", null));
        var page = ContentPage.Create(Tenant, Slug.Create("with-image"), "Gallery Test", [block, ClosingAction()], Now);

        page.Publish(Now);

        Assert.Equal(ContentPageStatus.Published, page.Status);
        Assert.Equal(2, page.Blocks.Count);
    }

    [Fact]
    public void Gallery_EmptyItems_Behavior()
    {
        var block = ContentBlock.CreateGallery(1, new GalleryPayload([]));
        var page = ContentPage.Create(Tenant, Slug.Create("empty-gal"), "Gallery Test", [block, ClosingAction()], Now);

        page.Publish(Now);

        Assert.Equal(ContentPageStatus.Published, page.Status);
        Assert.Empty(block.Gallery!.Value.Items);
    }

    [Fact]
    public void Gallery_WithItems_PreservesOrder()
    {
        var items = new List<GalleryItem>
        {
            new("p.aaa.111", "First", null),
            new("p.bbb.222", "Second", "A caption"),
        };
        var block = ContentBlock.CreateGallery(1, new GalleryPayload(items));

        Assert.Equal(2, block.Gallery!.Value.Items.Count);
        Assert.Equal("p.aaa.111", block.Gallery.Value.Items[0].MediaRef);
        Assert.Equal("A caption", block.Gallery.Value.Items[1].Caption);
    }

    private static ContentPage NewDraft(string title = "About us", IReadOnlyList<ContentBlock>? blocks = null)
        => ContentPage.Create(Tenant, Slug.Create("about"), title, blocks ?? [.. OneRichTextBlock(), ClosingAction()], Now);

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
    public void Create_WithBlocks_RaisesContentPageCreated()
    {
        var blocks = OneRichTextBlock("Hello World");
        var page = ContentPage.Create(Tenant, Slug.Create("hello"), "Hello", blocks, Now);

        Assert.Single(page.DomainEvents, e => e is ContentPageCreated);
        Assert.Single(page.Blocks);
    }

    [Fact]
    public void Publish_WithNoBlocks_Throws()
    {
        var page = ContentPage.Create(Tenant, Slug.Create("empty"), "Empty", [], Now);

        var ex = Assert.Throws<InvalidOperationException>(() => page.Publish(Now));
        Assert.Equal("content.blocks_required", ex.Message);
    }

    [Fact]
    public void Publish_WithoutAClosingAction_Throws()
    {
        var page = NewDraft(blocks: OneRichTextBlock());

        var ex = Assert.Throws<InvalidOperationException>(() => page.Publish(Now));

        Assert.Equal("content.closing_action_required", ex.Message);
        Assert.Equal(ContentPageStatus.Draft, page.Status);
    }

    [Fact]
    public void Publish_WhenACtaIsNotTheLastBlock_Throws()
    {
        var page = NewDraft(blocks: [ClosingAction(1), ContentBlock.CreateRichText(2, new RichTextPayload("after"))]);

        var ex = Assert.Throws<InvalidOperationException>(() => page.Publish(Now));

        Assert.Equal("content.closing_action_required", ex.Message);
    }

    [Fact]
    public void Publish_ReadsTheLastBlockByOrder_NotByPosition()
    {
        var page = NewDraft(blocks: [ClosingAction(5), ContentBlock.CreateRichText(1, new RichTextPayload("first"))]);

        page.Publish(Now);

        Assert.Equal(ContentPageStatus.Published, page.Status);
    }

    [Fact]
    public void Publish_WithOneBlock_Succeeds()
    {
        var page = NewDraft();

        page.Publish(Now);

        Assert.Equal(ContentPageStatus.Published, page.Status);
        Assert.Equal(Now, page.PublishedAt);
    }

    [Fact]
    public void Publish_FromDraft_RaisesPublishedEvent()
    {
        var page = NewDraft();

        page.Publish(Now);

        Assert.Contains(page.DomainEvents, e => e is ContentPagePublished);
    }

    [Fact]
    public void UpdateContent_MovesUpdatedAt_ToTheMomentOfTheEdit()
    {
        var page = NewDraft();
        var later = Now.AddDays(3);

        page.UpdateContent("About us", OneRichTextBlock("new body"), SeoMetadata.Empty, later);

        Assert.Equal(later, page.UpdatedAt);
    }

    [Fact]
    public void UpdateContent_ReordersBlocks_PreservesOrder()
    {
        var page = NewDraft();
        var blocks = new List<ContentBlock>
        {
            ContentBlock.CreateRichText(2, new RichTextPayload("second")),
            ContentBlock.CreateRichText(1, new RichTextPayload("first")),
        };

        page.UpdateContent("About", blocks, SeoMetadata.Empty, Now);

        Assert.Equal(2, page.Blocks.Count);
        Assert.Equal(2, page.Blocks[0].Order);
        Assert.Equal(1, page.Blocks[1].Order);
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
    public void Publish_FromArchived_Succeeds()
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
            page.UpdateContent("New", OneRichTextBlock(), SeoMetadata.Empty, Now));
        Assert.Equal("content.invalid_status_transition", ex.Message);
    }

    [Fact]
    public void UpdateContent_OnPublishedPage_KeepsPublishedAndRaisesEvent()
    {
        var page = NewDraft();
        page.Publish(Now);

        page.UpdateContent("Updated title", OneRichTextBlock("new body"), SeoMetadata.Empty, Now);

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
