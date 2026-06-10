using FlowOS.BuildingBlocks.Domain.Contact;
using Xunit;

namespace FlowOS.Tests.Unit.BuildingBlocks.Application;

public sealed class EmailTests
{
    [Theory]
    [InlineData("ana@example.com", "ana@example.com")]
    [InlineData("ANA@EXAMPLE.COM", "ana@example.com")]
    [InlineData("  Ana.Doe@Example.com  ", "ana.doe@example.com")]
    public void TryCreate_NormalizesValidAddress(string input, string expected)
    {
        Assert.True(Email.TryCreate(input, out var email));
        Assert.Equal(expected, email.Value);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not-an-email")]
    [InlineData("missing@")]
    [InlineData("@missing-local.com")]
    [InlineData("two@@at.com")]
    [InlineData("spaces in@email.com")]
    [InlineData("Display Name <ana@example.com>")]
    public void TryCreate_RejectsInvalidOrDisplayNameForms(string? input)
    {
        Assert.False(Email.TryCreate(input, out _));
    }

    [Fact]
    public void Create_ThrowsDomainErrorOnInvalid()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Email.Create("not-an-email"));
        Assert.Equal("contact.email_invalid", ex.Message);
    }

    [Fact]
    public void ToString_ReturnsValue()
    {
        Assert.True(Email.TryCreate("ana@example.com", out var email));
        Assert.Equal("ana@example.com", email.ToString());
    }
}
