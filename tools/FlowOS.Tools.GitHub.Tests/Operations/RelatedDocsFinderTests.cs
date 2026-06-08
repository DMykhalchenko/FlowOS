using FlowOS.Tools.GitHub.Operations;
using Xunit;

namespace FlowOS.Tools.GitHub.Tests.Operations;

public sealed class RelatedDocsFinderTests
{
    private static readonly DocEntry[] Catalog =
    {
        new("docs/architecture/persistence-strategy.md", "module-owned persistence, schema per module, tenant-scoped queries"),
        new("docs/architecture/data-model.md", "concrete table and column conventions for persistence"),
        new("docs/domain/booking.md", "booking aggregate invariants and events"),
        new("docs/process/context-routing.md", "knowledge ownership and routing"),
    };

    [Fact]
    public void Find_MatchesOnDomainArea()
    {
        var result = RelatedDocsFinder.Find(new[] { "type:feature", "domain:booking" }, "Add waitlist promotion logic", Catalog);

        Assert.Single(result);
        Assert.Equal("docs/domain/booking.md", result[0].Path);
    }

    [Fact]
    public void Find_MatchesOnTitleKeywords()
    {
        var result = RelatedDocsFinder.Find(new[] { "type:task", "domain:platform" }, "Persistence column conventions for tenant data", Catalog);

        Assert.Contains(result, d => d.Path == "docs/architecture/data-model.md");
        Assert.Contains(result, d => d.Path == "docs/architecture/persistence-strategy.md");
    }

    [Fact]
    public void Find_ExcludesWeakMatchesBelowThreshold()
    {
        var result = RelatedDocsFinder.Find(Array.Empty<string>(), "Refactor stuff", Catalog);

        Assert.Empty(result);
    }

    [Fact]
    public void Find_RespectsMaxCap()
    {
        var bookingCatalog = Enumerable.Range(1, 7)
            .Select(i => new DocEntry($"docs/domain/booking-{i}.md", "booking related reference"))
            .ToArray();

        var result = RelatedDocsFinder.Find(new[] { "domain:booking" }, "title", bookingCatalog, max: 3);

        Assert.Equal(3, result.Count);
    }

    [Fact]
    public void Find_ReturnsEmpty_ForEmptyCatalog()
    {
        var result = RelatedDocsFinder.Find(new[] { "domain:booking" }, "Booking title", Array.Empty<DocEntry>());

        Assert.Empty(result);
    }

    [Fact]
    public void RenderSection_ReturnsNull_WhenNoDocs()
    {
        Assert.Null(RelatedDocsFinder.RenderSection(Array.Empty<RelatedDoc>()));
    }

    [Fact]
    public void RenderSection_RendersHeadingAndLinks()
    {
        var section = RelatedDocsFinder.RenderSection(new[] { new RelatedDoc("docs/architecture/data-model.md", "table conventions") });

        Assert.NotNull(section);
        Assert.Contains("## Related docs", section);
        Assert.Contains("[`docs/architecture/data-model.md`](docs/architecture/data-model.md)", section);
    }
}
