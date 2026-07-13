using FlowOS.BuildingBlocks.Domain.Attribution;
using Xunit;

namespace FlowOS.Tests.Unit.BuildingBlocks.Application;

public sealed class AttributionInfoTests
{
    [Fact]
    public void Capture_ReturnsNullWhenEverythingIsBlank()
    {
        var attribution = AttributionInfo.Capture(null, "  ", "", null, null, null);

        Assert.Null(attribution);
    }

    [Fact]
    public void Capture_ReturnsValueWhenAnyFieldIsPresent()
    {
        var attribution = AttributionInfo.Capture(null, null, null, null, null, "instagram.com");

        Assert.NotNull(attribution);
        Assert.Equal("instagram.com", attribution.Value.ReferrerHost);
        Assert.Null(attribution.Value.UtmSource);
    }

    [Fact]
    public void Capture_TrimsAndNormalizesFields()
    {
        var attribution = AttributionInfo.Capture(
            "  google  ", " cpc ", "  spring-sale  ", "yoga", "banner-a", " instagram.com ");

        Assert.NotNull(attribution);
        var value = attribution!.Value;
        Assert.Equal("google", value.UtmSource);
        Assert.Equal("cpc", value.UtmMedium);
        Assert.Equal("spring-sale", value.UtmCampaign);
        Assert.Equal("yoga", value.UtmTerm);
        Assert.Equal("banner-a", value.UtmContent);
        Assert.Equal("instagram.com", value.ReferrerHost);
    }

    [Fact]
    public void Capture_TreatsBlankFieldsAsNull()
    {
        var attribution = AttributionInfo.Capture("google", "", "   ", null, null, null);

        Assert.NotNull(attribution);
        var value = attribution!.Value;
        Assert.Equal("google", value.UtmSource);
        Assert.Null(value.UtmMedium);
        Assert.Null(value.UtmCampaign);
    }
}
