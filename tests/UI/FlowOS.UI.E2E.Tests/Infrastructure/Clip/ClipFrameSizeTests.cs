// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.UI.E2E.Tests.Infrastructure.Clip;

public sealed class ClipFrameSizeTests
{
    [Fact]
    public void Formats_AreTheTwoPromisedShapes()
    {
        Assert.Equal((1170, 2532), (ClipFormat.Reel.FrameWidth, ClipFormat.Reel.FrameHeight));
        Assert.Equal((1920, 1080), (ClipFormat.Guide.FrameWidth, ClipFormat.Guide.FrameHeight));
        Assert.Equal("--force-device-scale-factor=3", ClipFormat.Reel.ScaleFlag);
        Assert.Equal("--force-device-scale-factor=1.5", ClipFormat.Guide.ScaleFlag);
        Assert.True(ClipFormat.Reel.IsPhone);
        Assert.False(ClipFormat.Guide.IsPhone);
    }

    [Fact]
    public void Parse_ReadsTheNameTheWrapperPasses()
    {
        Assert.Same(ClipFormat.Reel, ClipFormat.Parse("Reel"));
        Assert.Same(ClipFormat.Guide, ClipFormat.Parse("guide"));
        Assert.Throws<FormatException>(() => ClipFormat.Parse("square"));
    }

    [Fact]
    public void Verify_PassesWhenEveryFrameIsViewportTimesScale() =>
        ClipFrameSize.Verify(ClipFormat.Reel, [(1170, 2532), (1170, 2532)]);

    [Fact]
    public void Verify_RefusesTheCssPixelFramesChromiumDeliversWithoutTheBrowserFlag()
    {
        var error = Assert.Throws<InvalidOperationException>(() => ClipFormat_Verify(ClipFormat.Reel, [(1170, 2532), (390, 844)]));

        Assert.Contains("clip.frame_size", error.Message);
        Assert.Contains("1170x2532", error.Message);
        Assert.Contains("390x844", error.Message);
    }

    [Fact]
    public void Verify_RefusesAFrameItCannotMeasure() =>
        Assert.Contains("unreadable", Assert.Throws<InvalidOperationException>(() => ClipFormat_Verify(ClipFormat.Guide, [(1920, 1080), null])).Message);

    [Fact]
    public void Verify_RefusesATakeWithoutFrames() =>
        Assert.Contains("clip.no_frames", Assert.Throws<InvalidOperationException>(() => ClipFormat_Verify(ClipFormat.Guide, [])).Message);

    private static void ClipFormat_Verify(ClipFormat format, (int, int)?[] sizes) => ClipFrameSize.Verify(format, sizes);
}
