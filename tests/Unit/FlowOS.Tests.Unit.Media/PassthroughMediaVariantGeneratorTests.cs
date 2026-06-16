using FlowOS.BuildingBlocks.Domain.Media;
using FlowOS.Media;
using Xunit;

namespace FlowOS.Tests.Unit.Media;

public sealed class PassthroughMediaVariantGeneratorTests
{
    private static MediaContent Png() => new([1, 2, 3, 4], "image/png");

    [Fact]
    public void Generate_ProducesOriginalAndThumbnail()
    {
        var variants = new PassthroughMediaVariantGenerator().Generate(Png());

        Assert.Equal(2, variants.Count);
        Assert.Contains(MediaVariant.Original, variants.Keys);
        Assert.Contains(MediaVariant.Thumbnail, variants.Keys);
    }

    [Fact]
    public void Generate_ThumbnailIsAddressableWithSameContentType()
    {
        var variants = new PassthroughMediaVariantGenerator().Generate(Png());

        // MVP: thumbnail reuses the original bytes (not yet downscaled) but must be a real,
        // addressable rendition. See docs/architecture/media-capability.md.
        Assert.Equal("image/png", variants[MediaVariant.Thumbnail].ContentType);
        Assert.NotEmpty(variants[MediaVariant.Thumbnail].Bytes);
    }
}
