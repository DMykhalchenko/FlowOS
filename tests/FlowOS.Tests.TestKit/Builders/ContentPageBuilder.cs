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
    private ContentFormat _format = ContentFormat.Markdown;
    private DateTimeOffset _now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private bool _publish;

    public ContentPageBuilder ForTenant(TenantId tenant) { _tenant = tenant; return this; }
    public ContentPageBuilder WithSlug(string slug) { _slug = slug; return this; }
    public ContentPageBuilder WithTitle(string title) { _title = title; return this; }
    public ContentPageBuilder WithBody(string body, ContentFormat format = ContentFormat.Markdown) { _body = body; _format = format; return this; }
    public ContentPageBuilder At(DateTimeOffset now) { _now = now; return this; }
    public ContentPageBuilder Published() { _publish = true; return this; }

    public ContentPage Build()
    {
        var page = ContentPage.Create(_tenant, Slug.Create(_slug), _title, ContentBody.Create(_body, _format), _now);
        if (_publish)
            page.Publish(_now);
        return page;
    }
}
