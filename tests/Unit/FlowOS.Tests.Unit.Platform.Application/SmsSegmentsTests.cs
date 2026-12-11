using FlowOS.Modules.Platform.Application.Identity;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

public class SmsSegmentsTests
{
    [Theory]
    [InlineData(1, 1)]
    [InlineData(70, 1)]
    [InlineData(71, 2)]
    [InlineData(134, 2)]
    [InlineData(135, 3)]
    public void Cyrillic_IsSeventySingle_AndSixtySevenWhenSplit(int letters, int segments) =>
        Assert.Equal(segments, SmsSegments.Measure(new string('я', letters)).Segments);

    [Theory]
    [InlineData(160, 1)]
    [InlineData(161, 2)]
    [InlineData(306, 2)]
    [InlineData(307, 3)]
    public void Latin_IsOneSixtySingle_AndOneFiftyThreeWhenSplit(int letters, int segments) =>
        Assert.Equal(segments, SmsSegments.Measure(new string('a', letters)).Segments);

    [Fact]
    public void OneCyrillicLetter_MakesAWholeLatinTextUcs2()
    {
        var length = SmsSegments.Measure(new string('a', 100) + "я");

        Assert.False(length.IsGsm7);
        Assert.Equal(2, length.Segments);
    }

    [Fact]
    public void AGsmExtensionCharacter_CostsTwoPlaces()
    {
        Assert.Equal(1, SmsSegments.Measure(new string('a', 158) + "€").Segments);
        Assert.Equal(2, SmsSegments.Measure(new string('a', 159) + "€").Segments);
    }

    [Fact]
    public void AnEmptyText_IsNoSegments() => Assert.Equal(0, SmsSegments.Measure("").Segments);

    [Fact]
    public void TheCodeTextWithTheAutofillLine_IsOneSegment()
    {
        var text = SmsTemplates.Code("482917", "flowos.in.ua");

        Assert.Equal(1, SmsSegments.Measure(text).Segments);
    }
}
