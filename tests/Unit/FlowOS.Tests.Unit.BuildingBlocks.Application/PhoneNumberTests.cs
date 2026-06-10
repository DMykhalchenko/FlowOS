using FlowOS.BuildingBlocks.Domain.Contact;
using Xunit;

namespace FlowOS.Tests.Unit.BuildingBlocks.Application;

public sealed class PhoneNumberTests
{
    [Theory]
    [InlineData("+380501234567", "+380501234567")]
    [InlineData("  +380 50 123-4567  ", "+380501234567")]
    [InlineData("(050) 123-4567", "0501234567")]
    [InlineData("050.123.4567", "0501234567")]
    public void TryCreate_NormalizesValidNumber(string input, string expected)
    {
        Assert.True(PhoneNumber.TryCreate(input, out var phone));
        Assert.Equal(expected, phone.Value);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not-a-phone")]
    [InlineData("1234567")]            // 7 digits — below the 8-digit floor
    [InlineData("+1234567890123456")]  // 16 digits — above the 15-digit ceiling
    public void TryCreate_RejectsInvalid(string? input)
    {
        Assert.False(PhoneNumber.TryCreate(input, out _));
    }

    [Fact]
    public void Create_ThrowsDomainErrorOnInvalid()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => PhoneNumber.Create("not-a-phone"));
        Assert.Equal("contact.phone_invalid", ex.Message);
    }

    [Fact]
    public void ToString_ReturnsValue()
    {
        Assert.True(PhoneNumber.TryCreate("+380501234567", out var phone));
        Assert.Equal("+380501234567", phone.ToString());
    }
}
