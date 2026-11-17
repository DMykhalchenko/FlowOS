// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Slugs;
using Xunit;

namespace FlowOS.Tests.Unit.BuildingBlocks.Application;

// DEC-414 — one derivation, the Ukrainian Cabinet romanisation (КМУ № 55).
public sealed class SlugDerivationTests
{
    [Theory]
    [InlineData("Дихання", "dykhannia")]
    [InlineData("Простір Дихання", "prostir-dykhannia")]
    [InlineData("Юлія Єфремова", "yuliia-yefremova")]
    [InlineData("Яна Їжак", "yana-yizhak")]
    [InlineData("Йога для всіх", "yoha-dlia-vsikh")]
    [InlineData("Гайдамаки Зелений", "haidamaky-zelenyi")]
    [InlineData("Згорани Зґвалтування", "zghorany-zgvaltuvannia")]
    [InlineData("Мар'яна", "mariana")]
    [InlineData("Щастя", "shchastia")]
    public void Cyrillic_IsRomanisedByTheCabinetTable(string name, string expected) =>
        Assert.Equal(expected, SlugDerivation.Derive(name));

    [Theory]
    [InlineData("  Studio   One!! ", "studio-one")]
    [InlineData("Hot--Yoga & Co.", "hot-yoga-co")]
    [InlineData("Школа 2026", "shkola-2026")]
    [InlineData("Café & Co!!", "cafe-co")]
    [InlineData("Zürich Ñandú", "zurich-nandu")]
    public void Latin_AndDigits_AndPunctuation_BecomeOneHyphenBetweenWords(string name, string expected) =>
        Assert.Equal(expected, SlugDerivation.Derive(name));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("!!! ???")]
    [InlineData("日本語")]
    public void ANameThatDerivesToNothing_AnswersEmpty_NeverASecondDerivation(string? name) =>
        Assert.Equal(string.Empty, SlugDerivation.Derive(name));

    [Fact]
    public void TheSlug_IsCapped_AndNeverEndsInAHyphen()
    {
        var slug = SlugDerivation.Derive(new string('a', 59) + " bbb", maxLength: 60);

        Assert.True(slug.Length <= 60);
        Assert.False(slug.EndsWith('-'));
    }

    [Theory]
    [InlineData("Ґанок Їжа Дім")]
    [InlineData("Ярослав Мудрий — Київ, 2026")]
    public void TheResult_IsAlwaysInTheSlugAlphabet(string name) =>
        Assert.Matches("^[a-z0-9]+(-[a-z0-9]+)*$", SlugDerivation.Derive(name));
}
