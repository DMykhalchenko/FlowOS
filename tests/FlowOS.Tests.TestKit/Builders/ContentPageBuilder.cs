using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;

namespace FlowOS.Tests.TestKit.Builders;

/// <summary>
/// Fluent builder for the <see cref="ContentPage"/> aggregate. Constructs strictly through the
/// domain factory (<see cref="ContentPage.Create"/> / <see cref="ContentPage.Publish"/>) — never
/// reflection or private setters — so built pages honour every invariant.
/// </summary>
public sealed class ContentPageBuilder
{
    private TenantId _tenant = TenantId.New();
    private string _slug = "about";
    private string _title = "About";
    private string _body = "Welcome.";
    private DateTimeOffset _now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private bool _publish;
    private bool _closingAction;

    public ContentPageBuilder ForTenant(TenantId tenant) { _tenant = tenant; return this; }
    public ContentPageBuilder WithSlug(string slug) { _slug = slug; return this; }
    public ContentPageBuilder WithTitle(string title) { _title = title; return this; }
    public ContentPageBuilder WithBody(string body) { _body = body; return this; }
    public ContentPageBuilder At(DateTimeOffset now) { _now = now; return this; }
    public ContentPageBuilder Published() { _publish = true; return this; }
    public ContentPageBuilder WithClosingAction() { _closingAction = true; return this; }

    public ContentPage Build()
    {
        var blocks = new List<ContentBlock>
        {
            ContentBlock.CreateRichText(1, new RichTextPayload(_body))
        };
        if (_publish || _closingAction)
            blocks.Add(ContentBlock.CreateCta(2, CtaPayload.Literal("Book a class", "/s/demo/classes")));
        var page = ContentPage.Create(_tenant, Slug.Create(_slug), _title, blocks, _now);
        if (_publish)
            page.Publish(_now);
        return page;
    }
}
