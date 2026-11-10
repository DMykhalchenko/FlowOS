using FlowOS.BuildingBlocks.Domain.Media;
using FlowOS.Media;
using SkiaSharp;
using Xunit;

namespace FlowOS.Tests.Unit.Media;

public sealed class SkiaMediaVariantGeneratorTests
{
    internal static MediaContent Jpeg(int width, int height)
    {
        using var bitmap = new SKBitmap(width, height);
        bitmap.Erase(SKColors.SteelBlue);
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Jpeg, 90);
        return new MediaContent(data.ToArray(), "image/jpeg");
    }

    private static (int Width, int Height) Size(MediaContent content)
    {
        using var bitmap = SKBitmap.Decode(content.Bytes);
        return (bitmap.Width, bitmap.Height);
    }

    [Fact]
    public void Generate_ProducesDownscaledWebpPerWidth_KeepingAspectRatio()
    {
        var variants = new SkiaMediaVariantGenerator().Generate(Jpeg(3200, 2000));

        Assert.Equal(Size(variants[MediaVariant.Original]), (3200, 2000));
        Assert.Equal((320, 200), Size(variants[MediaVariant.Thumbnail]));
        Assert.Equal((480, 300), Size(variants[MediaVariant.Small]));
        Assert.Equal((960, 600), Size(variants[MediaVariant.Medium]));
        Assert.Equal((1600, 1000), Size(variants[MediaVariant.Large]));
        Assert.All(
            variants.Where(v => v.Key is not MediaVariant.Original),
            v => Assert.Equal("image/webp", v.Value.ContentType));
    }

    [Fact]
    public void Generate_RenditionIsSmallerThanOriginal()
    {
        var original = Jpeg(3200, 2000);

        var variants = new SkiaMediaVariantGenerator().Generate(original);

        Assert.True(variants[MediaVariant.Medium].Length < original.Length);
    }

    [Fact]
    public void Generate_NeverUpscales_SkipsWidthsAtOrAboveTheSource()
    {
        var variants = new SkiaMediaVariantGenerator().Generate(Jpeg(900, 600));

        Assert.Contains(MediaVariant.Small, variants.Keys);
        Assert.DoesNotContain(MediaVariant.Medium, variants.Keys);
        Assert.DoesNotContain(MediaVariant.Large, variants.Keys);
    }

    [Fact]
    public void Generate_UndecodableBytes_YieldsTheOriginalOnly()
    {
        var variants = new SkiaMediaVariantGenerator().Generate(new MediaContent([1, 2, 3, 4], "image/png"));

        Assert.Equal([MediaVariant.Original], variants.Keys);
    }
}
