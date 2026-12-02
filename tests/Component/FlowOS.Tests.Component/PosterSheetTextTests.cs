// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Presentation;

namespace FlowOS.Tests.Component;

// #7632 (D52-X54) — the text rules of the A5 poster sheet, each against the board's own example.
public sealed class PosterSheetTextTests
{
    [Theory]
    [InlineData("Простір Дихання", "ПД")]
    [InlineData("простір дихання руху", "ПД")]
    [InlineData("Сінтез", "С")]
    [InlineData("«Глибокий подих»", "ГП")]
    [InlineData("  Йога   Хаус ", "ЙХ")]
    public void Initials_AreTheFirstLettersOfTheFirstTwoWords(string name, string expected) =>
        Assert.Equal(expected, PosterSheetText.Initials(name));

    [Fact]
    public void IsLongName_FromTheLengthThatNoLongerFitsOneLine()
    {
        Assert.False(PosterSheetText.IsLongName("Простір Дихання"));
        Assert.False(PosterSheetText.IsLongName(new string('а', PosterSheetText.LongNameFrom - 1)));
        Assert.True(PosterSheetText.IsLongName(new string('а', PosterSheetText.LongNameFrom)));
        Assert.True(PosterSheetText.IsLongName("Студія руху й дихання «Глибокий подих» на Подолі"));
    }

    [Fact]
    public void Line_IsTheDirectionsThenThePlace() =>
        Assert.Equal("Хатха · Віньяса · Пілатес · Поділ, Київ",
            PosterSheetText.Line(["Хатха", "Віньяса", "Пілатес"], "Поділ, Київ"));

    [Fact]
    public void Line_KeepsAtMostThreeDirections_WithoutRepeats()
    {
        Assert.Equal("Хатха · Віньяса · Пілатес · Київ",
            PosterSheetText.Line(["Хатха", "хатха", "Віньяса", "Пілатес", "Стретчинг"], "Київ"));
        Assert.Equal(PosterSheetText.MaxDirections, PosterSheetText.Line(["a", "b", "c", "d"], null)!.Split(" · ").Length);
    }

    [Fact]
    public void Line_IsNull_WhenThereIsNothingToSay()
    {
        Assert.Null(PosterSheetText.Line([], null));
        Assert.Null(PosterSheetText.Line([" "], " "));
        Assert.Equal("Київ", PosterSheetText.Line([], "Київ"));
    }

    [Theory]
    [InlineData("https://flowos.in.ua", "flowos.in.ua/s/dykhannia")]
    [InlineData("https://flowos.in.ua/", "flowos.in.ua/s/dykhannia")]
    [InlineData("http://localhost:5000", "localhost:5000/s/dykhannia")]
    public void ShortLink_IsTheAddressWithoutTheScheme(string origin, string expected) =>
        Assert.Equal(expected, PosterSheetText.ShortLink(origin, "dykhannia"));
}
