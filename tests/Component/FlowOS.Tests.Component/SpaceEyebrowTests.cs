using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.Web.Localization;
using FlowOS.Web.SEO;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace FlowOS.Tests.Component;

// D52-K28 (owner 29.12, #13725): the line above a space's name is «Простір · Поділ, Київ».
public sealed class SpaceEyebrowTests
{
    private static readonly IStringLocalizer<PublicResource> L =
        new ServiceCollection().AddLogging().AddLocalization().BuildServiceProvider().GetRequiredService<IStringLocalizer<PublicResource>>();

    private static string Label => L["StudioHome.StudioLabel"].Value;

    [Fact]
    public void NamesTheDistrictBeforeTheCity() =>
        Assert.Equal([Label, "Поділ, Київ"], SpaceEyebrow.Of(L, "Київ", new District("podil", "Поділ", "на Подолі")));

    [Fact]
    public void WithoutADistrict_NamesTheCityAlone() => Assert.Equal([Label, "Київ"], SpaceEyebrow.Of(L, "Київ", null));

    // A district with no city would read as a place nobody can find.
    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    public void WithoutACity_IsTheLabelAlone(string? city) =>
        Assert.Equal([Label], SpaceEyebrow.Of(L, city, new District("podil", "Поділ", "на Подолі")));
}
