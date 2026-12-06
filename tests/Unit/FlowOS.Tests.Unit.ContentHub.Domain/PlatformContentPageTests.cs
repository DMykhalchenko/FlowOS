using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.Events;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.ContentHub.Domain;

public class PlatformContentPageTests
{
    private static readonly PlatformActorId Actor = PlatformActorId.New();
    private static readonly DateTimeOffset Now = new(2026, 6, 17, 12, 0, 0, TimeSpan.Zero);

    private static IReadOnlyList<ContentBlock> OneBlock() =>
        [ContentBlock.CreateRichText(1, new RichTextPayload("Hello.")), ContentBlock.CreateCta(2, CtaPayload.Literal("Book a class", "/s/demo/classes"))];

    private static PlatformContentPage NewDraft()
        => PlatformContentPage.Create(Actor, Slug.Create("my-page"), "My page", Now);

    [Fact]
    public void Create_SetsDraftStatus()
    {
        var page = NewDraft();

        Assert.Equal(ContentPageStatus.Draft, page.Status);
        Assert.Null(page.PublishedAt);
        Assert.Equal(Actor, page.ActorId);
        Assert.Equal(Actor, page.AuthorActorId);
        Assert.Contains(page.DomainEvents, e => e is PlatformContentPageCreated);
    }

    [Fact]
    public void Publish_ThrowsBlocksRequired_WhenNoBlocks()
    {
        var page = NewDraft();

        var ex = Assert.Throws<InvalidOperationException>(() => page.Publish(Now));
        Assert.Equal("content.blocks_required", ex.Message);
    }

    [Fact]
    public void UpdateContent_MovesUpdatedAt_ToTheMomentOfTheEdit()
    {
        var page = NewDraft();
        var later = Now.AddDays(3);

        page.UpdateContent("My page", OneBlock(), null, later);

        Assert.Equal(later, page.UpdatedAt);
    }

    [Fact]
    public void Publish_ThrowsClosingActionRequired_WhenTheLastBlockIsNotACta()
    {
        var page = NewDraft();
        page.UpdateContent("My page", [ContentBlock.CreateRichText(1, new RichTextPayload("Hello."))], null, Now);

        var ex = Assert.Throws<InvalidOperationException>(() => page.Publish(Now));

        Assert.Equal("content.closing_action_required", ex.Message);
        Assert.Equal(ContentPageStatus.Draft, page.Status);
    }

    [Fact]
    public void Publish_Succeeds_WhenBlocksExist()
    {
        var page = NewDraft();
        page.UpdateContent("My page", OneBlock(), null, Now);

        page.Publish(Now);

        Assert.Equal(ContentPageStatus.Published, page.Status);
        Assert.NotNull(page.PublishedAt);
        Assert.Contains(page.DomainEvents, e => e is PlatformContentPagePublished);
    }

    [Fact]
    public void Archive_SetsArchivedStatus()
    {
        var page = NewDraft();
        page.Archive(Now);

        Assert.Equal(ContentPageStatus.Archived, page.Status);
        Assert.Contains(page.DomainEvents, e => e is PlatformContentPageArchived);
    }

    [Fact]
    public void Slug_IsPerActorNotGlobal()
    {
        var otherActor = PlatformActorId.New();
        var slug = Slug.Create("shared-slug");

        var page1 = PlatformContentPage.Create(Actor, slug, "Page one", Now);
        var page2 = PlatformContentPage.Create(otherActor, slug, "Page two", Now);

        Assert.Equal(page1.Slug, page2.Slug);
        Assert.NotEqual(page1.ActorId, page2.ActorId);
    }

    [Fact]
    public void PlatformContentPage_DoesNotHaveATenantIdProperty()
    {
        var type = typeof(PlatformContentPage);
        var tenantIdProp = type.GetProperty("TenantId");

        Assert.Null(tenantIdProp);
    }
}
