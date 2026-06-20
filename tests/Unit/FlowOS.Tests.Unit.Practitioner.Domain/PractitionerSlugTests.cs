using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Practitioner.Domain;

public sealed class PractitionerSlugTests
{
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void From_ThrowsOnEmpty(string raw)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => PractitionerSlug.From(raw));
        Assert.Equal("practitioner.slug_required", ex.Message);
    }

    [Theory]
    [InlineData("ab")]
    [InlineData("a")]
    public void From_ThrowsWhenTooShort(string raw)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => PractitionerSlug.From(raw));
        Assert.Equal("practitioner.slug_length_invalid", ex.Message);
    }

    [Fact]
    public void From_ThrowsWhenTooLong()
    {
        var raw = new string('a', 61);
        var ex = Assert.Throws<InvalidOperationException>(() => PractitionerSlug.From(raw));
        Assert.Equal("practitioner.slug_length_invalid", ex.Message);
    }

    [Theory]
    [InlineData("hello world")]
    [InlineData("has_underscore")]
    [InlineData("-starts-with-hyphen")]
    [InlineData("ends-with-hyphen-")]
    public void From_ThrowsOnInvalidFormat(string raw)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => PractitionerSlug.From(raw));
        Assert.Equal("practitioner.slug_format_invalid", ex.Message);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("maria-kovalenko")]
    [InlineData("yoga-studio-123")]
    [InlineData("a1b")]
    public void From_AcceptsValidSlug(string raw)
    {
        var slug = PractitionerSlug.From(raw);
        Assert.Equal(raw, slug.Value);
    }

    [Fact]
    public void From_NormalisesUppercase()
    {
        var slug = PractitionerSlug.From("Maria-Kovalenko");
        Assert.Equal("maria-kovalenko", slug.Value);
    }

    [Fact]
    public void Derive_ProducesValidSlugFromDisplayName()
    {
        var slug = PractitionerSlug.Derive("Maria Kovalenko");
        Assert.Equal("maria-kovalenko", slug.Value);
    }

    [Fact]
    public void Derive_StripsSpecialChars()
    {
        var slug = PractitionerSlug.Derive("Olha & Dmytro!");
        var result = slug.Value;
        Assert.Matches(@"^[a-z0-9][a-z0-9\-]*[a-z0-9]$", result);
    }

    [Fact]
    public void Derive_CollapsesMultipleSpaces()
    {
        var slug = PractitionerSlug.Derive("Anna   Bondarenko");
        Assert.Equal("anna-bondarenko", slug.Value);
    }

    [Fact]
    public void Derive_TruncatesAt60Chars()
    {
        var slug = PractitionerSlug.Derive(new string('a', 100));
        Assert.True(slug.Value.Length <= 60);
    }

    [Fact]
    public void Derive_PadsShortResult()
    {
        var slug = PractitionerSlug.Derive("Ab");
        Assert.True(slug.Value.Length >= 3);
    }

    [Fact]
    public void Derive_TransliteratesUkrainianName()
    {
        var slug = PractitionerSlug.Derive("Марія Коваленко");
        Assert.Equal("mariia-kovalenko", slug.Value);
    }

    [Fact]
    public void Derive_UkrainianNamesProduceDistinctSlugs()
    {
        var slug1 = PractitionerSlug.Derive("Іван Петров");
        var slug2 = PractitionerSlug.Derive("Олена Бондаренко");
        Assert.NotEqual(slug1.Value, slug2.Value);
        Assert.NotEqual("000", slug1.Value);
        Assert.NotEqual("000", slug2.Value);
    }
}
