// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Contact;
using Xunit;

namespace FlowOS.Tests.Unit.BuildingBlocks.Application;

public sealed class PublicDisplayNameTests
{
    [Theory]
    [InlineData("stand.student@demo.flowos.ua")]
    [InlineData("a@b.co")]
    [InlineData("PROBE@Example.COM")]
    public void LooksLikeEmail_MatchesEmailShapedValues(string value)
    {
        Assert.True(PublicDisplayName.LooksLikeEmail(value));
    }

    [Theory]
    [InlineData("Olena Kovalenko")]
    [InlineData("stand.student")]
    [InlineData("@handle")]
    [InlineData("no-at-sign.com")]
    public void LooksLikeEmail_RejectsNonEmailValues(string value)
    {
        Assert.False(PublicDisplayName.LooksLikeEmail(value));
    }

    [Fact]
    public void Sanitize_EmailShapedValue_ReturnsTheLocalPart()
    {
        Assert.Equal("stand.student", PublicDisplayName.Sanitize("stand.student@demo.flowos.ua"));
    }

    [Fact]
    public void Sanitize_OrdinaryName_ReturnsItUnchanged()
    {
        Assert.Equal("Olena Kovalenko", PublicDisplayName.Sanitize("Olena Kovalenko"));
    }
}
