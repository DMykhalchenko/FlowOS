using FlowOS.Web.Presentation;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Account;

// #7294 — the studio logo placeholder read «С«» for «Студія «Вітер»»: the helper took the first CHARACTER of each
// word, and the first character of «Вітер» is the opening quote. The rule is letters only, and it lives in one
// place so a page cannot grow its own again.
public sealed class NameInitialsTests
{
    [Theory]
    [InlineData("«Вітер»", 1, "В")]
    [InlineData("\"Простір\"", 1, "П")]
    [InlineData("Студія «Вітер»", 2, "СВ")]
    [InlineData("Студія — Дихання", 2, "СД")]
    [InlineData("Студія — Дихання", 1, "С")]
    [InlineData("О'Коннор", 1, "О")]
    [InlineData("О'Коннор Джеймс", 2, "ОД")]
    [InlineData("123 Studio", 1, "S")]
    [InlineData("123 Studio", 2, "S")]
    [InlineData("  марія   бондар ", 2, "МБ")]
    [InlineData("Анна", 2, "А")]
    public void Of_TakesLettersOnly(string name, int count, string expected) =>
        Assert.Equal(expected, NameInitials.Of(name, count));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("«»")]
    [InlineData("— 123 ...")]
    [InlineData(null)]
    public void Of_HasNoLetters_ReturnsPlaceholder(string? name) =>
        Assert.Equal("?", NameInitials.Of(name));
}
