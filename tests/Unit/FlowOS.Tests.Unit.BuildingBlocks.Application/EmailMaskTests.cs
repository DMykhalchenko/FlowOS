using FlowOS.BuildingBlocks.Application.Privacy;
using Xunit;

namespace FlowOS.Tests.Unit.BuildingBlocks.Application;

public sealed class EmailMaskTests
{
    [Theory]
    [InlineData("natalia@gmail.com", "n•••@gmail.com")]
    [InlineData("a@b.ua", "a•••@b.ua")]
    [InlineData("first.last@sub.example.org", "f•••@sub.example.org")]
    public void Mask_KeepsTheFirstLetterAndTheDomain_NeverTheRest(string email, string expected) =>
        Assert.Equal(expected, EmailMask.Mask(email));

    [Theory]
    [InlineData("")]
    [InlineData("no-at-sign")]
    [InlineData("@nolocal.com")]
    public void Mask_ShowsNothingOfAnAddressItCannotRead(string value) =>
        Assert.Equal("•••", EmailMask.Mask(value));

    [Fact]
    public void Mask_NeverContainsTheRestOfTheLocalPart()
    {
        var masked = EmailMask.Mask("secretname@example.com");

        Assert.DoesNotContain("ecretname", masked);
    }
}
