using FlowOS.Web.Geo;
using Xunit;

namespace FlowOS.Tests.Component;

// D52-P8 (#7444): the one way a space's address is written on a line — the clarification follows the address after « · », blank adds nothing.
public sealed class SpaceAddressTests
{
    [Fact]
    public void Line_PutsTheClarificationAfterTheAddress_ViaAMiddleDot()
        => Assert.Equal("вул. Сагайдачного, 12, Київ · 2 поверх", SpaceAddress.Line("вул. Сагайдачного, 12", "Київ", "2 поверх"));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Line_WithoutAClarification_AddsNothing(string? blank)
        => Assert.Equal("вул. Сагайдачного, 12, Київ", SpaceAddress.Line("вул. Сагайдачного, 12", "Київ", blank));

    [Fact]
    public void Line_TrimsEveryPart_AndSkipsAMissingOne()
    {
        Assert.Equal("вул. А, 1 · двір", SpaceAddress.Line("  вул. А, 1 ", null, " двір "));
        Assert.Equal("Київ", SpaceAddress.Line(null, " Київ ", null));
    }

    [Fact]
    public void Line_IsNullWhenThereIsNothingToSay()
    {
        Assert.Null(SpaceAddress.Line(null, null, null));
        Assert.Null(SpaceAddress.Line(" ", " ", " "));
    }

    // The board's «Поділ · 2 поверх» — the second line under a street that is already the first.
    [Fact]
    public void SecondLine_IsTheLocalityThenTheClarification()
    {
        Assert.Equal("Поділ · 2 поверх", SpaceAddress.SecondLine("Поділ", "2 поверх"));
        Assert.Equal("Поділ", SpaceAddress.SecondLine("Поділ", null));
        Assert.Equal("2 поверх", SpaceAddress.SecondLine(null, "2 поверх"));
        Assert.Null(SpaceAddress.SecondLine(null, " "));
    }
}
