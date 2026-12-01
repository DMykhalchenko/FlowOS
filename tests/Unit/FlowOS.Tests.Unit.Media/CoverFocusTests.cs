// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Media;
using Xunit;

namespace FlowOS.Tests.Unit.Media;

public sealed class CoverFocusTests
{
    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(0.5, 0.25)]
    public void APointInsideTheUnitSquare_IsAccepted(double x, double y)
    {
        var focus = CoverFocus.From(x, y);

        Assert.Equal(x, focus.X);
        Assert.Equal(y, focus.Y);
    }

    [Theory]
    [InlineData(-0.01, 0.5)]
    [InlineData(0.5, 1.01)]
    [InlineData(double.NaN, 0.5)]
    [InlineData(0.5, double.PositiveInfinity)]
    public void APointOutsideTheUnitSquare_IsRefused(double x, double y)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => CoverFocus.From(x, y));

        Assert.Equal("media.cover_focus_invalid", ex.Message);
    }

    [Fact]
    public void TheDefaultPoint_IsTheCentre()
    {
        Assert.Equal(0.5, CoverFocus.Center.X);
        Assert.Equal(0.5, CoverFocus.Center.Y);
    }
}
