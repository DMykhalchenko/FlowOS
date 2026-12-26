// SPDX-License-Identifier: Apache-2.0
using SkiaSharp;

namespace FlowOS.Media;

/// <summary>
/// Downscales an uploaded photo to a target width and re-encodes it as WebP. Upload bytes are
/// untrusted, so a file the decoder rejects yields <c>null</c> and the caller serves the original.
/// </summary>
internal static class ImageResizer
{
    private const int Quality = 80;

    /// <summary>
    /// A WebP rendition at <paramref name="width"/>, or <c>null</c> when the bytes do not decode or the
    /// image is already no wider than <paramref name="width"/> (a rendition is never an upscale).
    /// </summary>
    internal static MediaContent? Resize(MediaContent original, int width)
    {
        using var codec = SKCodec.Create(new SKMemoryStream(original.Bytes));
        if (codec is null)
            return null;

        using var decoded = SKBitmap.Decode(codec);
        if (decoded is null)
            return null;

        using var upright = ApplyOrigin(decoded, codec.EncodedOrigin);
        if (upright.Width <= width)
            return null;

        var height = Math.Max(1, (int)Math.Round((double)upright.Height * width / upright.Width));
        using var resized = upright.Resize(new SKImageInfo(width, height), SKSamplingOptions.Default);
        if (resized is null)
            return null;

        using var image = SKImage.FromBitmap(resized);
        using var encoded = image.Encode(SKEncodedImageFormat.Webp, Quality);
        return encoded is null ? null : new MediaContent(encoded.ToArray(), "image/webp");
    }

    /// <summary>
    /// The width the image is shown at (EXIF orientation applied), read from the header alone, or
    /// <c>null</c> when the bytes do not decode.
    /// </summary>
    internal static int? UprightWidth(MediaContent content)
    {
        using var codec = SKCodec.Create(new SKMemoryStream(content.Bytes));
        if (codec is null)
            return null;

        return IsQuarterTurn(codec.EncodedOrigin) ? codec.Info.Height : codec.Info.Width;
    }

    private static bool IsQuarterTurn(SKEncodedOrigin origin) =>
        origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop
            or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;

    private static SKBitmap ApplyOrigin(SKBitmap source, SKEncodedOrigin origin)
    {
        if (origin is SKEncodedOrigin.TopLeft)
            return source.Copy();

        var swap = IsQuarterTurn(origin);
        var target = new SKBitmap(swap ? source.Height : source.Width, swap ? source.Width : source.Height);
        using var canvas = new SKCanvas(target);
        canvas.Concat(OriginMatrix(origin, source.Width, source.Height));
        canvas.DrawBitmap(source, 0, 0, SKSamplingOptions.Default);
        return target;
    }

    private static SKMatrix OriginMatrix(SKEncodedOrigin origin, int w, int h) => origin switch
    {
        SKEncodedOrigin.TopRight => new SKMatrix(-1, 0, w, 0, 1, 0, 0, 0, 1),
        SKEncodedOrigin.BottomRight => new SKMatrix(-1, 0, w, 0, -1, h, 0, 0, 1),
        SKEncodedOrigin.BottomLeft => new SKMatrix(1, 0, 0, 0, -1, h, 0, 0, 1),
        SKEncodedOrigin.LeftTop => new SKMatrix(0, 1, 0, 1, 0, 0, 0, 0, 1),
        SKEncodedOrigin.RightTop => new SKMatrix(0, -1, h, 1, 0, 0, 0, 0, 1),
        SKEncodedOrigin.RightBottom => new SKMatrix(0, -1, h, -1, 0, w, 0, 0, 1),
        SKEncodedOrigin.LeftBottom => new SKMatrix(0, 1, 0, -1, 0, w, 0, 0, 1),
        _ => SKMatrix.Identity,
    };
}
