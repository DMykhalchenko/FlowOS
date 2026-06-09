using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;
using FlowOS.Tests.TestKit;
using FlowOS.Tests.TestKit.Builders;
using Xunit;

namespace FlowOS.Tests.Unit.ContentHub.Application;

public class TestKitUsageTests
{
    [Fact]
    public void FakeData_SameSeed_IsDeterministic()
    {
        var a = new FakeData(seed: 42);
        var b = new FakeData(seed: 42);
        Assert.Equal(a.PersonName(), b.PersonName());
        Assert.Equal(a.Email(), b.Email());
        Assert.Equal(a.Slug(), b.Slug());
    }

    [Fact]
    public void FakeData_DifferentSeed_DiffersAndStaysValid()
    {
        Assert.NotEqual(new FakeData(1).Slug(), new FakeData(2).Slug());
        // Generated slugs satisfy the domain Slug value object.
        var slug = new FakeData(7).Slug();
        Assert.Equal(slug, Slug.Create(slug).Value);
    }

    [Fact]
    public void ContentPageBuilder_BuildsValidDraft()
    {
        var page = new ContentPageBuilder().WithSlug("about-us").WithTitle("About").Build();
        Assert.Equal("about-us", page.Slug.Value);
        Assert.Equal(ContentPageStatus.Draft, page.Status);
    }

    [Fact]
    public void ContentPageBuilder_Published_ProducesPublishedPage()
    {
        var page = new ContentPageBuilder().Published().Build();
        Assert.Equal(ContentPageStatus.Published, page.Status);
        Assert.NotNull(page.PublishedAt);
    }
}
