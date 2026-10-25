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

    // #5229 — TryFrom is the non-throwing form the anonymous routes need. The risk it introduces is a
    // SECOND ruleset: if it ever disagrees with From, /p/{slug} and the handle editor stop meaning the
    // same thing by "a handle". These pin the agreement rather than TryFrom's answers in isolation.
    [Theory]
    [InlineData("hanna-kyiv")]
    [InlineData("HANNA-KYIV")]   // From lower-cases; TryFrom must too
    [InlineData("  hanna  ")]    // and trim
    [InlineData("abc")]          // the shortest legal handle
    public void TryFrom_AcceptsExactlyWhatFromAccepts_AndNormalisesTheSameWay(string raw)
    {
        Assert.True(PractitionerSlug.TryFrom(raw, out var tried));
        Assert.Equal(PractitionerSlug.From(raw).Value, tried.Value);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    [InlineData("ab")]           // too short
    [InlineData("-hanna")]       // may not start with a hyphen
    [InlineData("hanna-")]       // nor end with one
    [InlineData("hanna_kyiv")]   // underscore is not in the pattern
    [InlineData("спец")]         // non-ASCII: the /p/{slug} route hands this straight through
    public void TryFrom_RefusesWhatFromThrowsOn_WithoutThrowing(string? raw)
    {
        Assert.False(PractitionerSlug.TryFrom(raw, out var tried));
        Assert.Equal(default, tried);

        // The control: From must genuinely reject the same input. Without this the theory would pass
        // for a TryFrom that refuses everything, which is the failure mode a bool-returning parse has.
        if (raw is not null)
            Assert.ThrowsAny<InvalidOperationException>(() => PractitionerSlug.From(raw));
    }

    [Fact]
    public void TryFrom_AcceptsTheLongestLegalHandle_AndRefusesOneCharacterMore()
    {
        var sixty = new string('a', 60);

        Assert.True(PractitionerSlug.TryFrom(sixty, out var ok));
        Assert.Equal(sixty, ok.Value);
        Assert.False(PractitionerSlug.TryFrom(sixty + "a", out _));
    }

    [Theory]
    [InlineData("380501234567")]
    [InlineData("380-50-123-4567")]
    [InlineData("050123456")]
    public void From_RefusesPhoneShapedSlug(string raw)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => PractitionerSlug.From(raw));
        Assert.Equal("practitioner.slug_looks_like_phone", ex.Message);
    }

    [Theory]
    [InlineData("yoga-2026")]
    [InlineData("studio-12345678")]
    public void LooksLikePhone_IsFalseForNamesWithFewDigits(string raw)
    {
        Assert.False(PractitionerSlug.LooksLikePhone(raw));
    }

    [Theory]
    [InlineData("admin")]
    [InlineData("api")]
    [InlineData("account")]
    [InlineData("settings")]
    public void From_RefusesAReservedAddress(string raw)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => PractitionerSlug.From(raw));
        Assert.Equal("practitioner.slug_reserved", ex.Message);
    }

    [Fact]
    public void FromStored_ReadsAnExistingReservedSlugWithoutThrowing()
    {
        Assert.Equal("admin", PractitionerSlug.FromStored("admin").Value);
    }

    [Fact]
    public void Create_WithAReservedDisplayName_GetsOpaqueSlug()
    {
        var profile = FlowOS.Modules.Practitioner.Domain.Aggregates.PractitionerProfile.Create(
            new FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId(Guid.NewGuid()), "Admin");

        Assert.StartsWith("profile-", profile.Slug.Value);
    }

    [Fact]
    public void Create_WithPhoneNumberAsDisplayName_GetsOpaqueSlug()
    {
        var profile = FlowOS.Modules.Practitioner.Domain.Aggregates.PractitionerProfile.Create(
            new FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId(Guid.NewGuid()), "+380 50 123 45 67");

        Assert.False(PractitionerSlug.LooksLikePhone(profile.Slug.Value));
        Assert.StartsWith("profile-", profile.Slug.Value);
    }

    [Fact]
    public void FromStored_ReadsAnExistingPhoneShapedSlugWithoutThrowing()
    {
        var slug = PractitionerSlug.FromStored("380501234567");

        Assert.Equal("380501234567", slug.Value);
    }

    [Theory]
    [InlineData("ab", "practitioner.slug_length_invalid")]
    [InlineData("has_underscore", "practitioner.slug_format_invalid")]
    public void FromStored_KeepsTheFormatRules(string raw, string code)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => PractitionerSlug.FromStored(raw));
        Assert.Equal(code, ex.Message);
    }
}
