using FlowOS.Modules.ContentHub.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.ContentHub.Domain;

public class SlugTests
{
    [Theory]
    [InlineData("About-Us", "about-us")]
    [InlineData("pricing", "pricing")]
    [InlineData("  Terms-And-Conditions  ", "terms-and-conditions")]
    [InlineData("page-2", "page-2")]
    public void Create_NormalizesToLowercase(string input, string expected)
        => Assert.Equal(expected, Slug.Create(input).Value);

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("has space")]
    [InlineData("trailing-")]
    [InlineData("-leading")]
    [InlineData("double--dash")]
    [InlineData("punc!tuation")]
    public void Create_RejectsInvalidSlugs(string input)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Slug.Create(input));
        Assert.Equal("content.slug_invalid", ex.Message);
    }

    [Fact]
    public void Create_RejectsOverlongSlug()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Slug.Create(new string('a', Slug.MaxLength + 1)));
        Assert.Equal("content.slug_invalid", ex.Message);
    }
}
