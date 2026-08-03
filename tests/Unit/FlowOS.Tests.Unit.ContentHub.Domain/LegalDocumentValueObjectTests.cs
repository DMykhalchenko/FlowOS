using FlowOS.Modules.ContentHub.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.ContentHub.Domain;

public sealed class LegalDocumentValueObjectTests
{
    [Fact]
    public void DocumentVersion_IsOrderedSoAnAcceptedVersionCanBeComparedToTheCurrentOne()
    {
        var first = DocumentVersion.Initial;
        var second = first.Next();

        Assert.Equal(1, first.Value);
        Assert.Equal(2, second.Value);
        Assert.True(second.Value > first.Value);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void DocumentVersion_RefusesNonPositive(int value)
    {
        var error = Assert.Throws<InvalidOperationException>(() => DocumentVersion.Create(value));
        Assert.Equal("legal.version_invalid", error.Message);
    }

    [Theory]
    [InlineData("uk", "uk")]
    [InlineData("EN", "en")]
    [InlineData("  Uk  ", "uk")]
    [InlineData("pt-BR", "pt-br")]
    public void LocaleCode_NormalizesToLowercase(string input, string expected)
    {
        Assert.Equal(expected, LocaleCode.Create(input).Value);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("ukrainian")]
    [InlineData("u")]
    [InlineData("uk_UA")]
    public void LocaleCode_RefusesMalformed(string input)
    {
        var error = Assert.Throws<InvalidOperationException>(() => LocaleCode.Create(input));
        Assert.Equal("legal.locale_invalid", error.Message);
    }

    // A full policy in Ukrainian can exceed RichTextPayload's 50k cap, which is why LegalBody has its
    // own. If this constant is ever "tidied" back to a shared one, publishing a real document throws.
    [Fact]
    public void LegalBody_AllowsAFullLengthDocument()
    {
        var body = new LegalBody(new string('x', 60_000));

        Assert.Equal(60_000, body.Markdown.Length);
    }

    [Fact]
    public void LegalBody_RefusesBeyondItsCap()
    {
        var error = Assert.Throws<InvalidOperationException>(
            () => new LegalBody(new string('x', LegalBody.MaxLength + 1)));
        Assert.Equal("legal.body_too_long", error.Message);
    }
}
